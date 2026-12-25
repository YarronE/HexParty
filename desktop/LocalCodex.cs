using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace HexParty;

internal sealed record AnalysisText(string Headline, string Why, string Alternative);
internal sealed record AnalysisAnswer(string Status, AnalysisText? Text = null);

internal static class LocalCodex
{
    private const string Schema = """
        {"type":"object","additionalProperties":false,
         "properties":{"headline":{"type":"string"},"why":{"type":"string"},"alternative":{"type":"string"}},
         "required":["headline","why","alternative"]}
        """;
    private const string Model = "gpt-6.3-astra";
    private static readonly UTF8Encoding Utf8 = new(false);

    internal static ProcessStartInfo Start(string exe, string directory, bool login)
    {
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, StandardInputEncoding = Utf8, StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8
        };
        // No inherited developer tokens or API endpoint overrides. Login stays with Codex.
        info.Environment.Clear();
        foreach (var key in new[] { "SystemRoot","WINDIR","SystemDrive","LOCALAPPDATA","APPDATA","USERPROFILE",
            "TEMP","TMP","HOMEDRIVE","HOMEPATH","COMSPEC","ProgramData","ProgramFiles","ProgramFiles(x86)",
            "CommonProgramFiles","PROCESSOR_ARCHITECTURE","USERNAME","USERDOMAIN","CODEX_HOME","HTTPS_PROXY",
            "HTTP_PROXY","ALL_PROXY","NO_PROXY","SSL_CERT_FILE" })
            if (Environment.GetEnvironmentVariable(key) is { Length: > 0 } value) info.Environment[key] = value;
        info.Environment["PATH"] = Path.GetDirectoryName(exe) + ";" + Environment.SystemDirectory;
        if (login)
        {
            info.ArgumentList.Add("login");
            info.ArgumentList.Add("status");
            return info;
        }
        foreach (var arg in new[] {
            // The server flag ignores non-ChatGPT credentials without signing the
            // user out. A config-only forced_login_method may clear a saved login.
            "app-server", "--stdio", "--forced-login-method", "chatgpt",
            "-c", "project_doc_max_bytes=0", "-c", "approval_policy=\"never\"",
            "-c", "model_provider=\"openai\"", "-c", "web_search=\"disabled\"",
            "-c", "analytics.enabled=false", "-c", "shell_environment_policy.inherit=\"none\"" })
            info.ArgumentList.Add(arg);
        foreach (var feature in new[] { "shell_tool","unified_exec","apps","hooks","plugins","image_generation",
            "view_image","browser_use","memories","multi_agent_v2","goals","skill_mcp_dependency_install" })
        {
            info.ArgumentList.Add("--disable");
            info.ArgumentList.Add(feature);
        }
        return info;
    }

    private static void Stop(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception) { }
    }

    // Read only the login method; the account, token and CLI logs stay with Codex.
    private static async Task<bool> LoggedIn(ProcessStartInfo info, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var process = Process.Start(info) ?? throw new InvalidOperationException();
        using var cancel = token.Register(() => Stop(process));
        try
        {
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync(token);
            var error = process.StandardError.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            return process.ExitCode == 0 && (await output + "\n" + await error)
                .Split('\n').Any(line => line.Trim().Equals("Logged in using ChatGPT", StringComparison.OrdinalIgnoreCase));
        }
        finally { Stop(process); }
    }

    internal static bool Isolated(JsonElement result) =>
        result.Flag("isolatedDynamicTools") == true && result.Prop("thread").Flag("ephemeral") == true &&
        result.Str("approvalPolicy") == "never" && result.Str("model") == Model && result.Str("modelProvider") == "openai" &&
        result.Prop("sandbox").Str("type") == "readOnly" && result.Prop("sandbox").Flag("networkAccess") == false &&
        result.Prop("instructionSources") is { ValueKind: JsonValueKind.Array } sources && sources.GetArrayLength() == 0;

    private static AnalysisAnswer Failure(JsonElement error, bool starting)
    {
        var reason = error.Str("message");
        if (reason.Contains("limit", StringComparison.OrdinalIgnoreCase) ||
            reason.Contains("quota", StringComparison.OrdinalIgnoreCase)) return new("limit");
        return new(starting ? "version" : "unavailable");
    }

    internal static async Task<AnalysisAnswer> Exchange(StreamReader input, StreamWriter output, string facts,
        CancellationToken token)
    {
        async Task Send(object message)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(message, Assets.Json).AsMemory(), token);
            await output.FlushAsync(token);
        }
        await Send(new { id = 1, method = "initialize", @params = new {
            clientInfo = new { name = "hexparty", title = "HexParty", version = "0.6.0" },
            capabilities = new { experimentalApi = true } } });
        int expected = 1, remaining = 4 * 1024 * 1024;
        string? thread = null, turn = null, json = null;
        while (await input.ReadLineAsync(token) is { } line)
        {
            if (line.Length > 1024 * 1024 || (remaining -= line.Length + 1) < 0) return new("invalid");
            using var doc = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 40 });
            var data = doc.RootElement;
            var method = data.Str("method");
            if (method == "")
            {
                if (data.Metric("id") != expected || expected > 3) return new("invalid");
                if (data.Prop("error").ValueKind == JsonValueKind.Object) return Failure(data.Prop("error"), expected < 3);
                var result = data.Prop("result");
                if (result.ValueKind != JsonValueKind.Object) return new("invalid");
                if (expected == 1)
                {
                    await Send(new { method = "initialized", @params = new { } });
                    await Send(new { id = 2, method = "thread/start", @params = new {
                        model = Model, modelProvider = "openai", allowProviderModelFallback = false,
                        ephemeral = true, isolatedDynamicTools = true, dynamicTools = Array.Empty<object>(),
                        environments = Array.Empty<object>(), approvalPolicy = "never", sandbox = "read-only",
                        baseInstructions = "Analyze just the supplied anonymous game snapshot. Return JSON.",
                        developerInstructions = "Write concise Simplified Chinese. No tools or external context."
                    } });
                }
                else if (expected == 2)
                {
                    // Do not release facts until the signed server attests to a
                    // fresh thread with no inherited instructions, tools or MCP.
                    thread = result.Prop("thread").Str("id");
                    if (thread.Length is 0 or > 128 || !Isolated(result)) return new("version");
                    await Send(new { id = 3, method = "turn/start", @params = new {
                        threadId = thread, effort = "high", outputSchema = JsonSerializer.Deserialize<JsonElement>(Schema),
                        input = new[] { new { type = "text", text = AnalysisBrief.Prompt(facts) } }
                    } });
                }
                else
                {
                    turn = result.Prop("turn").Str("id");
                    if (turn.Length is 0 or > 128) return new("invalid");
                }
                expected++;
                continue;
            }
            // No approval requests, server-side tools or credential challenges.
            if (data.Prop("id").ValueKind != JsonValueKind.Undefined) return new("invalid");
            var p = data.Prop("params");
            if (method == "account/updated" && p.Str("authMode") != "chatgpt") return new("login");
            if (method == "error") return Failure(p.Prop("error"), false);
            if (method is not ("item/completed" or "turn/completed")) continue;
            if (turn == null || p.Str("threadId") != thread) return new("invalid");
            if (method == "turn/completed")
            {
                var done = p.Prop("turn");
                if (done.Str("id") != turn) return new("invalid");
                return done.Str("status") == "completed" ? Result(json) : Failure(done.Prop("error"), false);
            }
            if (p.Str("turnId") != turn) return new("invalid");
            var item = p.Prop("item");
            switch (item.Str("type"))
            {
                case "userMessage": case "reasoning": break;
                case "agentMessage":
                    if (json != null) return new("invalid");
                    json = item.Str("text");
                    break;
                default: return new("invalid");
            }
        }
        return new(expected < 3 ? "version" : "unavailable");
    }

    internal static AnalysisAnswer Result(string? json)
    {
        if (json == null || json.Length > 4096) return new("invalid");
        using var answer = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 2 });
        var root = answer.RootElement;
        static bool Good(string raw, int length) => !string.IsNullOrWhiteSpace(raw) && raw.Length <= length &&
            !raw.Any(char.IsControl) && raw.IndexOfAny(['<','>','\u202e','\u2066','\u2067','\u2068']) < 0 &&
            !raw.Contains("://") && !raw.Contains("www.", StringComparison.OrdinalIgnoreCase);
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 3 ||
            root.EnumerateObject().Any(x => x.Value.ValueKind != JsonValueKind.String)) return new("invalid");
        var output = new AnalysisText(root.Str("headline").Trim(),root.Str("why").Trim(),root.Str("alternative").Trim());
        return Good(output.Headline,24) && Good(output.Why,150) && Good(output.Alternative,130)
            ? new("ok", output) : new("invalid");
    }

    internal static async Task<AnalysisAnswer> Analyze(string facts, CancellationToken token)
    {
        string? directory = null;
        try
        {
            var program = CodexInstall.Find();
            if (program == null) return new("missing");
            directory = Directory.CreateTempSubdirectory("HexParty-Analysis-").FullName;
            if (!await LoggedIn(Start(program, directory, true), token)) return new("login");
            token.ThrowIfCancellationRequested();
            using var process = Process.Start(Start(program, directory, false)) ?? throw new InvalidOperationException();
            using var cancel = token.Register(() => Stop(process));
            try
            {
                var discard = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
                var result = await Exchange(process.StandardOutput, process.StandardInput, facts, token);
                process.StandardInput.Close();
                if (!process.WaitForExit(800)) Stop(process);
                await discard.WaitAsync(token);
                return result;
            }
            finally { Stop(process); }
        }
        catch (OperationCanceledException) { return new("timeout"); }
        catch (Exception e) when (e is JsonException or InvalidDataException) { return new("invalid"); }
        catch (Exception) { return new("unavailable"); }
        finally
        {
            // The prompt, schema and response travel over anonymous pipes.
            if (directory != null) try
            {
                Directory.Delete(directory, false);
            } catch (Exception) { }
        }
    }
}

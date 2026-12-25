using System.Text.Json;

namespace HexParty;

internal static partial class SelfTest
{
    // Synthetic only. Never launch the CLI in the ordinary or smoke-test suites.
    private const string Example = """
        {"view":"ranked","role":"top","style":"tank","allies":["222","117"],"enemies":["157","24"],
         "candidates":["54","98"],"name":"PRIVATE_CANARY","url":"DO_NOT_SEND","stars":["53"]}
        """;
    internal static void TestAnalysis()
    {
        var snapshot = AnalysisBrief.Build(JsonSerializer.Deserialize<JsonElement>(Example), Catalog.BuiltPatch);
        Check(snapshot.Contains("墨菲特") && !snapshot.Contains("PRIVATE_CANARY") && !snapshot.Contains("DO_NOT_SEND") &&
            !snapshot.Contains("stars") && !snapshot.Contains("布里茨"), "analysis allowlist");
        var post = AnalysisBrief.Build(JsonSerializer.Deserialize<JsonElement>("""
            {"view":"recap","outcome":"胜利","rows":[{"hero":"222","name":"PRIVATE","k":5,"d":2,"a":7,"hit":12221,"save":null}]}
            """), Catalog.BuiltPatch);
        Check(post.Contains("12221") && !post.Contains("PRIVATE") && !post.Contains("aid"),"missing report details");
        var aug = AnalysisBrief.Build(JsonSerializer.Deserialize<JsonElement>("""
            {"view":"aug","hero":"222","picked":["1336"],"offer":["1079"],"owned":["3031"],"enemies":["54"],
             "opposing":[{"hero":"54","items":["3075"],"name":"PRIVATE"}]}
            """), Catalog.BuiltPatch);
        Check(aug.Contains("无尽") && aug.Contains("荆棘之甲") && !aug.Contains("PRIVATE"), "draft context");
        foreach (var invalid in new[] {
            Example.Replace("\"157\"", "\"157;SECRET\""), Example.Replace("\"tank\"","\"SECRET\""),
            Example.Replace("\"54\",\"98\"", "\"54\",\"54\""), """{"view":"other"}""",
            """{"view":"items","hero":"54","owned":["999999"]}""",
            """{"view":"recap","rows":[{"hero":"2","k":99,"d":-1,"a":0}]}""" })
        {
            var refused = false;
            try { AnalysisBrief.Build(JsonSerializer.Deserialize<JsonElement>(invalid), Catalog.BuiltPatch); }
            catch (InvalidDataException) { refused = true; }
            Check(refused, "invalid data blocked");
        }
        var info = LocalCodex.Start("codex.exe","work",false);
        Check(!info.UseShellExecute && info.CreateNoWindow && info.RedirectStandardInput &&
            !info.Environment.ContainsKey("OPENAI_API_KEY") && !info.Environment.ContainsKey("CODEX_API_KEY") &&
            info.ArgumentList.Contains("app-server") && info.ArgumentList.Contains("--stdio") &&
            info.ArgumentList.Contains("--forced-login-method") && info.ArgumentList.Contains("chatgpt") &&
            !info.ArgumentList.Contains("--startup-sign-out") && info.ArgumentList.Contains("shell_tool") &&
            !info.ArgumentList.Any(x => x.Contains("PRIVATE") || x.Contains("墨菲特")), "subscription boundary");
        var text = JsonSerializer.Serialize(new {headline="Local",why="Tradeoffs",alternative="Keep"});
        var response = string.Join('\n',
            """{"id":1,"result":{"userAgent":"synthetic"}}""",
            """{"id":2,"result":{"thread":{"id":"thr","ephemeral":true},"approvalPolicy":"never","isolatedDynamicTools":true,"model":"gpt-6.3-astra","modelProvider":"openai","sandbox":{"type":"readOnly","networkAccess":false},"instructionSources":[]}}""",
            """{"id":3,"result":{"turn":{"id":"turn"}}}""",
            JsonSerializer.Serialize(new { method = "item/completed", @params = new {
                threadId = "thr", turnId = "turn", item = new {type="agentMessage", text} } }),
            """{"method":"turn/completed","params":{"threadId":"thr","turn":{"id":"turn","status":"completed"}}}""");
        static (string Status,bool Sent) Simulate(string data)
        {
            using var input = new StreamReader(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(data)));
            using var bytes = new MemoryStream();
            using var output = new StreamWriter(bytes);
            var answer = LocalCodex.Exchange(input, output, "SYNTHETIC_FACTS", default).GetAwaiter().GetResult();
            return (answer.Status, System.Text.Encoding.UTF8.GetString(bytes.ToArray()).Contains("SYNTHETIC_FACTS"));
        }
        Check(Simulate(response) == ("ok",true), "complete turn");
        foreach (var invalid in new[] { response.Replace("true", "false"), response.Replace("never","always"),
            response.Replace("readOnly","workspaceWrite"), response.Replace("openai","custom"),
            response.Replace("[]","[\"other\"]"), response.Replace("isolatedDynamicTools","unknown"),
            """{"method":"account/updated","params":{"authMode":"apiKey"}}""" + "\n" + response })
            Check(!Simulate(invalid).Sent, "reject unsupported isolation before sending any facts");
        Check(Simulate(response[..response.LastIndexOf('\n')]).Status != "ok" &&
            Simulate(response.Replace("Tradeoffs","https://invalid.invalid/")).Status == "invalid" &&
            Simulate(response.Replace("agentMessage","commandExecution")).Status == "invalid" &&
            Simulate(response.Replace("\"turnId\":\"turn\"","\"turnId\":\"other\"")).Status == "invalid",
            "bounded complete answer from a single thread and turn only");
        Console.WriteLine("PASS Codex anonymous facts, isolation, result validation and failure handling");
    }

    internal static async Task<int> CheckSubscription(bool invoke)
    {
        var location = CodexInstall.Find();
        Console.WriteLine("Signed Codex executable: " + (location != null ? "available" : "not found"));
        if (location == null) return 1;
        if (!invoke) return 0;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(100));
        var answer = await LocalCodex.Analyze(AnalysisBrief.Build(JsonSerializer.Deserialize<JsonElement>(Example),
            Catalog.BuiltPatch), timeout.Token);
        Console.WriteLine("Synthetic subscription test: " + answer.Status);
        if (answer.Text != null) Console.WriteLine(answer.Text);
        return answer.Status == "ok" ? 0 : 2;
    }
}

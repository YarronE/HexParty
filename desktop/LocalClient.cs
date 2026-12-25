using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace HexParty;

// Read-only and local. Paths are constants, except for a positive game ID from gameflow.
// The game endpoint is public on the loopback interface. Only the optional client endpoints
// use the client's standard short-lived local authorization, never a user's login.
internal sealed class LocalClient : IDisposable
{
    private readonly HttpClient http;
    private readonly X509Certificate2 root = X509Certificate2.CreateFromPem(Assets.Text("riotgames.pem"));
    private ClientSession? league;
    private long nextProbe;
    private sealed class ClientSession(int pid, int port, AuthenticationHeaderValue auth)
    {
        public readonly int Pid = pid;
        public readonly int Port = port;
        public readonly AuthenticationHeaderValue Auth = auth;
    }

    public LocalClient()
    {
        var handler = new HttpClientHandler
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (request, cert, _, _) =>
                request.RequestUri is { Scheme: "https", Host: "127.0.0.1" } && Valid(cert)
        };
        http = new HttpClient(handler) { Timeout = TimeSpan.FromMilliseconds(1300), MaxResponseContentBufferSize = 2_000_000 };
        http.DefaultRequestHeaders.Accept.Add(new("application/json"));
    }

    internal bool Valid(X509Certificate2? cert)
    {
        if (cert == null) return false;
        // Both Riot services can use a locally issued name. Require the embedded Riot root
        // on the fixed IPv4 loopback address. Never change the OS trust store.
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(root);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.ApplicationPolicy.Add(new("1.3.6.1.5.5.7.3.1"));
        return !cert.Equals(root) && chain.Build(cert);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int count);

    private static ClientSession? Locate()
    {
        foreach (var procName in new[] { "LeagueClient", "LeagueClientUx" })
        {
            var processes = Process.GetProcessesByName(procName);
            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        using var handle = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, process.Id);
                        var path = new StringBuilder(4096);
                        var count = path.Capacity;
                        if (handle.IsInvalid || !QueryFullProcessImageName(handle, 0, path, ref count)) continue;
                        var dir = Path.GetDirectoryName(path.ToString());
                        if (dir == null || !Path.IsPathFullyQualified(dir) || dir.StartsWith(@"\\") ||
                            !Path.GetFileNameWithoutExtension(path.ToString()).Equals(procName, StringComparison.OrdinalIgnoreCase))
                            continue;
                        var file = Path.Combine(dir, "lockfile");
                        if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                        using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        if (f.Length is < 15 or > 1024) continue;
                        using var reader = new StreamReader(f);
                        var parts = reader.ReadLine()?.Split(':');
                        if (parts is not [_, _, _, _, "https"] ||
                            !parts[0].Equals(procName, StringComparison.OrdinalIgnoreCase) ||
                            !int.TryParse(parts[1], out var pid) || pid != process.Id ||
                            !int.TryParse(parts[2], out var port) || port is < 1024 or > 65535 or 2999 ||
                            parts[3].Length is 0 or > 256 || parts[3].Any(char.IsControl)) continue;
                        return new(pid, port, new("Basic",
                            Convert.ToBase64String(Encoding.UTF8.GetBytes("riot:" + parts[3]))));
                    }
                    catch (Exception ex) when (ex is IOException or InvalidOperationException or
                        UnauthorizedAccessException or System.ComponentModel.Win32Exception)
                    { }
                }
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        return null;
    }

    private async Task<JsonDocument?> Read(string path, bool isGame, CancellationToken token)
    {
        var session = isGame ? null : league;
        if (!isGame && session == null) return null;
        if (session != null)
        {
            try
            {
                using var owner = Process.GetProcessById(session.Pid);
                if (owner.HasExited || owner.ProcessName is not ("LeagueClient" or "LeagueClientUx"))
                {
                    league = null;
                    return null;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                league = null;
                return null;
            }
        }
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://127.0.0.1:{session?.Port ?? 2999}/{path}");
        if (session != null) request.Headers.Authorization = session.Auth;
        try
        {
            using var response = await http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                if (!isGame && (int)response.StatusCode is 401 or 403) league = null;
                return null;
            }
            var body = await response.Content.ReadAsByteArrayAsync(token);
            return JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 48 });
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or JsonException)
        {
            if (!isGame && ex is HttpRequestException) league = null;
            return null;
        }
    }

    public async Task<Flow?> GetFlow(CancellationToken token)
    {
        if (Environment.TickCount64 >= nextProbe)
        {
            league = Locate();
            nextProbe = Environment.TickCount64 + (league == null ? 3500 : 12000);
        }
        using var json = await Read("lol-gameflow/v1/session", false, token);
        if (json == null) return null;
        var flow = Flow.Read(json.RootElement);
        // A partial response is not a trustworthy queue. Use the same gated
        // observation path as no client connection, never assume a ranked queue.
        return flow is { Phase: "" } or { Phase: "ChampSelect", Queue: 0, Mayhem: false } ? null : flow;
    }

    public async Task<RankDraft?> GetRanked(Flow flow, CancellationToken token)
    {
        if (!flow.RankedSelect) return null;
        using var select = await Read("lol-champ-select/v1/session", false, token);
        var draft = select == null ? null : RankDraft.Read(flow, select.RootElement);
        if (draft == null || draft.Phase == "locked") return draft;
        using var pickable = await Read("lol-champ-select/v1/pickable-champion-ids", false, token);
        using var bannable = draft.Phase == "ban"
            ? await Read("lol-champ-select/v1/bannable-champion-ids", false, token) : null;
        using var current = await Read("lol-champ-select/v1/session", false, token);
        if (current == null || RankDraft.Read(flow, current.RootElement) is not { } latest) return null;
        // A pick may lock or a fresh session may begin while the pools are in flight.
        return RankDraft.WithPools(draft, latest,
            pickable == null ? null : RankDraft.Pool(pickable.RootElement),
            bannable == null ? null : RankDraft.Pool(bannable.RootElement));
    }

    public async Task<Draft?> GetDraft(CancellationToken token)
    {
        using var json = await Read("lol-champ-select/v1/session", false, token);
        if (json == null) return null;
        if (!GameReader.WaitingForCards(json.RootElement)) return GameReader.Select(json.RootElement);
        using var choices = await Read("lol-lobby-team-builder/champ-select/v1/subset-champion-list", false, token);
        if (choices == null) return null;
        // Account for the instant between receiving the cards and committing one.
        using var check = await Read("lol-champ-select/v1/session", false, token);
        if (check == null || json.RootElement.Metric("localPlayerCellId") != check.RootElement.Metric("localPlayerCellId"))
            return null;
        return GameReader.Select(check.RootElement, choices.RootElement);
    }

    public async Task<(Live? Live, string Notice)> GetLive(Flow? flow, CancellationToken token)
    {
        using var json = await Read("liveclientdata/allgamedata", true, token);
        if (json == null) return (null, "");
        var live = GameReader.Current(json.RootElement, flow, out var notice);
        return (live, notice);
    }

    public async Task<bool?> GetEnd(Live game, CancellationToken token)
    {
        if (game.Anchor is not { Id: > 0 } anchor || game.Ended) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(280);
        using var json = await Read($"liveclientdata/eventdata?eventID={anchor.Id}", true, timeout.Token);
        return json == null ? null : GameReader.EndSince(json.RootElement, game);
    }

    public async Task<Final?> GetResult(long id, Live game, CancellationToken token)
    {
        if (league == null || id <= 0) return null;
        using var end = await Read("lol-end-of-game/v1/eog-stats-block", false, token);
        var result = end == null ? null : GameReader.Result(end.RootElement, id, game, false);
        if (result?.Win != null && result.Augments != null &&
            result.Players.All(r => r.Hit.HasValue && r.Tank.HasValue)) return result;
        using var detail = await Read($"lol-match-history/v1/games/{id}", false, token);
        return detail != null && GameReader.Result(detail.RootElement, id, game, true) is { } history
            ? GameSession.Merge(result, history) : result;
    }

    public void Dispose()
    {
        league = null;
        http.Dispose();
        root.Dispose();
    }
}

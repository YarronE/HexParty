using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace HexParty;

internal sealed record Release(string Patch, string Version, int Seq, DateTimeOffset At, DateTimeOffset Window, long Valid);
internal sealed record FeedResult(string State, string Region, UpdatePack? Pack = null);
internal delegate Task<byte[]> Fetch(Uri uri, int limit, CancellationToken token);

internal sealed class Feed(Fetch fetch)
{
    private const string Tencent = "https://game.gtimg.cn/images/lol/act/img/js/";
    private const string Riot = "https://ddragon.leagueoflegends.com/";
    private const string Statistics = "https://raw.githubusercontent.com/czgreat/aramhex-data/";
    internal static readonly string[] Files = ["meta.json", "heroes.json", "augments.json", "hero_augments.json",
        "core_builds.json", "hero_items.json", "equipment_recommendation_heroes.json", "hero_augment_items.json",
        "item_metadata.json", "hero_spells.json"];
    private static readonly HttpClient Public = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All
    }) { Timeout = TimeSpan.FromSeconds(14) };

    // No identity, client path, game state or arbitrary URL crosses this boundary.
    internal static async Task<byte[]> Get(Uri uri, int limit, CancellationToken token)
    {
        if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            uri.Host is not ("game.gtimg.cn" or "ddragon.leagueoflegends.com" or "raw.githubusercontent.com" or "cdn.jsdelivr.net" or "api.github.com"))
            throw new InvalidDataException("source");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("HexParty/0.6");
        if (uri.Host == "api.github.com") request.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
        using var response = await Public.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("large response");
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var output = new MemoryStream();
        byte[] chunk = new byte[32768];
        int count;
        while ((count = await stream.ReadAsync(chunk, token)) > 0)
        {
            if (output.Length + count > limit) throw new InvalidDataException("large response");
            output.Write(chunk, 0, count);
        }
        return output.ToArray();
    }

    private async Task<byte[]> StatisticsFile(string tag, string path, int limit, CancellationToken token)
    {
        string[] urls = [
            Statistics + tag + "/" + path,
            "https://api.github.com/repos/czgreat/aramhex-data/contents/" + path + "?ref=" + tag,
            "https://cdn.jsdelivr.net/gh/czgreat/aramhex-data@" + tag + "/" + path
        ];
        for (int i = 0; i < urls.Length; ++i)
        {
            try { return await fetch(new(urls[i]), limit, token); }
            catch (Exception e) when (!token.IsCancellationRequested && (e is HttpRequestException or TaskCanceledException))
            {
                if (i == urls.Length - 1) throw new HttpRequestException("Unavailable data file " + Path.GetFileName(path), e);
                await Task.Delay(250 * (i + 1), token);
            }
        }
        throw new HttpRequestException("Data service unavailable");
    }

    internal static string Latest(IEnumerable<string> candidates, string region) => candidates
        .Where(v => UpdatePack.CorrectBuild(v, region)).OrderByDescending(v => Version.Parse(v)).FirstOrDefault() ?? "";

    internal async Task<FeedResult> Check(UpdatePack? prior, bool force, CancellationToken token)
    {
        var cn = await fetch(new(Tencent + "heroList/hero_list.js"), 768000, token);
        var patch = JsonSerializer.Deserialize<JsonElement>(cn).Str("version");
        if (!UpdatePack.IsPatch(patch)) throw new InvalidDataException("region");
        var current = prior?.Patch ?? Catalog.BuiltPatch;
        if (Version.Parse(patch) < Version.Parse(current)) return new("mismatch", patch);
        var versions = JsonSerializer.Deserialize<string[]>(await fetch(new(Riot + "api/versions.json"), 128000, token));
        var build = Latest(versions ?? [], patch);
        if (build == "") return new("mismatch", patch);
        var manifest = JsonSerializer.Deserialize<JsonElement>(await StatisticsFile("main", "latest.json", 128000, token));
        var path = "patches/" + patch + "/normal";
        if (manifest.Id("schema_version") != 1 || manifest.Str("mode") != "normal" ||
            manifest.Str("patch") != patch || manifest.Str("path") != path) return new("mismatch", patch);
        var release = new Release(patch, build, checked((int)manifest.Id("seq")), manifest.GetProperty("snapshot_at").GetDateTimeOffset(),
            manifest.GetProperty("window").GetProperty("start").GetDateTimeOffset(), manifest.Id("matches"));
        if (!UpdatePack.Eligible(patch, build, release.Seq, release.At, prior)) return new("mismatch", patch);
        var checks = manifest.GetProperty("files");
        var known = prior?.Checks ?? Catalog.BuiltChecks;
        bool sameEdition = release.Seq == (prior?.Seq ?? Catalog.BuiltSeq);
        if (sameEdition && Files.Any(name => checks.Prop(name).Str("sha256") != known[name]))
            throw new InvalidDataException("changed published edition");
        if (sameEdition && build == (prior?.Version ?? Catalog.BuiltVersion) && !force)
            return new("current", patch);

        var files = new Dictionary<string, byte[]> { ["heroes"] = cn };
        var dd = Riot + "cdn/" + build + "/data/zh_CN/";
        files["champions"] = await fetch(new(dd + "champion.json"), 2000000, token);
        files["items"] = await fetch(new(dd + "item.json"), 4000000, token);
        files["augments"] = await fetch(new(Tencent + "kiwi/kiwi_augments.json"), 1250000, token);
        var sizes = Files.ToDictionary(name => name, name => checks.Prop(name).Id("size"));
        if (sizes.Values.Any(n => n is < 1 or > 8000000) || sizes.Values.Sum() > 18000000)
            throw new InvalidDataException("sample size");
        // Limit outstanding connections even on a fast CDN.
        await Parallel.ForEachAsync(Files, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = token },
            async (name, ct) =>
            {
                var bytes = await StatisticsFile("data-v" + release.Seq, path + "/" + name, (int)sizes[name], ct);
                if (bytes.Length != sizes[name] || Convert.ToHexStringLower(SHA256.HashData(bytes)) != checks.Prop(name).Str("sha256"))
                    throw new InvalidDataException("checksum " + name);
                lock (files) files.Add(name, bytes);
            });
        token.ThrowIfCancellationRequested();
        var pack = UpdatePack.Read(files, release, prior);
        return new("updated", patch, pack);
    }
}

// Keep both an atomically replaced verified copy and its predecessor. The bundled
// database remains embedded in the desktop binary and in the portable HTML.
internal sealed class PackStore(string directory)
{
    private string Cache => Path.Combine(directory, "data-1.bin");
    private string Backup => Cache + ".bak";
    private string Disabled => Path.Combine(directory, "updates-off");
    internal static PackStore Local() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexParty", "Offline"));
    internal bool Enabled => !File.Exists(Disabled);
    internal void Enable(bool enabled)
    {
        if (enabled) { if (File.Exists(Disabled)) File.Delete(Disabled); }
        else { Directory.CreateDirectory(directory); File.WriteAllBytes(Disabled, []); }
    }

    private static UpdatePack Read(string file)
    {
        using var input = File.OpenRead(file);
        if (input.Length is < 64 or > 6000000) throw new InvalidDataException("bad size");
        var digest = new byte[32];
        input.ReadExactly(digest);
        var bytes = new byte[input.Length - digest.Length];
        input.ReadExactly(bytes);
        if (!digest.AsSpan().SequenceEqual(SHA256.HashData(bytes))) throw new InvalidDataException("bad content");
        var result = JsonSerializer.Deserialize<UpdatePack>(bytes, Assets.Json) ?? throw new InvalidDataException("no pack");
        result.Validate();
        return result;
    }

    internal (UpdatePack? Pack, bool Recovered) Load()
    {
        var failed = false;
        foreach (var file in new[] { Cache, Backup })
        {
            if (!File.Exists(file)) continue;
            try { return (Read(file), failed); }
            catch (Exception) { failed = true; }
        }
        return (null, failed);
    }

    internal void Save(UpdatePack pack)
    {
        Directory.CreateDirectory(directory);
        var temp = Cache + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            pack.Validate();
            var bytes = JsonSerializer.SerializeToUtf8Bytes(pack, Assets.Json);
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(SHA256.HashData(bytes));
                output.Write(bytes);
                output.Flush(true);
            }
            Read(temp);
            if (File.Exists(Cache))
            {
                bool valid = true;
                try { Read(Cache); } catch (Exception) { valid = false; }
                if (valid) { File.Replace(temp, Cache, Backup, true); return; }
            }
            File.Move(temp, Cache, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

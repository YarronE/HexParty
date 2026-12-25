using System.Text.Json;

namespace HexParty;

internal static partial class SelfTest
{
    // --verify-feed exercises the network explicitly. The normal tests never
    // contact a service. --feed-fixture accepts a local public data directory.
    private static async Task VerifyFeed(string? folder)
    {
        async Task<byte[]> Local(Uri url, int limit, CancellationToken token)
        {
            var name = Path.GetFileName(url.AbsolutePath);
            if (name == "versions.json") return JsonSerializer.SerializeToUtf8Bytes(new[] { Catalog.BuiltVersion });
            name = name switch
            {
                "hero_list.js" => "hero-tc.json", "kiwi_augments.json" => "kiwi.json",
                "champion.json" => "champion-dd.json", "item.json" => "item-dd.json", _ => name
            };
            var raw = await File.ReadAllBytesAsync(Path.Combine(folder!, name), token);
            Check(raw.Length <= limit, "file size");
            return raw;
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        Fetch get = folder == null ? Feed.Get : Local;
        var feed = new Feed(get);
        var result = await feed.Check(null, true, timeout.Token);
        var pack = result.Pack ?? throw new InvalidDataException(result.State);
        Console.WriteLine($"PASS validated CN {pack.Patch}, {pack.Version}, data-v{pack.Seq}: " +
            $"{pack.Heroes.Count} heroes / {pack.Tips.Count} augments / {pack.Items.Count} items / {pack.Valid} games");
        var path = Path.Combine(Path.GetTempPath(), "HexParty-Tests", Guid.NewGuid().ToString("N"));
        var store = new PackStore(path);
        store.Save(pack);
        Check(store.Load().Pack?.Valid == pack.Valid, "offline recovery");
        store.Save(pack);
        File.WriteAllBytes(Path.Combine(path, "data-1.bin"), [1,2,3]);
        var backup = store.Load();
        Check(backup.Recovered && backup.Pack?.Valid == pack.Valid, "backup activated");
        store.Save(pack);
        Check(!store.Load().Recovered, "repaired");
        store.Enable(false);
        Check(!new PackStore(path).Enabled, "explicit update preference");
        store.Enable(true);
        Check(store.Enabled, "resume checks");
        bool rejected = false;
        try { store.Save(pack with { Valid = 0 }); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected && store.Load().Pack?.Valid == pack.Valid, "invalid pack cannot overwrite cache");
        Console.WriteLine("PASS cache, backup repair, persistent switch and rollback");
        if (folder == null) return;
        if (pack.Version == Catalog.BuiltVersion && pack.Seq == Catalog.BuiltSeq)
        {
            var baseline = PatchNumbers.Compare(pack);
            Check(baseline.Length == 0, "unexpected baseline change " + baseline.FirstOrDefault());
            Console.WriteLine("PASS all baseline price, sell, growth and penetration fields agree");
        }
        var stable = await feed.Check(pack, false, timeout.Token);
        Check(stable.State == "current" && stable.Pack == null, "skip unchanged download");
        var corrupt = new Feed(async (uri, limit, ct) =>
        {
            var bytes = await Local(uri, limit, ct);
            if (uri.AbsolutePath.EndsWith("/core_builds.json")) bytes[0] ^= 1;
            return bytes;
        });
        rejected = false;
        try { await corrupt.Check(null, true, timeout.Token); }
        catch (InvalidDataException e) when (e.Message.StartsWith("checksum")) { rejected = true; }
        Check(rejected, "corrupt file not used");
        var renamed = new Feed(async (uri, limit, ct) =>
        {
            var bytes = await Local(uri, limit, ct);
            if (!uri.AbsolutePath.EndsWith("/item.json")) return bytes;
            var fixture = System.Text.Json.Nodes.JsonNode.Parse(bytes)!;
            fixture["data"]!["3111"]!["name"] = "Unrecognized";
            return JsonSerializer.SerializeToUtf8Bytes(fixture);
        });
        rejected = false;
        try { await renamed.Check(null, true, timeout.Token); }
        catch (InvalidDataException e) when (e.Message == "inconsistent boot") { rejected = true; }
        Check(rejected, "unknown shoe identity blocked");
        Console.WriteLine("PASS pinned hashes and unchanged check");
        var output = Environment.GetEnvironmentVariable("HEXPARTY_TEST_OUTPUT");
        if (!string.IsNullOrEmpty(output))
        {
            Directory.CreateDirectory(output);
            await File.WriteAllBytesAsync(Path.Combine(output, "fixture-pack.json"), JsonSerializer.SerializeToUtf8Bytes(pack, Assets.Json));
        }
    }

    private static void TestFeed()
    {
        var baseItem = Catalog.BaseGear["3036"];
        var row = new GearRow((int)baseItem["price"], (int)baseItem["sell"],
            "<stats><attention>35%</attention>护甲穿透</stats>",
            baseItem.Where(x => UpdatePack.Modifiers.Contains(x.Key)).ToDictionary());
        foreach (var (change, property) in new[] {
            (row with { Price = row.Price + 50 }, "售价"),
            (row with { Sell = row.Sell - 100 }, "卖回金币"),
            (row with { Description = row.Description.Replace("35%", "40%") }, "护甲穿透%"),
            (row with { Description = row.Description.Replace("</stats>", "<br><attention>5</attention>技能急速</stats>") }, "技能急速")
        })
        {
            var pack = new UpdatePack(Catalog.BuiltPatch, Catalog.BuiltVersion, Catalog.BuiltSeq,
                Catalog.BuiltAt, Catalog.BuiltAt.AddDays(-7), 1, new(), new() { ["3036"]=change }, new(), new());
            var diff = PatchNumbers.Compare(pack);
            Check(diff is [{Id: "3036"}] && diff[0].Stat == property, "single change " + property);
            var preview = AnalysisBrief.Build(JsonSerializer.Deserialize<JsonElement>("""{"view":"patch"}"""), pack.Patch, pack);
            Check(preview.Contains(property) && preview.Contains(Catalog.Gear["3036"].Name), "patch preview " + property);
        }
        Check(!UpdatePack.IsPatch("16.24/evil") && !UpdatePack.IsPatch("16.24\n") &&
            UpdatePack.IsPatch("16.24") && !UpdatePack.CorrectBuild("16.24.1#x", "16.24") &&
            Feed.Latest(["16.25.1","16.24.3","16.24.10","16.24/5","16.24.1"], "16.24") == "16.24.10", "CN patch not global latest");
        Check(!UpdatePack.Eligible(Catalog.BuiltPatch, Catalog.BuiltVersion, Catalog.BuiltSeq - 1, Catalog.BuiltAt, null) &&
            !UpdatePack.Eligible(Catalog.BuiltPatch, Catalog.BuiltVersion, Catalog.BuiltSeq + 1, Catalog.BuiltAt.AddMinutes(-1), null),
            "no rollback");
        Check(!UpdatePack.Eligible("16.25", "16.24.1", Catalog.BuiltSeq + 1, Catalog.BuiltAt.AddDays(1), null), "release isolation");
        var offline = new Feed((_,_,_) => throw new HttpRequestException());
        try { offline.Check(null, false, default).GetAwaiter().GetResult(); throw new InvalidDataException("offline expected"); }
        catch (HttpRequestException) { }
        Console.WriteLine("PASS update guards and offline fallback");
    }
}

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HexParty;

// This is a data-only format. IDs must belong to the installed icon atlas.
// A release that changes the vocabulary requires reviewed rules and artwork.
internal sealed record CoreSet(int Games, string[] Items, bool Ordered);
internal sealed record FirstItem(int Games, string Item, string Style);
internal sealed record SampleRow(int Games, int Wins, int Rank, int Equipped, Dictionary<string, int> Aug,
    Dictionary<string, int> Gear, CoreSet[] Builds, FirstItem[] Fate, Dictionary<string, int[]> Spells,
    int Range, Dictionary<string, double> Stats);
internal sealed record GearRow(int Price, int Sell, string Description, Dictionary<string, double> Stats);
internal sealed record UpdatePack(string Patch, string Version, int Seq, DateTimeOffset At,
    DateTimeOffset Window, long Valid, Dictionary<string, SampleRow> Heroes,
    Dictionary<string, GearRow> Items, Dictionary<string, string> Tips, Dictionary<string, string> Checks)
{
    internal static readonly string[] Champions = ["hp", "hpperlevel", "armor", "armorperlevel", "spellblock",
        "spellblockperlevel", "attackdamage", "attackdamageperlevel", "attackspeed", "attackspeedperlevel"];
    internal static readonly string[] Modifiers = ["FlatMagicDamageMod", "FlatHPPoolMod", "FlatPhysicalDamageMod",
        "FlatArmorMod", "FlatSpellBlockMod", "PercentAttackSpeedMod", "FlatCritChanceMod", "PercentLifeStealMod"];
    private static readonly HashSet<string> Spells = ["1", "4", "6", "7", "13", "14", "21", "32"];
    internal static bool IsPatch(string patch) => Regex.IsMatch(patch, @"\A[1-9][0-9]?\.[1-9][0-9]?\z");
    internal static bool CorrectBuild(string build, string patch) => build.StartsWith(patch + ".", StringComparison.Ordinal)
        && Regex.IsMatch(build, @"\A[1-9][0-9]?\.[1-9][0-9]?\.[1-9][0-9]{0,3}\z");
    internal static void Demand(bool ok, string key)
    {
        if (!ok) throw new InvalidDataException(key);
    }

    internal static bool Eligible(string patch, string build, int seq, DateTimeOffset at, UpdatePack? prior)
    {
        if (!IsPatch(patch) || !CorrectBuild(build, patch) || seq is < 1 or > 999999 ||
            at > DateTimeOffset.UtcNow.AddHours(12) || at < (prior?.At ?? Catalog.BuiltAt)) return false;
        var bundled = prior?.Seq ?? Catalog.BuiltSeq;
        return seq >= bundled && System.Version.Parse(build) >= System.Version.Parse(prior?.Version ?? Catalog.BuiltVersion)
            && (seq > bundled || patch == (prior?.Patch ?? Catalog.BuiltPatch) && at == (prior?.At ?? Catalog.BuiltAt));
    }

    internal void Validate(UpdatePack? prior = null)
    {
        Demand(Eligible(Patch, Version, Seq, At, prior) && At > Window && (At - Window).TotalDays <= 180 &&
            Valid is > 0 and <= 999999999, "release");
        Demand(Catalog.Heroes.SetEquals(Heroes.Keys) && Items.Count == Catalog.Items.Count + Catalog.Boots.Count &&
            Tips.Count == Catalog.Cards.Count && Catalog.Cards.Keys.All(Tips.ContainsKey), "coverage");
        Demand(Checks.Count == Feed.Files.Length + 4 && Checks.Values.All(x => Regex.IsMatch(x, @"\A[0-9a-f]{64}\z")) &&
            Feed.Files.Concat(["heroes", "augments", "champions", "items"]).All(Checks.ContainsKey), "checks");
        Demand(Heroes.Values.Sum(h => (long)h.Games) == Valid * 10 && Heroes.Values.Sum(h => (long)h.Wins) == Valid * 5 &&
            Heroes.Values.Select(h => h.Rank).Distinct().Count() == Heroes.Count, "sample totals");
        foreach (var h in Heroes.Values)
        {
            Demand(h.Games > 0 && h.Games <= Valid && h.Wins >= 0 && h.Wins <= h.Games &&
                h.Equipped >= 0 && h.Equipped <= h.Games && h.Rank > 0 && h.Rank <= Heroes.Count &&
                h.Range is >= 50 and <= 1500 && h.Stats.Count == Champions.Length &&
                Champions.All(k => h.Stats[k] is >= 0 and <= 2000) &&
                h.Stats["hp"] > 0 && h.Stats["attackdamage"] > 0 && h.Stats["attackspeed"] is > 0 and < 5, "hero values");
            Demand(h.Aug.Count > 0 && h.Aug.All(x => Catalog.Cards.ContainsKey(x.Key) && x.Value > 0 && x.Value <= h.Games) &&
                h.Gear.Count > 0 && h.Gear.All(x => Catalog.Items.Contains(x.Key) && x.Value > 0 && x.Value <= h.Equipped), "sample IDs");
            Demand(h.Builds.Length is > 0 and <= 6 && h.Builds.All(b => b.Items.Length == 3 &&
                b.Items.All(Catalog.Items.Contains) && b.Items.Distinct().Count() == 3 && b.Games > 0 && b.Games <= h.Games) &&
                h.Fate.Length <= 12 && h.Fate.All(f => f.Style is "AD" or "AP" or "坦克" or "不拆" &&
                    Catalog.Items.Contains(f.Item) && f.Games > 0 && f.Games <= h.Games), "routes");
            Demand(h.Spells.Count is > 0 and <= 28 && h.Spells.Values.Sum(x => (long)x[0]) == h.Games && h.Spells.All(p =>
            {
                var ids = p.Key.Split('+');
                var v = p.Value;
                return ids.Length == 2 && ids[0] != ids[1] && ids.All(Spells.Contains) && v.Length == 3 &&
                    v[0] > 0 && v[1] >= 0 && v[1] <= v[0] && v[2] is 0 or 1;
            }), "spells");
        }
        foreach (var (id, row) in Items)
            Demand((Catalog.Items.Contains(id) || Catalog.Boots.Contains(id)) && row.Price is > 0 and <= 19999 &&
                row.Sell >= 0 && row.Sell <= row.Price && row.Description.Length <= 2400 &&
                row.Description.StartsWith("<stats>") && row.Description.EndsWith("</stats>") &&
                row.Stats.All(x => Modifiers.Contains(x.Key) && x.Value is >= 0 and <= 5000), "gear");
        Demand(Tips.Values.All(x => x.Length <= 512 && x.IndexOfAny(['<','>','@','\0']) < 0), "tips");
    }

    // Convert pinned, checksum-verified public files into the same fields as the offline snapshot.
    // Augment and item success rates are never kept, exposed or used as recommendation scores.
    internal static UpdatePack Read(Dictionary<string, byte[]> sources, Release release, UpdatePack? prior)
    {
        JsonElement File(string name) => JsonSerializer.Deserialize<JsonElement>(sources[name]);
        var meta = File("meta.json");
        var characters = File("heroes.json");
        var rare = File("augments.json");
        var gear = File("item_metadata.json");
        var kits = File("core_builds.json");
        var first = File("hero_augment_items.json");
        var equip = File("equipment_recommendation_heroes.json");
        var frequencies = File("hero_items.json");
        var cards = File("hero_augments.json");
        var spells = File("hero_spells.json");
        var cn = File("heroes");
        var tc = cn.GetProperty("hero").EnumerateArray().ToDictionary(h => h.Str("heroId"));
        var descriptions = File("augments").Rows().Where(a => a.Str("mode").Split(',').Any(m => m.Trim() == "KIWI"))
            .ToDictionary(a => a.Str("augmentID"));
        var data = File("champions");
        var items = File("items");
        var dd = data.GetProperty("data").EnumerateObject().ToDictionary(p => p.Value.Str("key"), p => p.Value);
        Demand(data.Str("version") == release.Version && items.Str("version") == release.Version &&
            cn.Str("version") == release.Patch && meta.Str("patch") == release.Patch && meta.Str("mode") == "normal" &&
            meta.Id("schema_version") == 1 && meta.Id("hero_participations") == release.Valid * 10 &&
            meta.Prop("snapshot_at").GetDateTimeOffset() == release.At, "different releases");
        Demand(Catalog.Heroes.SetEquals(tc.Keys) && Catalog.Heroes.SetEquals(dd.Keys) &&
            Catalog.Heroes.SetEquals(characters.EnumerateObject().Select(x => x.Name)) &&
            rare.EnumerateObject().Count() == Catalog.Cards.Count && Catalog.Items.SetEquals(gear.EnumerateObject()
                .Where(r => r.Value.Str("category") == "complete_equipment").Select(r => r.Name)), "catalog changed");
        static int Num(JsonElement x, string name) => x.GetProperty(name).GetInt32();
        static Dictionary<string, int> Counts(JsonElement map) =>
            map.EnumerateObject().ToDictionary(p => p.Name, p => Num(p.Value, "games"));
        static string Name(string value) => value.Replace("·", "").Replace(" ", "");
        var samples = new Dictionary<string, SampleRow>();
        foreach (var id in Catalog.Heroes)
        {
            var h = characters.GetProperty(id);
            var d = dd[id];
            Demand(Name(h.Str("name")) == Name(Catalog.HeroNames[id]) &&
                Name(tc[id].Str("title")) == Name(h.Str("name")) && tc[id].Str("alias").Equals(d.Str("id"), StringComparison.OrdinalIgnoreCase),
                "champion name changed");
            var stats = d.GetProperty("stats");
            samples[id] = new(Num(h, "games"), Num(h, "wins"), Num(h, "rank"), Num(equip.GetProperty(id), "games"),
                Counts(cards.GetProperty(id)), Counts(frequencies.GetProperty(id)),
                kits.GetProperty(id).Rows().Select(b => new CoreSet(Num(b, "games"),
                    b.GetProperty("items").Rows().Select(i => i.ToString()).ToArray(), b.GetProperty("ordered").GetBoolean())).ToArray(),
                first.Prop(id).Prop("3081").Prop("items").Rows().Select(f => new FirstItem(Num(f, "games"), f.Str("item"), f.Str("style"))).ToArray(),
                spells.GetProperty(id).EnumerateObject().ToDictionary(p => p.Name, p => {
                    var n = Num(p.Value, "games");
                    return new[] { n, Num(p.Value, "wins"), n < 3000 || p.Value.Flag("low_sample") == true ? 1 : 0 };
                }), Num(stats, "attackrange"), Champions.ToDictionary(k => k, k => stats.GetProperty(k).GetDouble()));
        }
        var equipment = new Dictionary<string, GearRow>();
        foreach (var id in Catalog.Items.Concat(Catalog.Boots))
        {
            var d = items.GetProperty("data").GetProperty(id);
            var gold = d.GetProperty("gold");
            if (Catalog.Gear.TryGetValue(id, out var known))
                Demand(d.Str("name") == known.Name && gear.Prop(id).Str("name") == known.Name &&
                    gear.Prop(id).Id("total") == gold.Id("total"), "inconsistent item");
            else Demand(Catalog.BootNames.TryGetValue(id, out var boot) && d.Str("name") == boot, "inconsistent boot");
            var description = d.Str("description");
            int from = description.IndexOf("<stats>", StringComparison.Ordinal),
                until = description.IndexOf("</stats>", StringComparison.Ordinal);
            Demand(from >= 0 && until > from, "missing item stats");
            equipment[id] = new(Num(gold, "total"), Num(gold, "sell"), description[from..(until + 8)],
                d.GetProperty("stats").EnumerateObject().Where(p => Modifiers.Contains(p.Name))
                    .ToDictionary(p => p.Name, p => p.Value.GetDouble()));
        }
        var tips = new Dictionary<string, string>();
        foreach (var (id, name) in Catalog.Cards)
        {
            Demand(rare.Prop(id).Str("name") == name && rare.Prop(id).Str("rarity") == Catalog.Marks[id].Tier &&
                descriptions[id].Str("name_cn") == name, "augment identity");
            // An empty or PBE tooltip cannot supersede the reviewed local summary.
            var entry = descriptions[id];
            tips.Add(id, entry.Str("isPBE") == "0" ? entry.Str("tooltip").Trim() : "");
        }
        var result = new UpdatePack(release.Patch, release.Version, release.Seq, release.At, release.Window,
            release.Valid, samples, equipment, tips, sources.ToDictionary(x => x.Key, x => Convert.ToHexStringLower(SHA256.HashData(x.Value))));
        result.Validate(prior);
        return result;
    }
}

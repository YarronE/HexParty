using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexParty;

internal static class Assets
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    public static Stream Open(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidDataException(name);
    public static string Text(string name)
    {
        using var reader = new StreamReader(Open(name), Encoding.UTF8);
        return reader.ReadToEnd();
    }
    public static byte[] Bytes(string name)
    {
        using var input = Open(name);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }
}

// Shared catalog generated from the portable UI. Never forward names supplied by the client.
internal static class Catalog
{
    public static readonly string BuiltPatch, BuiltVersion;
    public static readonly int BuiltSeq;
    public static readonly DateTimeOffset BuiltAt;
    public static readonly Dictionary<string, string> BuiltChecks = new(), Effects;
    public static readonly Dictionary<string, Dictionary<string,double>> BaseStats, BaseGear;
    public static readonly Dictionary<string, string> Cards = new();
    public static readonly HashSet<string> Heroes = new();
    public static readonly Dictionary<string, string> HeroNames = new();
    public static readonly Dictionary<string, (int Tile, string Tier)> Marks = new();
    public static readonly HashSet<string> Items = new();
    public static readonly Dictionary<string, (string Name, int Price, int Tile)> Gear = new();
    public static readonly HashSet<string> Boots = new();
    public static readonly Dictionary<string,string> BootNames;
    private static readonly Dictionary<string, string> ByName = new(StringComparer.OrdinalIgnoreCase);
    private static string Key(string value) => new(value.Where(char.IsLetterOrDigit).ToArray());
    static Catalog()
    {
        using var file = Assets.Open("catalog.json");
        using var doc = JsonDocument.Parse(file);
        Effects = doc.RootElement.GetProperty("effects").Deserialize<Dictionary<string,string>>()!;
        BaseStats = doc.RootElement.GetProperty("champions").Deserialize<Dictionary<string,Dictionary<string,double>>>()!;
        BootNames = doc.RootElement.GetProperty("bootNames").Deserialize<Dictionary<string,string>>()!;
        BaseGear = doc.RootElement.GetProperty("stats").Deserialize<Dictionary<string,Dictionary<string,double>>>()!;
        var meta = doc.RootElement.GetProperty("meta");
        BuiltPatch = meta.Str("patch");
        BuiltVersion = doc.RootElement.Str("version");
        BuiltSeq = int.Parse(meta.Str("ref").Split("-v").Last(), System.Globalization.CultureInfo.InvariantCulture);
        BuiltAt = meta.GetProperty("at").GetDateTimeOffset();
        foreach (var p in meta.GetProperty("checks").EnumerateObject()) BuiltChecks.Add(p.Name, p.Value.GetString()!);
        foreach (var h in doc.RootElement.Prop("heroes").Rows())
        {
            var id = h.Str("id");
            Heroes.Add(id);
            HeroNames[id] = h.Prop("names")[0].GetString()!;
            foreach (var name in h.Prop("names").Rows())
            {
                var key = Key(name.GetString()!);
                if (key.Length == 0) continue;
                if (!ByName.TryAdd(key, id) && ByName[key] != id) ByName[key] = "";
            }
        }
        foreach (var mark in doc.RootElement.Prop("symbols").Rows())
            Marks.Add(mark.Str("id"), (Heroes.Count + Marks.Count, mark.Str("rarity")));
        foreach (var i in doc.RootElement.Prop("items").Rows()) Items.Add(i.GetString()!);
        foreach (var item in doc.RootElement.Prop("gear").Rows())
            Gear.Add(item.Str("id"), (item.Str("name"), item.Prop("price").GetInt32(), Gear.Count));
        foreach (var shoe in doc.RootElement.Prop("boots").Rows()) Boots.Add(shoe.GetString()!);
        foreach (var card in doc.RootElement.Prop("cards").EnumerateObject())
            Cards.Add(card.Name, card.Value.GetString()!);
    }

    internal static string DraftHero(Title result)
    {
        var name = Key(result.Text);
        if (name.Length == 0 || result.Confidence < (name.Length == 1 ? .96f : .82f)) return "";
        return ByName.TryGetValue(name, out var id) ? id : "";
    }

    public static string Hero(JsonElement p)
    {
        if (Heroes.Contains(p.Str("championId"))) return p.Str("championId");
        var raw = p.Str("rawChampionName").Split('_').Last();
        foreach (var name in new[] { raw, p.Str("championName") })
            if (ByName.TryGetValue(Key(name), out var id) && id != "") return id;
        return "";
    }
}

internal static class Fields
{
    public static JsonElement Prop(this JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) ? value : default;
    public static IEnumerable<JsonElement> Rows(this JsonElement node) =>
        node.ValueKind == JsonValueKind.Array ? node.EnumerateArray() : [];
    public static string Str(this JsonElement node, string name)
    {
        var x = node.Prop(name);
        return x.ValueKind is JsonValueKind.String or JsonValueKind.Number ? x.ToString() : "";
    }
    public static long Id(this JsonElement node, string name) =>
        long.TryParse(node.Str(name), out var id) && id > 0 ? id : 0;
    public static bool? Flag(this JsonElement node, string name) => node.Prop(name).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };
    public static int? Metric(this JsonElement node, params string[] keys)
    {
        foreach (var k in keys)
            if (int.TryParse(node.Str(k), out var value) && value is >= 0 and <= 9999999) return value;
        return null;
    }
}

internal sealed record Player(string Hero, int K, int D, int A, int? Hit = null, int? Tank = null,
    int? Save = null, int? Cc = null);
internal sealed record Draft(string Hero, string[] Allies, string[] Bench, string[]? Offers = null);
internal sealed record Opponent(string Hero, string[] Items, string[]? Augments = null, int? Level = null, string Boots = "");
internal sealed record Flow(string Phase, long Game, long Queue, string Mode)
{
    public bool Ranked => Queue is 420 or 440;
    public bool RankedSelect => Ranked && Phase == "ChampSelect";
    public bool Mayhem => Queue is 2400 or 2401 or 2403 or 2405 or 2410 or 2450 or 3240 or 3270 or 3280 || Mode == "KIWI";
    public bool InGame => Phase is "InProgress" or "GameStart" or "Reconnect";
    public bool Finished => Phase is "WaitingForStats" or "PreEndOfGame" or "EndOfGame";
    public static Flow Read(JsonElement node)
    {
        var data = node.Prop("gameData");
        var queue = data.Prop("queue");
        return new(node.Str("phase"), data.Id("gameId"), queue.Id("id"), queue.Str("gameMode"));
    }
}
internal readonly record struct EventAnchor(int Id, double Time);
internal sealed record Live(string Hero, string[] Allies, string[] Enemies, string[] Items,
    Player[] Players, double Time, bool Ended, bool? Win, int Team, string[]? Completed = null, string Boots = "",
    [property: JsonIgnore] EventAnchor? Anchor = null, Opponent[]? Opponents = null, int? Level = null, int? Gold = null);

internal sealed record Final(Player[] Players, bool? Win, string Source, string[]? Augments = null);

// One small, typed envelope. No raw frame, account identifiers, game IDs, credentials or raw JSON in the web view.
internal sealed record Update(string Kind, string Hero = "", string[]? Allies = null, string[]? Enemies = null,
    string[]? Items = null, string[]? Cards = null, string[]? Bench = null, Final? Report = null,
    string Status = "", bool Preview = false, int Frame = 0, long Round = 0,
    long Offer = 0, int Slot = -1, [property: JsonIgnore] long Lease = 0, string[]? Completed = null,
    string Boots = "", bool Visual = false, Opponent[]? Opponents = null, string[]? Offers = null,
    BoardMark[]? Board = null, RankDraft? Ranked = null, int? Level = null, int? Gold = null);

internal sealed record DraftLine(string Id, string Reason);
internal sealed record Advice(string Title, string Tag, string Reason, bool Highlight);
internal sealed record Hud(string Hero, string Ally, string Enemy, string Build, Advice[] Cards,
    string Picks = "", string Why = "", string[]? Gear = null, string Sell = "", string Counter = "", string Keep = "",
    DraftLine[]? Draft = null, string DraftTitle = "", int? TradeCost = null)
{
    public bool Valid() => Draft == null && Hero?.Length is > 0 and < 32 && Ally?.Length < 72 && Enemy?.Length < 72 &&
        Build?.Length < 96 && Picks?.Length < 128 && Why?.Length < 96 &&
        (TradeCost == null || Sell != "" && TradeCost is >= -19999 and <= 19999) &&
        Sell != null && (Sell == "" || Catalog.Items.Contains(Sell) &&
            Gear is { Length: 1 } && Gear[0] != Sell) &&
        Counter?.Length < 96 && Keep?.Length < 80 &&
        Gear is { Length: <= 2 } && Gear.Distinct().Count() == Gear.Length &&
        Gear.All(id => id != null && Catalog.Gear.ContainsKey(id)) &&
        Cards?.Length is 0 or 3 or 4 && Cards.All(c => c != null &&
        c.Title?.Length is > 0 and < 32 && c.Tag?.Length < 36 && c.Reason?.Length < 160);
}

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
    public static readonly Dictionary<string, string> Cards = new();
    public static readonly HashSet<string> Heroes = new();
    public static readonly HashSet<string> Items = new();
    private static readonly Dictionary<string, string> ByName = new(StringComparer.OrdinalIgnoreCase);
    private static string Key(string value) => new(value.Where(char.IsLetterOrDigit).ToArray());
    static Catalog()
    {
        using var file = Assets.Open("catalog.json");
        using var doc = JsonDocument.Parse(file);
        foreach (var h in doc.RootElement.Prop("heroes").Rows())
        {
            var id = h.Str("id");
            Heroes.Add(id);
            foreach (var name in h.Prop("names").Rows())
            {
                var key = Key(name.GetString()!);
                if (key.Length == 0) continue;
                if (!ByName.TryAdd(key, id) && ByName[key] != id) ByName[key] = "";
            }
        }
        foreach (var i in doc.RootElement.Prop("items").Rows()) Items.Add(i.GetString()!);
        foreach (var card in doc.RootElement.Prop("cards").EnumerateObject())
            Cards.Add(card.Name, card.Value.GetString()!);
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
internal sealed record Draft(string Hero, string[] Allies, string[] Bench);
internal sealed record Flow(string Phase, long Game, long Queue, string Mode)
{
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
internal sealed record Live(string Hero, string[] Allies, string[] Enemies, string[] Items,
    Player[] Players, double Time, bool Ended, bool? Win, int Team, string[]? Completed = null);

internal sealed record Final(Player[] Players, bool? Win, string Source, string[]? Augments = null);

// One small, typed envelope. No raw frame, account identifiers, game IDs, credentials or raw JSON in the web view.
internal sealed record Update(string Kind, string Hero = "", string[]? Allies = null, string[]? Enemies = null,
    string[]? Items = null, string[]? Cards = null, string[]? Bench = null, Final? Report = null,
    string Status = "", bool Preview = false, int Frame = 0, long Round = 0,
    long Offer = 0, int Slot = -1, [property: JsonIgnore] long Lease = 0, string[]? Completed = null);

internal sealed record Advice(string Title, string Tag, string Reason, bool Highlight);
internal sealed record Hud(string Hero, string Ally, string Enemy, string Build, Advice[] Cards,
    string Picks = "", string Why = "")
{
    public bool Valid() => Hero?.Length is > 0 and < 32 && Ally?.Length < 72 && Enemy?.Length < 72 &&
        Build?.Length < 96 && Picks?.Length < 128 && Why?.Length < 96 &&
        Cards?.Length is 0 or 3 or 4 && Cards.All(c => c != null &&
        c.Title?.Length is > 0 and < 32 && c.Tag?.Length < 36 && c.Reason?.Length < 160);
}

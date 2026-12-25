using System.Text.Json;

namespace HexParty;

// An explicit preference is the only new persistent data. No WebView path or free text is accepted.
internal sealed record RankPreferences(string Role, string Style, string[] Stars)
{
    internal static RankPreferences Empty => new("", "auto", []);
    internal static string Position(string value) => value switch
    {
        "top" => "上路", "jungle" => "打野", "middle" => "中路", "bottom" => "下路", "utility" => "辅助", _ => ""
    };
    internal static string StyleName(string value) => value switch
    {
        "auto" => "看阵容", "tank" => "扛伤", "damage" => "输出", "engage" => "开团",
        "protect" => "保护", "poke" => "消耗", _ => ""
    };
    internal static RankPreferences? Read(JsonElement data)
    {
        var role = data.Str("role");
        var style = data.Str("style");
        var stars = data.Prop("stars");
        if ((role != "" && Position(role) == "") || StyleName(style) == "" ||
            stars.ValueKind != JsonValueKind.Array || stars.GetArrayLength() > Catalog.Heroes.Count)
            return null;
        var ids = stars.Rows().Select(x => x.ValueKind == JsonValueKind.String ? RankDraft.Hero(x.ToString()) : "")
            .Distinct().ToArray();
        return ids.Contains("") ? null : new(role, style, ids);
    }
}

internal sealed class RankStore(string? file)
{
    internal static RankStore Local(bool smoke) => new(smoke ? null :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HexParty", "RankedPreferences.json"));

    private RankPreferences? cached;
    internal RankPreferences Load()
    {
        if (cached != null) return cached;
        try
        {
            if (file != null && File.Exists(file))
            {
                using var stream = File.OpenRead(file);
                if (stream.Length > 8192) return RankPreferences.Empty;
                using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 4 });
                return cached = RankPreferences.Read(doc.RootElement) ?? RankPreferences.Empty;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return RankPreferences.Empty;
    }
    internal bool Save(JsonElement input)
    {
        var data = RankPreferences.Read(input);
        if (data == null) return false;
        if (file == null) { cached = data; return true; }
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (data.Role == "" && data.Style == "auto" && data.Stars.Length == 0)
            {
                if (File.Exists(file)) File.Delete(file);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    JsonSerializer.Serialize(stream, data, Assets.Json);
                File.Move(temp, file, true);
            }
            cached = data;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }
}

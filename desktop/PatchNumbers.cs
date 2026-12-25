using System.Globalization;
using System.Text.RegularExpressions;

namespace HexParty;

internal sealed record PatchNumber(string Kind, string Id, string Stat, double From, double To);

// The offline comparison and optional analysis share the same bounded numeric
// differences. Never include remote prose or inferred skill changes in a prompt.
internal static class PatchNumbers
{
    private static readonly Dictionary<string,string> Labels = new()
    {
        ["hp"]="生命值", ["hpperlevel"]="成长生命", ["armor"]="护甲", ["armorperlevel"]="成长护甲",
        ["spellblock"]="魔抗", ["spellblockperlevel"]="成长魔抗", ["attackdamage"]="攻击力",
        ["attackdamageperlevel"]="成长攻击", ["attackspeed"]="攻速", ["attackspeedperlevel"]="成长攻速%",
        ["attackrange"]="攻击距离", ["price"]="售价", ["sell"]="卖回金币", ["FlatMagicDamageMod"]="法强",
        ["FlatHPPoolMod"]="生命值", ["FlatPhysicalDamageMod"]="攻击力", ["FlatArmorMod"]="护甲",
        ["FlatSpellBlockMod"]="魔抗", ["PercentAttackSpeedMod"]="攻速%", ["FlatCritChanceMod"]="暴击率%",
        ["PercentLifeStealMod"]="生命偷取%", ["haste"]="技能急速", ["healShield"]="治疗和护盾强度%",
        ["critDamage"]="暴击伤害%", ["armorPen"]="护甲穿透%", ["magicPen"]="法术穿透%",
        ["lethality"]="穿甲", ["flatMagicPen"]="固定法穿"
    };

    // These fields are absent from DDragon's machine-readable stats. The
    // renderer validates the entire stats block before acknowledging a pack.
    private static readonly Dictionary<string,string> Extra = new()
    {
        ["技能急速"]="haste", ["%治疗和护盾强度"]="healShield", ["%暴击伤害"]="critDamage",
        ["%护甲穿透"]="armorPen", ["%法术穿透"]="magicPen", ["穿甲"]="lethality", ["法术穿透"]="flatMagicPen"
    };
    private static readonly Regex Field = new(@"<attention>([0-9]{1,5}(?:\.[0-9]{1,6})?)(%?)</attention>([^<>]{1,30})",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    internal static PatchNumber[] Compare(UpdatePack pack)
    {
        var result = new List<PatchNumber>();
        void Compare(string kind, string id, Dictionary<string,double> prior, Dictionary<string,double> now)
        {
            foreach (var (key, label) in Labels)
            {
                var from = prior.GetValueOrDefault(key);
                var to = now.GetValueOrDefault(key);
                if (from == to || key == "attackdamageperlevel" && (from == 0 || to == 0)) continue;
                int scale = kind == "item" && label.EndsWith('%') ? 100 : 1;
                result.Add(new(kind, id, label, Math.Round(from * scale, 6), Math.Round(to * scale, 6)));
            }
        }
        foreach (var (id,row) in pack.Heroes)
            Compare("hero", id, Catalog.BaseStats[id], new(row.Stats) { ["attackrange"]=row.Range });
        foreach (var (id,row) in pack.Items)
        {
            var now = new Dictionary<string,double>(row.Stats) { ["price"]=row.Price, ["sell"]=row.Sell };
            foreach (Match line in Field.Matches(row.Description))
            {
                var unit = line.Groups[2].Value;
                if (Extra.TryGetValue(unit + line.Groups[3].Value.TrimEnd(), out var key))
                    now[key] = double.Parse(line.Groups[1].Value, CultureInfo.InvariantCulture) / (unit == "%" ? 100 : 1);
            }
            Compare("item", id, Catalog.BaseGear[id], now);
        }
        return result.ToArray();
    }
}

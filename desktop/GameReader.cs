using System.Text.Json;

namespace HexParty;

internal static class GameReader
{
    // Riot ID may be split across two properties. Never guess from a partial
    // name, array position or an anonymous spectator response.
    private static string Identity(JsonElement p)
    {
        if (p.Str("riotId") is { Length: > 0 } full) return full;
        var gameName = p.Str("riotIdGameName");
        var tag = p.Str("riotIdTagLine");
        return gameName != "" && tag != "" ? gameName + "#" + tag : "";
    }

    private static int Self(JsonElement active, JsonElement[] roster)
    {
        var id = Identity(active);
        var name = active.Str("summonerName");
        var matching = new List<int>();
        for (var i = 0; i < roster.Length; i++)
        {
            var other = Identity(roster[i]);
            if (id != "" && other != "")
            {
                if (string.Equals(id, other, StringComparison.OrdinalIgnoreCase)) matching.Add(i);
            }
            else if (name != "" && name == roster[i].Str("summonerName")) matching.Add(i);
        }
        return matching.Count == 1 ? matching[0] : -1;
    }

    // Only the personal choice list is relevant before assignment. Some clients
    // keep returning it after assignment, even after a swap. Never merge it
    // into the public bench or infer choices from another player's intent.
    public static bool WaitingForCards(JsonElement node)
    {
        if (node.Flag("allowSubsetChampionPicks") != true || node.Metric("localPlayerCellId") is not int cell) return false;
        var self = node.Prop("myTeam").Rows().Where(p => p.Metric("cellId") == cell).Take(2).ToArray();
        return self.Length == 1 && self[0].Str("championId") == "0" && Catalog.Hero(self[0]) == "";
    }

    public static Draft? Select(JsonElement node, JsonElement subset = default)
    {
        var cell = node.Metric("localPlayerCellId");
        if (cell == null) return null;
        var team = node.Prop("myTeam").Rows().ToArray();
        var me = team.Where(p => p.Metric("cellId") == cell).ToArray();
        if (me.Length != 1 || team.Length > 5) return null;
        var hero = Catalog.Hero(me[0]);
        var allies = team.Where(p => p.Metric("cellId") != cell).Select(Catalog.Hero)
            .Where(id => id != "" && id != hero).Distinct().Take(4).ToArray();
        if (hero == "")
        {
            if (!WaitingForCards(node)) return null;
            var ids = subset.Rows().Take(4).Select(v => v.ValueKind == JsonValueKind.Number ? v.ToString() : "").ToArray();
            if (ids.Length is not (2 or 3) || ids.Any(id => !Catalog.Heroes.Contains(id) || allies.Contains(id)) ||
                ids.Distinct().Count() != ids.Length) return null;
            return new("", allies, [], ids);
        }
        var bench = node.Flag("benchEnabled") == false ? [] : node.Prop("benchChampions").Rows().Select(Catalog.Hero)
            .Where(id => id != "" && id != hero && !allies.Contains(id)).Distinct().Take(14).ToArray();
        return new(hero, allies, bench);
    }

    public static Live? Current(JsonElement node, Flow? flow, out string notice)
    {
        var data = node.Prop("gameData");
        var mode = data.Str("gameMode");
        notice = "等待海克斯大乱斗";
        if (!(mode is "KIWI" or "ARAM_MAYHEM" ||
              (mode is "" or "ARAM" && flow?.Mayhem == true))) return null;
        if (!data.Prop("gameTime").IsNumber(out double seconds) || seconds is < -240 or > 86400) return null;
        var roster = node.Prop("allPlayers").Rows().ToArray();
        notice = "正在核对本局英雄";
        if (roster.Length is 0 or > 10) return null;
        var who = Self(node.Prop("activePlayer"), roster);
        if (who < 0) { notice = "无法唯一确认本人，已暂停识别"; return null; }
        var me = roster[who];
        var side = me.Str("team");
        if (side is not ("ORDER" or "CHAOS")) return null;
        var my = roster.Where(p => p.Str("team") == side)
            .OrderByDescending(p => p.Equals(me)).ToArray();
        var opposite = roster.Where(p => p.Str("team") == (side == "ORDER" ? "CHAOS" : "ORDER")).ToArray();
        var enemies = opposite.Select(Catalog.Hero).ToArray();
        var allies = my.Select(Catalog.Hero).ToArray();
        if (allies.Length is 0 or > 5 || enemies.Length > 5 ||
            allies.Any(string.IsNullOrEmpty) || enemies.Any(string.IsNullOrEmpty) ||
            allies.Distinct().Count() != allies.Length || enemies.Distinct().Count() != enemies.Length)
        {
            notice = "英雄名单不完整，等待更新";
            return null;
        }
        // Normalize upgraded tear items to the corresponding catalog entry. Completed
        // quest rewards consume one slot, even when two or three components disappear.
        var inventory = me.Prop("items").Rows().Select(i => i.Str("itemID")).Take(12).ToArray();
        var completed = inventory.Select(x => x switch
        {
            "228002" => "1156", "223069" => "1361", "226668" => "2141", _ => ""
        }).Where(Catalog.Cards.ContainsKey).Distinct().ToArray();
        var boots = inventory.FirstOrDefault(Catalog.Boots.Contains) ?? "";
        static IEnumerable<string> Finished(IEnumerable<string> ids) => ids.Select(x => x switch
        {
            "3040" => "3003", "3042" => "3004", "3121" => "3119", _ => x
        }).Where(Catalog.Items.Contains).Distinct();
        var own = Finished(inventory).Take(6 - completed.Length - (boots == "" ? 0 : 1)).ToArray();
        // Read only visible levels and the local player's spendable gold.
        // Missing is different from zero. Do not infer enemy gold or held augments.
        static int? Level(JsonElement row) => row.Metric("level") is int level and >= 1 and <= 30 ? level : null;
        var active = node.Prop("activePlayer");
        var gold = active.Prop("currentGold").IsNumber(out var balance) && balance is >= 0 and <= 999999
            ? (int?)Math.Floor(balance) : null;
        var opponents = opposite.Select((p, i) =>
        {
            var visible = p.Prop("items").Rows().Take(12).Select(x => x.Str("itemID")).ToArray();
            var shoes = visible.FirstOrDefault(Catalog.Boots.Contains) ?? "";
            return new Opponent(enemies[i], Finished(visible).Take(shoes == "" ? 6 : 5).ToArray(),
                Level: Level(p), Boots: shoes);
        }).ToArray();
        var players = ReadRows(my, "scores");
        var events = node.Prop("events").Prop("Events");
        var end = events.Rows().LastOrDefault(x => x.Str("EventName") == "GameEnd");
        bool? win = end.Str("Result") switch { "Win" => true, "Lose" or "Loss" => false, _ => null };
        notice = "对局已连接";
        var last = events.Rows().LastOrDefault();
        EventAnchor? anchor = last.Metric("EventID") is > 0 and int id &&
            last.Prop("EventTime").IsNumber(out var at) && at >= 0 && at <= seconds + 2
            ? new(id, at) : null;
        return new(allies[0], allies, enemies, own, players, seconds, end.ValueKind == JsonValueKind.Object,
            win, side == "ORDER" ? 100 : 200, completed, boots, anchor, opponents, Level(me) ?? Level(active), gold);
    }

    // The event endpoint includes the event at the requested index. Bind
    // the short tail to the same event number AND time as the verified roster.
    public static bool? EndSince(JsonElement events, Live game)
    {
        if (game.Anchor is not { } anchor || game.Ended) return null;
        bool connected = false;
        int id = anchor.Id;
        double at = anchor.Time;
        bool? result = null;
        foreach (var row in events.Prop("Events").Rows())
        {
            if (row.Metric("EventID") is not int next ||
                !row.Prop("EventTime").IsNumber(out double time) ||
                time < at || time > game.Time + 4 || row.Str("EventName") == "GameStart") return null;
            if (!connected)
            {
                if (next != id || time != at) return null;
                connected = true;
                continue;
            }
            if (next != id + 1 || result.HasValue) return null;
            id = next;
            at = time;
            if (row.Str("EventName") != "GameEnd") continue;
            if (time < game.Time - 2) return null;
            result = row.Str("Result") switch { "Win" => true, "Lose" or "Loss" => false, _ => null };
            if (!result.HasValue) return null;
        }
        return result;
    }

    private static bool IsNumber(this JsonElement node, out double value)
    {
        value = 0;
        return node.ValueKind == JsonValueKind.Number && node.TryGetDouble(out value) && double.IsFinite(value);
    }

    private static Player[] ReadRows(JsonElement[] members, string key)
    {
        var rows = new List<Player>(members.Length);
        foreach (var p in members)
        {
            var hero = Catalog.Hero(p);
            var stats = p.Prop(key);
            var k = stats.Metric("kills", "CHAMPIONS_KILLED", "KILLS");
            var d = stats.Metric("deaths", "NUM_DEATHS", "DEATHS");
            var a = stats.Metric("assists", "ASSISTS");
            if (hero == "" || k is null or > 999 || d is null or > 999 || a is null or > 999) return [];
            var hit = stats.Metric("totalDamageDealtToChampions", "TOTAL_DAMAGE_DEALT_TO_CHAMPIONS");
            var tank = stats.Metric("totalDamageTaken", "TOTAL_DAMAGE_TAKEN");
            // Total heal includes self-healing. Never substitute it for allied protection.
            var save = stats.Metric("totalHealsOnTeammates", "TOTAL_HEAL_ON_TEAMMATES", "TOTAL_HEALS_ON_TEAMMATES")
                     + stats.Metric("totalDamageShieldedOnTeammates", "TOTAL_DAMAGE_SHIELDED_ON_TEAMMATES");
            var cc = stats.Metric("timeCCingOthers", "TIME_CCING_OTHERS", "TIME_CCING_OTHERS_IN_SECONDS");
            rows.Add(new(hero, k.Value, d.Value, a.Value, hit, tank, save <= 9999999 ? save : null, cc));
        }
        if (rows.Count == 5 && rows.Any(p => p.K + p.A > rows.Sum(x => x.K))) return [];
        return rows.ToArray();
    }

    // Optional fields on already matched, local end-of-game data. They describe what
    // was held at the end, which may differ from a click after a random transformation.
    // If the payload contains conflicting or unknown IDs, fall back to our own notes.
    private static string[]? FinalAugments(JsonElement stats)
    {
        var ids = new List<string>(6);
        for (int slot = 1; slot <= 6; slot++)
        {
            var a = stats.Str($"playerAugment{slot}");
            var b = stats.Str($"PLAYER_AUGMENT_{slot}");
            if (a != "" && b != "" && a != b) return null;
            var id = a != "" ? a : b;
            if (id is "" or "0") continue;
            if (!Catalog.Cards.ContainsKey(id) || ids.Contains(id)) return null;
            ids.Add(id);
        }
        return ids.Count == 0 ? null : ids.ToArray();
    }

    public static Final? Result(JsonElement node, long expected, Live game, bool history)
    {
        // A recent game from another session must never end or overwrite this one.
        if (expected <= 0 || node.Id("gameId") != expected || node.Flag("invalid") == true) return null;
        JsonElement[] people;
        bool? win;
        if (history)
        {
            people = node.Prop("participants").Rows().Where(p => p.Id("teamId") == game.Team).ToArray();
            var team = node.Prop("teams").Rows().FirstOrDefault(t => t.Id("teamId") == game.Team);
            win = team.Flag("win") ?? team.Str("win") switch
            {
                "Win" => true,
                "Fail" or "Loss" or "Lose" => false,
                _ => null
            };
            win ??= people.FirstOrDefault().Prop("stats").Flag("win");
        }
        else
        {
            if (node.Id("championId") > 0 && node.Str("championId") != game.Hero) return null;
            var teams = node.Prop("teams").Rows().Where(t => t.Flag("isPlayerTeam") == true ||
                (t.Flag("isPlayerTeam") is null && t.Id("teamId") == game.Team)).ToArray();
            if (teams.Length != 1) return null;
            var team = teams[0];
            if (team.Id("teamId") is 100 or 200 && team.Id("teamId") != game.Team) return null;
            people = team.Prop("players").Rows().ToArray();
            win = team.Flag("isWinningTeam");
        }
        if (people.Length != 5 || game.Allies.Length != 5 ||
            !people.Select(Catalog.Hero).Order().SequenceEqual(game.Allies.Order())) return null;
        var rows = ReadRows(people, "stats");
        if (rows.Length != 5 || (game.Win != null && win != null && win != game.Win)) return null;
        var ordered = rows.OrderBy(r => Array.IndexOf(game.Allies, r.Hero)).ToArray();
        if (game.Players.Any(p => ordered.Any(r => r.Hero == p.Hero &&
            (r.K < p.K || r.D < p.D || r.A < p.A)))) return null;
        var self = people.Where(x => Catalog.Hero(x) == game.Hero).ToArray();
        var augments = self.Length == 1 ? FinalAugments(self[0].Prop("stats")) : null;
        return new(ordered, win ?? game.Win, history ? "history" : "result", augments);
    }
}

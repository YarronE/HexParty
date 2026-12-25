using System.Text.Json;

namespace HexParty;

// Only the local seat's role, public champion ids and eligibility reach the view.
// Actor cells are used to join a single response, never used as player identities.
internal sealed record RankDraft(long Queue, string Role, string Phase, string Mine, string Intent,
    string[] Allies, string[] Intents, string[] Enemies, string[] Bans, string[]? Pickable = null,
    string[]? Bannable = null, bool Visual = false, bool Held = false, string[]? Fixed = null, bool Verifying = false,
    [property: System.Text.Json.Serialization.JsonIgnore] long Game = 0)
{
    internal static string Hero(string value) => Catalog.Heroes.Contains(value) ? value : "";

    internal static string[]? Pool(JsonElement array)
    {
        if (array.ValueKind != JsonValueKind.Array) return null;
        // Missing is unknown. An explicit empty array means the client has no legal choices.
        return array.Rows().Select(x => x.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? Hero(x.ToString()) : "").Where(x => x != "").Distinct().Order().ToArray();
    }

    internal static RankDraft? Read(Flow flow, JsonElement session)
    {
        if (!flow.RankedSelect || session.Metric("localPlayerCellId") is not int me ||
            session.Flag("benchEnabled") == true || session.Flag("isSpectating") == true ||
            flow.Game > 0 && session.Id("gameId") is > 0 and var current && current != flow.Game)
            return null;
        var ours = session.Prop("myTeam").Rows().ToArray();
        var theirs = session.Prop("theirTeam").Rows().ToArray();
        if (ours.Length is < 1 or > 5 || theirs.Length > 5 ||
            ours.Count(x => x.Metric("cellId") == me) != 1) return null;
        var seats = ours.Concat(theirs).Select(x => x.Metric("cellId")).OfType<int>().ToArray();
        if (seats.Distinct().Count() != seats.Length) return null;

        var phase = session.Prop("timer").Str("phase").ToUpperInvariant();
        var actions = session.Prop("actions").Rows().SelectMany(group => group.Rows()).ToArray();
        var picks = actions.Where(a => a.Str("type") == "pick").ToArray();
        var banActions = actions.Where(a => a.Str("type") == "ban").ToArray();
        var banning = phase == "BAN" || banActions.Any(a =>
            a.Flag("isInProgress") == true && a.Flag("completed") != true);
        var phaseEnded = phase is "FINALIZATION" or "GAME_START";
        var completedBans = !banning && (phaseEnded || picks.Any(a =>
            a.Flag("completed") == true || a.Flag("isInProgress") == true));
        var bans = session.Prop("bans");
        var banned = (Pool(bans.Prop("myTeamBans")) ?? [])
            .Concat(completedBans ? Pool(bans.Prop("theirTeamBans")) ?? [] : [])
            .Concat(banActions.Where(a => a.Flag("completed") == true &&
                (a.Flag("isAllyAction") == true || completedBans))
                .Select(x => Hero(x.Str("championId"))))
            .Where(id => id.Length > 0).Distinct().Take(10).ToArray();

        string locked(JsonElement member, bool ally)
        {
            if (member.Metric("cellId") is not int cell) return "";
            var player = Hero(member.Str("championId"));
            var done = picks.FirstOrDefault(a => a.Metric("actorCellId") == cell &&
                a.Flag("completed") == true && a.Flag("isAllyAction") != !ally);
            // Swaps change the roster after the pick action. Ignore pending enemy choices,
            // championPickIntent and all account fields, even if populated in a fixture.
            if (done.ValueKind != JsonValueKind.Object && !phaseEnded) return "";
            return player != "" ? player : Hero(done.Str("championId"));
        }
        static string hover(JsonElement member)
        {
            var id = Hero(member.Str("championPickIntent"));
            return id != "" ? id : Hero(member.Str("championId"));
        }
        var self = ours.First(x => x.Metric("cellId") == me);
        var friends = ours.Where(x => x.Metric("cellId") != me).ToArray();
        var mine = locked(self, true);
        var allies = friends.Select(x => locked(x, true)).Where(x => x != "").Distinct().ToArray();
        var enemies = theirs.Select(x => locked(x, false)).Where(x => x != "").Distinct().ToArray();
        var taken = allies.Concat(enemies).Append(mine).Where(x => x != "").ToArray();
        if (taken.Distinct().Count() != taken.Length || taken.Intersect(banned).Any()) return null;
        var intents = friends.Where(x => locked(x, true) == "").Select(hover)
            .Where(x => x != "" && !taken.Contains(x) && !banned.Contains(x)).Distinct().ToArray();
        var intent = mine == "" ? hover(self) : "";
        if (taken.Contains(intent) || banned.Contains(intent)) intent = "";
        var role = self.Str("assignedPosition").ToLowerInvariant() switch
        {
            "top" => "top", "jungle" => "jungle", "middle" or "mid" => "middle",
            "bottom" or "bot" or "adc" => "bottom", "utility" or "support" => "utility", _ => ""
        };
        return new(flow.Queue, role, mine != "" || phaseEnded ? "locked" : banning ? "ban" : "pick",
            mine, intent, allies, intents, enemies, banned, Game: session.Id("gameId"));
    }

    internal static RankDraft WithPools(RankDraft first, RankDraft latest, string[]? picks, string[]? bans)
    {
        if (latest.Phase == "locked") return latest;
        // Never transfer a pool across a game or a phase boundary. A transitional
        // frame is hidden until the next poll can verify the new eligibility.
        if (latest.Phase != first.Phase || latest.Game != first.Game)
            return latest with { Pickable = [], Bannable = [], Verifying = true };
        return latest with { Pickable = picks, Bannable = bans };
    }

    internal Hud? Overlay(JsonElement payload)
    {
        var role = RankPreferences.Position(payload.Str("role"));
        var style = RankPreferences.StyleName(payload.Str("style"));
        var ban = Phase == "ban" && !Visual;
        if (Held || Verifying || Mine != "" || Phase == "locked") return null;
        if (role == "" && Role == "" && payload.Str("role") == "" && payload.Prop("tips") is { ValueKind: JsonValueKind.Array } tipsArray &&
            tipsArray.GetArrayLength() == 0)
            return new("", "", "", "", [], Draft: [], DraftTitle: "请在助手的排位 BP 页选择分路");
        if (role == "" || style == "" ||
            payload.Flag("ban") != ban || payload.Prop("tips").ValueKind != JsonValueKind.Array ||
            payload.Prop("tips").GetArrayLength() is < 1 or > 3) return null;
        var tips = new List<DraftLine>();
        bool blocked(string[] group, string key, string id) =>
            group.Contains(id) && !(Visual && Pool(payload.Prop("ignored").Prop(key))?.Contains(id) == true);
        var available = ban ? Bannable : Pickable;
        foreach (var line in payload.Prop("tips").Rows())
        {
            var id = Hero(line.Str("id"));
            var reason = line.Str("reason");
            if (id == "" || reason.Length is < 1 or >= 48 || reason.Any(char.IsControl) ||
                Fixed?.Contains(id) == true || Intents.Contains(id) ||
                blocked(Bans, "bans", id) || blocked(Allies, "allies", id) || blocked(Enemies, "enemies", id) ||
                ban && id == Intent || available != null && !available.Contains(id) || tips.Any(t => t.Id == id))
                return null;
            tips.Add(new(id, reason));
        }
        var title = (ban ? "建议禁用" : "选人建议") + "  ·  " + role + "  ·  " + style;
        if (Visual) title += "  ·  画面推断";
        return new("", "", "", "", [], Draft: tips.ToArray(), DraftTitle: title);
    }
}

// Keep authoritative restrictions through a short client outage. A new game,
// a different confirmed queue or leaving select immediately invalidates them.
internal sealed class RankContinuity
{
    private RankDraft? confirmed, last;
    private long lastSeen, lastLease, game, queue, lastConfirmed;
    internal long Epoch { get; private set; }
    internal RankDraft? Observe(Flow? flow, RankDraft? seen, bool differentMode, bool front,
        bool allowed, long lease, long now)
    {
        var nextGame = seen is { Game: > 0 } ? seen.Game : flow?.Game ?? 0;
        var nextQueue = flow?.Queue ?? seen?.Queue ?? 0;
        if (differentMode || flow is { RankedSelect: false } ||
            nextGame > 0 && game > 0 && nextGame != game ||
            nextQueue > 0 && queue > 0 && nextQueue != queue ||
            (last != null || confirmed != null) && now - lastSeen >= 20000 && (game == 0 || nextGame == 0))
        {
            confirmed = last = null;
            game = queue = 0;
            Epoch++;
        }
        if (differentMode || flow is { RankedSelect: false }) return null;
        if (confirmed != null && now - lastConfirmed >= 20000 && (game == 0 || nextGame == 0))
        {
            confirmed = last = null;
            game = queue = 0;
            Epoch++;
        }
        if (nextGame > 0) game = nextGame;
        if (nextQueue > 0) queue = nextQueue;
        if (last?.Visual == true && (!allowed || lease != lastLease)) last = null;
        if (seen?.Visual == true && !allowed) seen = null;
        if (seen == null)
        {
            // Never redraw this state. The editor can stay open during a short switch to the app.
            if (last == null || now - lastSeen >= 20000 || front && last.Visual) return null;
            return last with { Held = true };
        }
        lastSeen = now;
        lastLease = lease;
        if (seen.Verifying) return last = seen;
        if (confirmed is { Phase: "locked" } && seen.Phase != "locked")
            return last = confirmed;
        if (confirmed != null)
        {
            var prior = confirmed;
            seen = seen with
            {
                Queue = queue,
                Role = seen.Role != "" ? seen.Role : prior.Role,
                Pickable = seen.Pickable ?? (seen.Phase == prior.Phase ? prior.Pickable : null),
                Bannable = seen.Bannable ?? (seen.Phase == prior.Phase ? prior.Bannable : null)
            };
            if (seen.Visual)
            {
                var fixedIds = prior.Allies.Concat(prior.Enemies).Concat(prior.Bans).Distinct().ToArray();
                seen = seen with
                {
                    Fixed = fixedIds,
                    Allies = prior.Allies.Concat(seen.Allies.Except(fixedIds)).Take(4).ToArray(),
                    Enemies = prior.Enemies.Concat(seen.Enemies.Except(fixedIds)).Take(5).ToArray(),
                    Bans = prior.Bans.Concat(seen.Bans.Except(fixedIds)).Take(10).ToArray(),
                    Intent = fixedIds.Contains(seen.Intent) ? "" : seen.Intent
                };
            }
        }
        if (!seen.Visual)
        {
            confirmed = seen;
            lastConfirmed = now;
        }
        return last = seen;
    }
}

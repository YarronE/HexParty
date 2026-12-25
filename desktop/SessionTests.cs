using System.Runtime.InteropServices;
using System.Text.Json;

namespace HexParty;

internal static partial class SelfTest
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    internal static extern int WindowStyle(nint window, int index);
    [DllImport("user32.dll")]
    private static extern bool GetLayeredWindowAttributes(nint handle, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint Send(nint window, int message, nint wParam, nint lParam);

    private static void RunWindowTests()
    {
        using var panel = new GlassPanel(0);
        int focusCount = 0;
        panel.GotFocus += (_, _) => focusCount++;
        panel.Init();
        var styles = WindowStyle(panel.Handle, -20);
        Check((styles & 0x080800A0) == 0x080800A0, "click-through window styles");
        Check(Send(panel.Handle, 0x84, 0, 0) == -1 && Send(panel.Handle, 0x21, 0, 0) == 3, "transparent hit and no activation");
        using var gearPanel = new GlassPanel(OverlayArt.GearPanel);
        gearPanel.GotFocus += (_, _) => focusCount++;
        gearPanel.Init();
        Check((WindowStyle(gearPanel.Handle, -20) & 0x080800A0) == 0x080800A0 &&
            Send(gearPanel.Handle, 0x84, 0, 0) == -1 && Send(gearPanel.Handle, 0x21, 0, 0) == 3,
            "equipment does not capture the pointer or activate a window");
        var demoHud = new Hud("金克丝", "我方", "对方", "无尽之刃 / 卢安娜的飓风",
            Sample.Deck(1, false).Select(id => new Advice(Catalog.Cards[id], "强化联动", "搭配无尽", false)).ToArray(),
            "升级：无尽之刃", "暴击", ["3031", "3085"]);
        Check(Catalog.Gear.Count == Catalog.Items.Count && Catalog.Items.SetEquals(Catalog.Gear.Keys) &&
            Catalog.Gear["3031"].Name == "无尽之刃" && Catalog.Gear.Values.All(i => i.Price > 0), "offline gear catalog");
        Check(!(demoHud with { Gear = ["3031", "3031"] }).Valid() &&
            !(demoHud with { Gear = ["0"] }).Valid() && !(demoHud with { Gear = null }).Valid(),
            "only known distinct items in the strip");
        Check(!OverlayArt.CanShow(new(1920, 1080), OverlayArt.GearPanel, 0, 0), "full bag hides the strip");
        var v = SystemInformation.VirtualScreen;
        var area = new Rectangle(v.Left - 5000, v.Top - 4000, 2560, 1440);
        foreach (var surface in new[] { panel, gearPanel })
        {
            surface.Present(area, demoHud with { Cards = [] });
            Check(surface.Presented && focusCount == 0 && !surface.ContainsFocus && !surface.Enabled &&
                (WindowStyle(surface.Handle, -16) & 0x08000000) != 0 &&
                (WindowStyle(surface.Handle, -20) & 0x080800A8) == 0x080800A8 && !surface.Bounds.IntersectsWith(v),
                "native window present without focus");
            Check(GetLayeredWindowAttributes(surface.Handle, out _, out var opacity, out var flags) &&
                (flags & 2) != 0 && opacity >= 230, "native surface is not transparent to the viewer");
            surface.Withdraw();
            Check(!surface.Presented, "native withdrawal");
        }
        Console.WriteLine("PASS native overlay show and hide, no focus events, click-through, visible opacity, topmost");
        int painted = 0;
        foreach (int count in new[] { 0, 3, 4 })
        foreach (var size in new[] { new Size(1280, 720), new Size(1024, 768), new Size(1600, 900),
            new Size(1920, 1080), new Size(2560, 1440), new Size(3440, 1440), new Size(3840, 2160) })
        {
            var screen = new Rectangle(-size.Width, -40, size.Width, size.Height);
            var hud = demoHud with { Cards = count == 0 ? [] : Sample.Deck(count - 2, false)
                .Select(id => new Advice(Catalog.Cards[id], "强化联动", "搭配无尽", false)).ToArray() };
            Check(hud.Valid(), "valid HUD " + count);
            if (count == 0)
            {
                var empty = hud with { Picks = "", Gear = ["3031"] };
                var single = OverlayArt.BoundsFor(size, OverlayArt.GearPanel, empty);
                var pair = OverlayArt.BoundsFor(size, OverlayArt.GearPanel, hud);
                var swap = OverlayArt.BoundsFor(size, OverlayArt.GearPanel, empty with { Sell = "3094" });
                Check(single.Width < pair.Width * .65 && Math.Abs(single.Left + single.Right - size.Width) <= 1 &&
                    single.Height == pair.Height && swap == pair, "one suggestion shrinks, exchange keeps both icons");
                var bare = OverlayArt.BoundsFor(size, 0, empty);
                var pick = OverlayArt.BoundsFor(size, 0, hud);
                var threat = OverlayArt.BoundsFor(size, 0, hud with { Counter = "护甲 → 物理穿透" });
                Check(bare.Height < pick.Height && pick.Height < threat.Height && !bare.IntersectsWith(single) &&
                    !threat.IntersectsWith(pair), "hide empty rows without overlapping recommendations");
            }
            var panels = Enumerable.Range(0, OverlayArt.PanelCount).Where(i => OverlayArt.CanShow(size, i, count)).ToArray();
            Check(panels.Count(i => i is >= 1 and <= 4) == count && OverlayArt.CanShow(size, 0, 0), "full advice row");
            Check(panels.Contains(OverlayArt.GearPanel) == (count == 0), "build replaces advice after choice");
            foreach (int i in panels)
            {
                var r = OverlayArt.BoundsFor(size, i, hud);
                Check(!panels.Where(j => j != i).Any(j => r.IntersectsWith(OverlayArt.BoundsFor(size, j, hud))),
                    "panel collision");
                for (var slot = 0; slot < count; slot++)
                    Check(!r.IntersectsWith(CardReader.Region(size, slot, count)), "panel covers title");
                if (i == OverlayArt.GearPanel)
                {
                    Check(Math.Abs(r.Left + r.Right - size.Width) <= 1 && r.Height >= 65, "prominent centered item");
                    foreach (var layout in new[] { 3, 4 })
                        for (var slot = 0; slot < layout; slot++)
                            Check(!r.IntersectsWith(CardReader.Region(size, slot, layout)), "gear never covers OCR");
                }
                if (i > 0) Check(r.Bottom <= size.Height * .17, "tips stay above cards and button row");
                r.Offset(screen.Location);
                Check(screen.Contains(r), "multi-monitor negative position");
                using var bmp = new Bitmap(r.Width, r.Height);
                using var canvas = Graphics.FromImage(bmp);
                OverlayArt.Panel(canvas, r.Size, hud, i);
                painted++;
                Check(bmp.GetPixel(r.Width / 2, r.Height / 2).A > 0, "real overlay rendering at " + size);
            }
        }
        Console.WriteLine($"PASS transparent, non-activating windows and {painted} panels in 7 resolutions, 0/3/4 cards");
    }

    private static void RunParserTests()
    {
        using var client = new LocalClient();
        using var root = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(Assets.Text("riotgames.pem"));
        Check(!client.Valid(null) && !client.Valid(root), "TLS failure closed");
        var draft = GameReader.Select(Sample.Selection());
        Check(draft?.Hero == "222" && draft.Allies.Length == 4 && !draft.Allies.Contains("67") && draft.Bench.Length == 3, "draft");
        Check(GameReader.Select(default) == null, "missing draft");
        var waiting = Sample.Element(new
        {
            localPlayerCellId = 3, allowSubsetChampionPicks = true,
            myTeam = new[] { new { cellId = 3, championId = 0 }, new { cellId = 4, championId = 222 } },
            theirTeam = new[] { new { cellId = 5, championId = 54 } },
            benchChampions = new[] { new { championId = 45 } }
        });
        var three = Sample.Element(new[] { 875, 111, 266 });
        Check(GameReader.WaitingForCards(waiting) && GameReader.Select(waiting, three) is
            { Hero: "", Allies: ["222"], Bench: [], Offers: ["875", "111", "266"] } &&
            GameReader.Select(waiting, Sample.Element(new[] { 105, 26 }))?.Offers is ["105", "26"] &&
            GameReader.Select(Sample.Selection(), three) is { Hero: "222", Offers: null } &&
            GameReader.Select(waiting, Sample.Element(new[] { 222, 45 })) == null &&
            GameReader.Select(waiting, Sample.Element(new[] { 105, 105 })) == null &&
            GameReader.Select(waiting, Sample.Element(new[] { 105, 999999 })) == null &&
            GameReader.Select(waiting, Sample.Element(new[] { 105, 26, 24, 99 })) == null &&
            GameReader.Select(waiting) == null, "only show two or three valid personal cards before assignment");
        Console.WriteLine("PASS initial 2/3 cards, assignment supersedes stale subset, unknown choices ignored");
        var game = GameReader.Current(Sample.Response(), Sample.Playing, out _)!;
        Check(game is { Hero: "222", Team: 100 } && game.Allies[0] == "222" && game.Enemies.Length == 5 &&
            game.Items.SequenceEqual(["6676"]) && game.Players[0].K == 18, "self, teams, items");
        var sampleJson = System.Text.Json.Nodes.JsonNode.Parse(Sample.Response().GetRawText())!;
        sampleJson["activePlayer"]!["currentGold"] = 1144.98;
        var roster = sampleJson["allPlayers"]!.AsArray();
        var mine = roster.Single(row => (string?)row!["riotId"] == "Sample#0")!;
        mine["level"] = 18;
        roster.Single(row => (string?)row!["riotId"] == "Sample#5")!["level"] = 16;
        var parsed = GameReader.Current(System.Text.Json.JsonSerializer.SerializeToElement(sampleJson), Sample.Playing, out _)!;
        Check(parsed is {Level:18,Gold:1144} && parsed.Opponents!.Single(x => x.Hero == "67").Level == 16, "visible levels and spendable gold");
        sampleJson["activePlayer"]!["currentGold"] = -1;
        mine["level"] = 50;
        var absent = GameReader.Current(System.Text.Json.JsonSerializer.SerializeToElement(sampleJson), Sample.Playing, out _)!;
        Check(absent is {Level:null, Gold:null}, "invalid live metrics stay unknown");
        Console.WriteLine("PASS pack-level game inputs for quantitative recommendations");
        var upgraded = GameReader.Current(Sample.Response(inventory: [3040, 3042, 3121, 228002, 223069, 226668]),
            Sample.Playing, out _)!;
        Check(upgraded.Items.SequenceEqual(["3003", "3004", "3119"]) &&
            upgraded.Completed!.SequenceEqual(["1156", "1361", "2141"]), "upgraded and merged equipment");
        Check(new GameSession().Step(Sample.Playing, upgraded, 10, true)?.Completed?.Length == 3,
            "quest rewards reach the planner");
        foreach (var id in new[] { 1001, 3006, 3008, 3009, 3020, 3047, 3111, 3158 })
        {
            var wearing = GameReader.Current(Sample.Response(inventory: [id, 1052, 3102, 228002, 220013]), null, out _)!;
            var test = new GameSession();
            Check(wearing.Boots == id.ToString() && wearing.Items.SequenceEqual(["3102"]) &&
                test.Step(null, wearing, 100, true)?.Boots == id.ToString() &&
                test.Step(null, wearing with { Boots = "" }, 200, true)?.Boots == "",
                "boots consume one slot, components and trinkets do not, sale clears slot");
        }
        var sightings = new GameSession();
        var buy = GameReader.Current(Sample.Response(opponentItems: [3040, 3042, 3075, 3075, 3111, 2003, 99999]), null, out _)!;
        var sale = GameReader.Current(Sample.Response(opponentItems: []), null, out _)!;
        Check(sightings.Step(null, buy, 100, true)?.Opponents?.Single(x => x.Hero == "67") is
            { Items: ["3003", "3004", "3075"], Boots: "3111", Augments: null } &&
            sightings.Step(null, buy, 150, true)?.Kind == "live" &&
            sightings.Step(null, buy, 200, true) == null &&
            sightings.Step(null, sale, 300, true)?.Opponents?.Single(x => x.Hero == "67") is
            { Items.Length: 0, Boots: "", Augments: null }, "redacted live purchases, deduplication and sales");
        Console.WriteLine("PASS opponent inventory changes alone update the snapshot without inferring augments");
        var nextLobby = new GameSession();
        nextLobby.Step(null, game, 100, true);
        Check(!nextLobby.CanReadDraft(8000), "active game blocks visual draft");
        Check(nextLobby.Step(null, game with { Ended = true, Win = true }, 200, true)?.Kind == "report" &&
            nextLobby.GameId == 0 && !nextLobby.Finalized && nextLobby.CanReadDraft(300) && nextLobby.Last?.Ended == true,
            "live-only result permits the next draft without losing the previous game");
        nextLobby.Reset();
        nextLobby.Step(null, game, 50, true);
        nextLobby.Step(null, null, 100, false);
        Check(!nextLobby.CanReadDraft(2000) && nextLobby.Step(null, null, 13500, false)?.Kind == "report" &&
            nextLobby.CanReadDraft(14000), "wait for the interrupted report, then permit a visual draft");
        Check(WindowLocator.Supported(new(1024, 576), true) && !WindowLocator.Supported(new(1024, 576), false),
            "support smaller lobby without relaxing game capture limits");
        Console.WriteLine("PASS live-only, interrupted and successive lobby transitions, small client window");
        var reverse = GameReader.Current(Sample.Response(reversed: true, rawName: false), null, out _)!;
        Check(reverse is { Hero: "222", Team: 200 } && game.Allies.SequenceEqual(reverse.Allies), "reversed and Chinese name");
        Check(GameReader.Current(Sample.Response(ambiguous: true), null, out _) == null, "ambiguous summoner");
        Check(GameReader.Current(Sample.Response(mode: "CLASSIC"), null, out _) == null, "wrong mode");
        Check(GameReader.Current(Sample.Response(mode: "ARAM"), null, out _) == null, "unknown queue");
        Check(GameReader.Current(Sample.Response(mode: "ARAM"), Sample.Playing, out _) != null, "confirmed queue");
        Check(GameReader.Current(default, null, out _) == null, "incomplete live response");
        var json = JsonSerializer.Serialize(game, Assets.Json);
        Check(!json.Contains("Sample") && !json.Contains("riotId") && !json.Contains("summonerName"), "anonymous model");
        var end = GameReader.Current(Sample.Response(end: true), null, out _)!;
        Check(end.Ended && end.Win == true, "end event");
        Console.WriteLine("PASS draft, both teams, local identity, unknown mode, anonymous projection");

        Final? Read(JsonElement raw) => GameReader.Result(raw, Sample.Game, game, false);
        var result = Read(Sample.Result())!;
        var history = GameReader.Result(Sample.History(), Sample.Game, game, true)!;
        Check(result.Win == true && result.Players[0].Hit == 53180 && result.Players.Single(p => p.Hero == "117").Save == 26840, "detailed result");
        Check(history.Win == true && history.Players.All(p => p.Save == null && p.Hit != null && p.Cc != null), "history metrics");
        Check(Read(Sample.Result(partial: true))!.Players.All(p => p.Save == null && p.Tank == null), "missing metrics");
        Check(Read(Sample.Result(8)) == null && Read(Sample.Result(mismatch: true)) == null &&
            Read(Sample.Result(wrongKda: true)) == null && GameReader.Result(Sample.Result(), 0, game, false) == null,
            "wrong ID / roster / declining counters");
        Check(GameReader.Result(Sample.Result(), Sample.Game, reverse, false) == null, "wrong team");
        Check(Read(default) == null, "missing stats");
        var equipped = Read(Sample.Result(augments: [1022, 1007, 1170, 3052, 1077, 1084]))!;
        Check(equipped.Augments!.SequenceEqual(["1022", "1007", "1170", "3052", "1077", "1084"]),
            "own end screen even when reordered");
        Check(history.Augments!.SequenceEqual(["1336", "2010"]), "history contains only the local hero's augments");
        foreach (int[] ids in new int[][] { [], [0, 0], [1007, 1007], [1022, 9999999], [-1] })
            Check(Read(Sample.Result(augments: ids)) is { Augments: null }, "bad slots cannot poison the report");
        Check(Read(Sample.Result(augments: [0, 1007, 0]))!.Augments!.SequenceEqual(["1007"]), "empty slots");
        Check(Read(Sample.Result(id: 1, augments: [1007])) == null, "wrong game's augment ignored");
        Check(GameSession.Merge(equipped, result).Augments?.Length == 6, "preserve matching final slots");
        Check(GameSession.Merge(equipped, Read(Sample.Result(updated: true))!).Augments == null,
            "no augment carryover after changed counters");
        Console.WriteLine("PASS own settled augments from either result, gaps, unknown IDs, duplicate and wrong game");
        Console.WriteLine("PASS end block and history, no self-heal substitution, reject stale results");

        var anchorGame = game with { Time = 125, Anchor = new(7, 122.5) };
        JsonElement Events(string outcome = "Win", double anchorAt = 122.5, int id = 8,
            double time = 125.4, string kind = "GameEnd", string first = "Ace") => Sample.Element(new
            {
                Events = new[] {
                    new { EventID = 7, EventName = first, EventTime = anchorAt, Result = "" },
                    new { EventID = id, EventName = kind, EventTime = time, Result = outcome }
                }
            });
        Check(GameReader.EndSince(Events(), anchorGame) == true &&
            GameReader.EndSince(Events("Lose"), anchorGame) == false, "result in verified tail");
        foreach (var foreign in new[] { Events(""), Events(anchorAt: 122.6), Events(id: 9), Events(id: 4),
            Events(time: 122.9), Events(time: 140), Events(kind: "Ace"), Events(first: "GameStart"), default })
            Check(GameReader.EndSince(foreign, anchorGame) == null, "reject other timelines and incomplete signals");
        Check(GameReader.EndSince(Events(), game) == null, "no exit without an anchor");
        var tied = new GameSession();
        tied.Step(null, anchorGame, 0, true);
        Check(tied.EndFromTail(anchorGame with { Time = 123 }, true, 100) == null, "ignore stale anchor");
        Check(tied.EndFromTail(anchorGame, false, 350)?.Report is { Win: false, Source: "recent" } &&
            !tied.Active && tied.EndFromTail(anchorGame, true, 460) == null, "retain one end result on fast exit");
        Check(tied.Step(null, null, 20000, false) == null, "no interrupted report after valid final event");
        Check(!JsonSerializer.Serialize(anchorGame, Assets.Json).Contains("anchor"), "private event marker");
        var completeEnd = anchorGame with { Ended = true, Win = false, Time = 126,
            Players = [anchorGame.Players[0] with { K = anchorGame.Players[0].K + 1 }, .. anchorGame.Players.Skip(1)] };
        foreach (var stale in new[] { anchorGame, completeEnd with { Win = true }, completeEnd with { Time = 124 },
            completeEnd with { Players = completeEnd.Players.Take(4).ToArray() },
            completeEnd with { Players = [anchorGame.Players[0] with { D = 0 }, .. anchorGame.Players.Skip(1)] },
            completeEnd with { Allies = ["222", "111", "117", "54", "30"] } })
            Check(tied.Step(null, stale, 21100, true) == null, "do not promote stale, conflicting or partial roster");
        Check(tied.Step(null, completeEnd, 21340, true)?.Report is { Win: false, Source: "event" } promoted &&
            promoted.Players[0].K == 19 && tied.Step(null, completeEnd, 21650, true) == null,
            "a complete final roster upgrades the tail exactly once, even without client credentials");
        Check(new GameSession().Generation != tied.Generation, "restarted monitor cannot reuse previous round");
        Console.WriteLine("PASS event tail, victory and defeat, fast exit, late result, anchor mismatch and stale session");

        var tracker = new GameSession();
        Check(tracker.Step(Sample.Playing, game, 0, true)?.Kind == "start", "start");
        Check(tracker.Step(Sample.Playing, null, 1200, true)?.Kind == "status" && !tracker.Active, "disconnect");
        Check(tracker.Step(Sample.Playing, null, 31000, true) == null, "not an end");
        Check(!tracker.WantsDetails(31001), "no stats during temporary disconnect");
        Check(tracker.Step(Sample.Playing, game, 32000, true) != null && tracker.Active, "reconnect");
        Check(tracker.Step(Sample.Over, end, 45000, true)?.Report?.Source == "event", "event snapshot");
        Check(tracker.Step(Sample.Over, end, 46000, true) == null, "no duplicate report");
        Check(tracker.WantsDetails(46500) && tracker.Settle(result, 46500)?.Report?.Source == "result", "upgrade report");
        Check(!tracker.WantsDetails(51000) && tracker.Settle(result, 51000) == null, "finalized");
        Check(tracker.Step(Sample.Playing with { Game = 999 }, game, 56000, true)?.Kind == "start" &&
            tracker.GameId == 999 && tracker.Active, "next game");
        tracker.Reset();
        tracker.Step(null, game, 0, true);
        Check(tracker.Step(null, null, 3000, false)?.Report == null && !tracker.WantsDetails(3000), "no premature report");
        var fallback = tracker.Step(null, null, 16000, false)?.Report;
        Check(fallback is { Source: "interrupted", Win: null } && fallback.Players.Length == 5 && !tracker.Finalized, "unconfirmed snapshot");
        Check(tracker.Step(null, game, 18000, true) != null && tracker.Active, "resume unconfirmed game");
        tracker.Reset();
        tracker.Step(Sample.Playing, game, 0, true);
        tracker.Step(Sample.Over, null, 2000, false);
        Check(tracker.Settle(null, 3000) == null && tracker.Settle(null, 11000)?.Report?.Source == "event", "delayed result timeout");
        tracker.Reset();
        tracker.Step(Sample.Playing, game, 0, true);
        var shortEnd = end with { Players = end.Players.Take(4).ToArray(), Allies = end.Allies.Take(4).ToArray() };
        var shortView = tracker.Step(Sample.Over, shortEnd, 1700, false);
        Check(shortView?.Report is { Source: "recent", Players.Length: 5 } && tracker.Last?.Allies.Length == 5,
            "partial last frame retains latest complete snapshot");
        Check(tracker.Settle(result, 1750)?.Report?.Source == "result", "recover after partial frame");
        tracker.Reset();
        tracker.Step(Sample.Playing, game, 0, true);
        tracker.Step(Sample.Over, null, 1600, false);
        var brief = Read(Sample.Result(partial: true))!;
        Check(tracker.Settle(brief, 2000) == null && tracker.Settle(null, 9700)?.Report?.Win == true,
            "one-time result survives endpoint disappearance");
        var updated = Read(Sample.Result(updated: true))!;
        tracker.Reset();
        tracker.Step(Sample.Playing, game, 0, true);
        tracker.Step(Sample.Over, null, 1000, false);
        Check(tracker.Settle(brief, 2200) == null, "wait for complete details");
        var latest = tracker.Settle(updated, 4900)?.Report;
        Check(latest?.Players.Sum(p => p.K) == 47 && latest.Players.All(p => p.Hit != null),
            "46 kills then 47 with complete metrics");
        Check(GameSession.Merge(updated, result) == updated, "ignore regressing counters");
        Check(GameSession.Merge(result, updated with { Win = false }) == result, "conflicting win flag");
        var sparse = Read(Sample.Result(partial: true, updated: true))!;
        Check(GameSession.Merge(result, sparse).Players.All(p => p.Hit == null), "no metric mixing across counters");
        Console.WriteLine("PASS 46 to 47 kills update, reject regression, isolate changed counters");
        var combined = GameSession.Merge(result, history);
        Check(combined.Players.Single(p => p.Hero == "117").Save == 26840 && combined.Win == true, "merge proven fields");
        Console.WriteLine("PASS disconnect, reconnect, final upgrade, consecutive games, missing client and partial results");
    }
}

using System.Runtime.InteropServices;
using System.Text.Json;

namespace HexParty;

internal static partial class SelfTest
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int WindowStyle(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint Send(nint window, int message, nint wParam, nint lParam);

    private static void RunWindowTests()
    {
        using var panel = new GlassPanel(0);
        panel.Init();
        var styles = WindowStyle(panel.Handle, -20);
        Check((styles & 0x080800A0) == 0x080800A0, "click-through window styles");
        Check(Send(panel.Handle, 0x84, 0, 0) == -1 && Send(panel.Handle, 0x21, 0, 0) == 3, "transparent hit and no activation");
        var demoHud = new Hud("金克丝", "我方", "对方", "无尽之刃 / 卢安娜的飓风",
            Sample.Deck(1, false).Select(id => new Advice(Catalog.Cards[id], "强化联动", "搭配无尽", false)).ToArray(),
            "升级：无尽之刃", "暴击");
        int painted = 0;
        foreach (int count in new[] { 3, 4 })
        foreach (var size in new[] { new Size(1280, 720), new Size(1024, 768), new Size(1600, 900),
            new Size(1920, 1080), new Size(3440, 1440), new Size(3840, 2160) })
        {
            var screen = new Rectangle(-size.Width, -40, size.Width, size.Height);
            var hud = demoHud with { Cards = Sample.Deck(count - 2, false)
                .Select(id => new Advice(Catalog.Cards[id], "强化联动", "搭配无尽", false)).ToArray() };
            Check(hud.Valid(), "valid HUD " + count);
            var panels = Enumerable.Range(0, count + 1).Where(i => OverlayArt.CanShow(size, i, count)).ToArray();
            Check(panels.Count(i => i > 0) == count && OverlayArt.CanShow(size, 0, 0), "full advice row");
            foreach (int i in panels)
            {
                var r = OverlayArt.Place(size, i, count);
                Check(!panels.Where(j => j != i).Any(j => r.IntersectsWith(OverlayArt.Place(size, j, count))),
                    "panel collision");
                for (var slot = 0; slot < count; slot++)
                    Check(!r.IntersectsWith(CardReader.Region(size, slot, count)), "panel covers title");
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
        Console.WriteLine($"PASS transparent, non-activating windows and {painted} panels in 6 resolutions, 3/4 cards");
    }

    private static void RunParserTests()
    {
        using var client = new LocalClient();
        using var root = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(Assets.Text("riotgames.pem"));
        Check(!client.Valid(null) && !client.Valid(root), "TLS failure closed");
        var draft = GameReader.Select(Sample.Selection());
        Check(draft?.Hero == "222" && draft.Allies.Length == 4 && !draft.Allies.Contains("67") && draft.Bench.Length == 3, "draft");
        Check(GameReader.Select(default) == null, "missing draft");
        var game = GameReader.Current(Sample.Response(), Sample.Playing, out _)!;
        Check(game is { Hero: "222", Team: 100 } && game.Allies[0] == "222" && game.Enemies.Length == 5 &&
            game.Items.SequenceEqual(["6676"]) && game.Players[0].K == 18, "self, teams, items");
        var upgraded = GameReader.Current(Sample.Response(inventory: [3040, 3042, 3121, 228002, 223069, 226668]),
            Sample.Playing, out _)!;
        Check(upgraded.Items.SequenceEqual(["3003", "3004", "3119"]) &&
            upgraded.Completed!.SequenceEqual(["1156", "1361", "2141"]), "upgraded and merged equipment");
        Check(new GameSession().Step(Sample.Playing, upgraded, 10, true)?.Completed?.Length == 3,
            "quest rewards reach the planner");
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

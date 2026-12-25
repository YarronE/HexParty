using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;

namespace HexParty;

internal static partial class SelfTest
{
    private static JsonElement Fixture(string json) => JsonSerializer.Deserialize<JsonElement>(json);

    private static void TestRanked()
    {
        const string select = """
        {
          "gameId":909, "localPlayerCellId":0, "timer":{"phase":"BAN_PICK"},
          "myTeam":[
            {"cellId":0,"assignedPosition":"MIDDLE","championId":0,"championPickIntent":61,"summonerName":"DO_NOT_FORWARD"},
            {"cellId":1,"championId":222,"assignedPosition":"BOTTOM","puuid":"DUMMY_ID"},
            {"cellId":2,"championId":0,"championPickIntent":117}
          ],
          "theirTeam":[
            {"cellId":5,"championId":54,"championPickIntent":516,"assignedPosition":"TOP"},
            {"cellId":6,"championId":238,"championPickIntent":7,"summonerId":700909}
          ],
          "actions":[
            [{"actorCellId":0,"type":"ban","championId":67,"completed":true,"isAllyAction":true},
             {"actorCellId":6,"type":"ban","championId":45,"completed":false,"isAllyAction":false}],
            [{"actorCellId":1,"type":"pick","championId":222,"completed":true,"isAllyAction":true},
             {"actorCellId":5,"type":"pick","championId":54,"completed":true,"isAllyAction":false}],
            [{"actorCellId":6,"type":"pick","championId":238,"completed":false,"isInProgress":true,"isAllyAction":false},
             {"actorCellId":0,"type":"pick","championId":0,"completed":false,"isAllyAction":true}]
          ],
          "bans":{"myTeamBans":[-1,67,67],"theirTeamBans":[1,0,99999]}
        }
        """;
        var flow = new Flow("ChampSelect", 909, 420, "CLASSIC");
        var data = Fixture(select);
        var rank = RankDraft.Read(flow, data);
        Check(rank is { Queue: 420, Role: "middle", Phase: "pick", Intent: "61", Mine: "",
            Allies: ["222"], Intents: ["117"], Enemies: ["54"], Bans: ["67","1"] }, "anonymous 420 draft");
        var json = JsonSerializer.Serialize(rank, Assets.Json);
        Check(!new[] { "summoner", "DO_NOT_FORWARD", "DUMMY_ID", "puuid", "gameId", "cellId", "909", "238", "516", "\"7\"", "45" }
            .Any(k => json.Contains(k, StringComparison.OrdinalIgnoreCase)), "no account, session, actor or hidden enemies");
        Check(RankDraft.Read(flow with { Queue = 440 }, Fixture(select.Replace("MIDDLE", "support"))) is { Role: "utility" },
            "flex role alias");
        foreach (var q in new[] { 0,400,430,450,490,2400,3270 })
            Check(RankDraft.Read(flow with { Queue = q }, data) == null, "non-ranked queue");
        Check(RankDraft.Read(flow with { Phase = "InProgress" }, data) == null &&
            RankDraft.Read(flow with { Game = 910 }, data) == null &&
            RankDraft.Read(flow, Fixture(select.Replace("localPlayerCellId", "missing"))) == null &&
            RankDraft.Read(flow, Fixture(select.Replace("MIDDLE","FILL")))?.Role == "" &&
            RankDraft.Read(flow, Fixture(select.Replace("\"cellId\":1", "\"cellId\":0"))) == null, "stale, missing or ambiguous draft");
        var swapped = select.Replace("\"championId\":222,\"assignedPosition\"", "\"championId\":61,\"assignedPosition\"")
            .Replace("\"championId\":0,\"championPickIntent\":61", "\"championId\":222,\"championPickIntent\":61")
            .Replace("\"championId\":0,\"completed\":false", "\"championId\":61,\"completed\":true");
        Check(RankDraft.Read(flow,Fixture(swapped)) is { Phase:"locked", Mine:"222", Intent:"", Allies:["61"] },
            "swap uses current roster over historical pick actions");
        var banning = select.Replace("BAN_PICK", "BAN").Replace("\"championId\":45,\"completed\":false",
            "\"championId\":45,\"completed\":true");
        Check(RankDraft.Read(flow,Fixture(banning)) is { Phase:"ban", Bans:["67"] }, "undisclosed opposing ban");
        Check(RankDraft.Pool(default) == null && RankDraft.Pool(Fixture("[]")) is [] &&
            RankDraft.Pool(Fixture("""[54,0,9999,"54","61","bogus",false,{}]""")) is ["54","61"], "eligibility absent vs empty");

        const string tips = """
            {"role":"middle","style":"damage","ban":false,"tips":[{"id":"103","reason":"留魅惑"}]}
            """;
        var hud = rank!.Overlay(Fixture(tips));
        Check(hud is { Draft: [{Id:"103"}] } && hud.DraftTitle.Contains("中路") &&
            hud.DraftTitle.Contains("输出"), "ranked stage and preference on HUD");
        foreach (var invalid in new[] {"117","222","54","67","1","xxx"})
            Check(rank.Overlay(Fixture(tips.Replace("103", invalid))) == null, "avoid unavailable and hidden picks");
        Check((rank with { Pickable = [] }).Overlay(Fixture(tips)) == null &&
            (rank with { Phase = "locked" }).Overlay(Fixture(tips)) == null &&
            (rank with { Held = true }).Overlay(Fixture(tips)) == null &&
            (rank with { Phase = "ban" }).Overlay(Fixture(tips)) == null &&
            rank.Overlay(Fixture(tips.Replace("middle","bad"))) == null &&
            rank.Overlay(Fixture(tips.Replace("damage","bad"))) == null, "no stale/untrusted HUD");
        foreach (int width in new[] {800,1024,1280,1600,1920,2560})
        {
            var screen = new Size(width,width*9/16);
            var area = OverlayArt.BoundsFor(screen, OverlayArt.GearPanel,
                hud! with { Draft = [new("61","A"),new("103","B"),new("134","C")] });
            Check(new Rectangle(Point.Empty,screen).Contains(area) && area.Top >= screen.Height * 496 / 720 &&
                area.Bottom <= screen.Height * .91, "ranked advice clears all recognition crops");
        }

        var directory = Path.Combine(Path.GetTempPath(), "HexParty-Tests", Guid.NewGuid().ToString("N"));
        var file = Path.Combine(directory,"RankedPreferences.json");
        try
        {
            var store = new RankStore(file);
            Check(store.Load() is { Role: "", Style: "auto", Stars: [] } && !File.Exists(file), "no implicit preferences");
            Check(store.Save(Fixture("""
                {"role":"middle","style":"damage","stars":["61","103","61"],"allies":["222"],"note":"DUMMY"}
                """)), "write explicit preferences");
            Check(new RankStore(file).Load() is {Role:"middle",Style:"damage",Stars:["61","103"]} &&
                Fixture(File.ReadAllText(file)).EnumerateObject().Count() == 3 &&
                !store.Save(Fixture("""{"role":"bad","style":"auto","stars":[]}""")) &&
                !store.Save(Fixture("""{"role":"top","style":"auto","stars":["99999"]}""")), "strict local allow-list");
            File.WriteAllText(file,"{");
            Check(new RankStore(file).Load().Role == "", "corrupt preferences");
            Check(store.Save(Fixture("""{"role":"","style":"auto","stars":[]}""")) && !File.Exists(file), "reset deletes only preferences");
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
            if (Directory.Exists(directory)) Directory.Delete(directory);
        }
        Console.WriteLine("PASS ranked 420 / 440, anonymous picks, hovers, bans, seat swaps, local settings and HUD isolation");
        TestRankTransitions(flow,rank);
        TestRankedVision();
    }

    private static void TestRankTransitions(Flow flow, RankDraft draft)
    {
        var stale = RankDraft.WithPools(draft with {Phase="ban"},draft,["103"],["3"]);
        Check(stale is { Pickable:[], Bannable:[], Verifying:true } &&
            RankDraft.WithPools(draft, draft with { Phase="locked", Mine="61" }, [], []) is { Phase:"locked", Mine:"61" } &&
            RankDraft.WithPools(draft, draft with {Game=999}, ["61"], null) is { Verifying:true } &&
            RankDraft.WithPools(draft,draft,["103"],null).Pickable is ["103"], "pool and lock transitions in flight");
        var state = new RankContinuity();
        var visible = new RankDraft(0,"","pick","","",[],[],["11"],[], Visual:true);
        var first = draft with { Pickable=[] };
        state.Observe(flow,first,false,false,true,0,100);
        Check(state.Observe(null,visible,false,true,true,0,200) is
            { Role:"middle", Pickable:[], Enemies:["54","11"], Fixed: not null }, "an outage must not expand an explicit empty pool");
        Check(state.Observe(flow,draft with { Pickable=["103"] },false,false,true,0,300)?.Pickable is ["103"],
            "authoritative pool update");
        state.Observe(flow,draft with { Mine="61", Phase="locked" },false,false,true,0,400);
        Check(state.Observe(null,visible,false,true,true,0,450) is { Phase:"locked", Mine:"61" } &&
            state.Observe(flow,draft,false,false,true,0,500) is { Phase:"locked" }, "never revive a confirmed pick");
        var epoch = state.Epoch;
        var next = flow with { Game=910 };
        Check(state.Observe(next,visible,false,true,true,0,600) is {Role:"", Mine:"", Pickable:null} &&
            state.Epoch != epoch, "new identity ends old pool and lock");
        Check(state.Observe(next,null,false,false,true,0,700) is { Held:true } &&
            state.Observe(next,null,false,false,true,0,20600) == null, "held observations expire");
        state.Observe(next,visible,false,true,true,0,20700);
        Check(state.Observe(next,null,false,false,false,1,20800) == null, "turning off visual recognition revokes held state");
        state.Observe(flow,draft,false,true,true,2,21000);
        state.Observe(null,visible,false,true,true,2,21900);
        Check(state.Observe(null,visible,false,true,true,2,41500) is { Role:"", Fixed:null },
            "unidentified visual frames never prolong disconnected API state");
        Check(state.Observe(flow with {Phase="InProgress"},visible,false,true,true,2,42000) == null, "game begins, no draft");
        var dedup = new GameSession();
        var frame = new Update("draft",Ranked:visible,Visual:true,Lease:0);
        Check(dedup.Change(frame) != null && dedup.Change(frame) == null &&
            dedup.Change(frame with { Lease=2 }) != null, "quick off and on can publish the same visible roster");
        var tip = Fixture("""
            {"role":"top","style":"tank","ban":false,"ignored":{"enemies":["54"]},"tips":[{"id":"54","reason":"护甲"}]}
            """);
        Check((visible with { Enemies=["54"] }).Overlay(tip) != null &&
            (visible with { Bans=["54"] }).Overlay(tip) == null &&
            (visible with { Enemies=["54"],Fixed=["54"] }).Overlay(tip) == null &&
            draft.Overlay(tip) == null, "only a visual-only correction may release a recommendation");
        Console.WriteLine("PASS draft identity, temporary fallback, manual correction, stale lock and quick opt-out");
    }


    // Use the same 64px catalogue as the client reader. Include tile placement jitter,
    // a round trip through five client sizes and independent negative controls.
    private static void AuditRankedPortraits()
    {
        using var stream = Assets.Open("symbols.png");
        using var atlas = new Bitmap(stream);
        var heroes = Catalog.HeroNames.Keys.ToArray();
        var random = new Random(5041);
        foreach (var side in new[] { 28, 58 })
        foreach (var width in new[] { 800, 1024, 1280, 1600, 1920 })
        {
            int ok = 0;
            bool mini = side == 28;
            int size = mini ? 38 : 68, cx = size / 2;
            string Match(Bitmap portrait) => Portraits.Match(new Pixels(portrait),cx,cx,mini ? 2 : 6,false,mini);
            for (int i = 0; i < heroes.Length; i++)
            {
                using var region = new Bitmap(size, size);
                using (var g = Graphics.FromImage(region))
                {
                    g.Clear(Color.FromArgb(3,12,25));
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(atlas, new Rectangle(cx - side/2 + random.Next(-1,2), cx - side/2 + random.Next(-1,2),
                        side, side), Symbols.Tile(i), GraphicsUnit.Pixel);
                }
                int small = (int)Math.Round(size * width / 1280d);
                using var scaled = new Bitmap(region, small, small);
                using var restored = new Bitmap(scaled, size, size);
                string id = Match(restored);
                Check(id == heroes[i] || id == "", $"wrong ranked portrait at {width}px: {heroes[i]} => {id}");
                if (id != "") ok++;
                using var noise = new Bitmap(size, size);
                for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    noise.SetPixel(x,y,Color.FromArgb(random.Next(180),random.Next(180),random.Next(180)));
                Check(Match(noise) == "", $"noise matched a hero at {width}px");
            }
            Check(ok >= heroes.Length * .98, $"ranked portrait coverage at {width}px");
            Console.WriteLine($"PASS ranked portraits {width}px, {side}px icon, {ok}/{heroes.Length}, no errors or noise positives");
        }
    }

    private static Bitmap MockRanked(Bitmap atlas, int cx, bool faces, bool banned)
    {
        var bmp = MockLobby(atlas, [], false);
        using var g = Graphics.FromImage(bmp);
        var all = Catalog.HeroNames.Keys.ToList();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var ring = new Pen(Color.FromArgb(191,77,76), 3);
        string[] enemies = ["11","157","103","51","89"];
        string[] bans = ["67","54","516","238","412","79","24","154","131","113"];
        for (int i = 0; i < 5; i++)
        {
            int y = DraftReader.Row(i);
            if (faces) g.DrawImage(atlas, new Rectangle(cx - 29, y - 29, 58, 58), Symbols.Tile(all.IndexOf(enemies[i])), GraphicsUnit.Pixel);
            g.DrawEllipse(ring, cx - 30, y - 30, 60, 60);
        }
        if (banned)
            for (int i = 0; i < bans.Length; i++)
            {
                var x = (i < 5 ? 350 : 770) + i % 5 * 40;
                g.DrawImage(atlas, new Rectangle(x - 14,31,28,28), Symbols.Tile(all.IndexOf(bans[i])), GraphicsUnit.Pixel);
            }
        return bmp;
    }
    private static void TestRankedVision()
    {
        using var stream = Assets.Open("symbols.png");
        using var atlas = new Bitmap(stream);
        using var aram = MockLobby(atlas, []);
        using var empty = new Bitmap(1280,720);
        using var standard = MockRanked(atlas,1240,true,true);
        using var plain = MockRanked(atlas,1203,false,false);
        int reads = 0;
        RankDraft? Scan(Bitmap image, long queue = 0, int until = int.MaxValue)
        {
            reads = 0;
            return RankedVision.Read(rect =>
            {
                var permitted = rect == DraftReader.Team || rect == RankedVision.BanStrip(false) ||
                    rect == RankedVision.BanStrip(true) || rect.Left >= 1170 && rect.Right <= 1280 && rect.Bottom <= 496 ||
                    rect.Width == 28 && rect.Height == 5 && rect.X == 48;
                Check(permitted && new Rectangle(0,0,1280,720).Contains(rect), "ranked capture boundary");
                return ++reads <= until ? image.Clone(rect,PixelFormat.Format32bppArgb) : null;
            },queue);
        }
        Check(Scan(empty) == null && reads == 5, "no lobby: only decorative rim probes");
        Check(Scan(aram) == null, "ARAM bench is not a ban strip");
        using var reader = new DraftReader();
        using var occluded = MockLobby(atlas, ["诺提勒斯","薇恩"], false);
        foreach (var hidden in new[] { occluded, standard, plain })
        {
            Check(reader.Read(rect =>
            {
                Check(rect == RankedVision.BanStrip(false) || rect == RankedVision.BanStrip(true) ||
                    rect.Width == 28 && rect.Height == 5 && rect.X == 48, "unknown mode: no ARAM OCR or wide bench");
                return hidden.Clone(rect,PixelFormat.Format32bppArgb);
            }, false) == null, "unknown mode stays unresolved without positive ARAM borders");
        }
        Check(Scan(standard,450) == null && reads == 0, "no attempts with another known queue");
        Check(Scan(standard,0,8) == null, "foreground lost halfway");
        var rank = Scan(standard);
        Check(rank is { Queue:0, Visual:true, Role:"", Mine:"", Intent:"111", Allies:["222","99","117","45"],
            Enemies:["11","157","103","51","89"], Bans:["67","54","516","238","412","79","24","154","131","113"] },
            "two portrait columns and miniature top bans " + JsonSerializer.Serialize(rank,Assets.Json));
        Check(Scan(plain,440) is { Queue:440, Enemies:[], Bans:[] }, "empty slots have no identities");
        var next = rank! with { Intent = "117", Enemies = ["11","103","119"], Bans = ["67","80"] };
        Check(RankedVision.Agree(rank, next) is { Intent:"", Enemies:["11","103"], Bans:["67"] } &&
            RankedVision.Agree(rank,null) == null && RankedVision.Agree(rank, next with {Queue=420}) == null,
            "only stable observations survive");
        int matches = 0;
        foreach (var (w,cx) in new[] {(800,1203),(1024,1203),(1280,1220),(1600,1240),(1920,1245)})
        {
            using var source = MockRanked(atlas,cx,true,true);
            using var resized = new Bitmap(w,w * 9/16);
            using (var g = Graphics.FromImage(resized))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(source,0,0,w,resized.Height);
            }
            var result = RankedVision.Read(rect => DraftReader.ScaledCrop(resized.Size,rect,
                area => resized.Clone(area,PixelFormat.Format32bppArgb)),0);
            Check(result is { Enemies.Length: >= 4, Bans.Length: >= 8 } && !result.Enemies.Except(rank!.Enemies).Any() &&
                !result.Bans.Except(rank.Bans).Any() && !result.Allies.Except(rank.Allies).Any(),
                $"ranked scaled lobby {w} " + JsonSerializer.Serialize(result,Assets.Json));
            matches += result!.Enemies.Length + result.Bans.Length;
        }
        Console.WriteLine($"PASS synthetic ranked client, 5 widths, {matches}/75 enemy portraits and bans, no incorrect identities");
    }
}

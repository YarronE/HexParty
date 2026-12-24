using System.Text.Json;

namespace HexParty;

// Fabricated identifiers and counters for the built-in demo and regression tests.
// No recorded game, player profile or client response is part of this assembly.
internal static class Sample
{
    public const long Game = 98761001;
    public static readonly string[] Home = ["222", "111", "117", "54", "99"];
    public static readonly string[] Away = ["67", "86", "45", "32", "16"];
    public static readonly int[][] Stats =
    [
        [18, 7, 21, 53180, 20140, 0, 5],
        [4, 11, 35, 16460, 64900, 0, 43],
        [2, 5, 41, 11260, 16500, 26840, 23],
        [8, 10, 26, 28100, 47280, 0, 32],
        [14, 6, 24, 44320, 21500, 5340, 24]
    ];
    public static Flow Playing => new("InProgress", Game, 2400, "KIWI");
    public static Flow Over => Playing with { Phase = "EndOfGame" };
    public static JsonElement Element(object data) => JsonSerializer.SerializeToElement(data);
    public static JsonElement Selection() => Element(new
    {
        localPlayerCellId = 0,
        myTeam = Home.Select((id, i) => new { cellId = i, championId = int.Parse(id) }),
        theirTeam = new[] { new { cellId = 6, championId = 67 } },
        benchChampions = new[] { new { championId = 81 }, new { championId = 63 }, new { championId = 22 } }
    });

    public static JsonElement Response(bool end = false, bool reversed = false, bool ambiguous = false,
        string mode = "KIWI", double time = 994, bool rawName = true, int[]? inventory = null, int[]? opponentItems = null)
    {
        var rows = Home.Concat(Away).Select((id, i) =>
        {
            var line = Stats[i % 5];
            return new
            {
                team = (i < 5) != reversed ? "ORDER" : "CHAOS",
                riotId = ambiguous && i == 1 ? "Sample#0" : $"Sample#{i}",
                summonerName = "Sample",
                rawChampionName = i == 0 && rawName ? "game_character_displayname_Jinx" : "",
                championName = i == 0 ? "金克丝" : "",
                championId = i == 0 ? 0 : int.Parse(id),
                items = (i == 0 && inventory != null ? inventory :
                    i == 5 && opponentItems != null ? opponentItems : [6676, 2003]).Select(itemID => new { itemID }),
                scores = new { kills = line[0], deaths = line[1], assists = line[2] }
            };
        }).Reverse().ToArray();
        return Element(new
        {
            activePlayer = new { riotIdGameName = "Sample", riotIdTagLine = "0", summonerName = "Sample" },
            allPlayers = rows,
            gameData = new { gameMode = mode, gameTime = time },
            events = new { Events = new[] { new { EventName = end ? "GameEnd" : "GameStart", Result = end ? "Win" : "" } } }
        });
    }

    public static JsonElement Result(long id = Game, bool mismatch = false, bool partial = false, bool wrongKda = false, bool updated = false, int[]? augments = null)
    {
        var players = Home.Select((hero, i) =>
        {
            int[] row = Stats[i];
            var stats = new Dictionary<string, int>
            {
                ["CHAMPIONS_KILLED"] = wrongKda && i == 2 ? 1 : row[0] + (updated && i == 0 ? 1 : 0),
                ["NUM_DEATHS"] = row[1],
                ["ASSISTS"] = row[2],
                ["TOTAL_HEAL"] = 9000
            };
            if (augments != null)
            {
                if (i == 0)
                    for (var k = 0; k < augments.Length; k++) stats["PLAYER_AUGMENT_" + (k + 1)] = augments[k];
                else stats["PLAYER_AUGMENT_1"] = 1013;
            }
            if (!partial)
            {
                stats["TOTAL_DAMAGE_DEALT_TO_CHAMPIONS"] = row[3];
                stats["TOTAL_DAMAGE_TAKEN"] = row[4];
                stats["TOTAL_HEAL_ON_TEAMMATES"] = row[5] / 2;
                stats["TOTAL_DAMAGE_SHIELDED_ON_TEAMMATES"] = row[5] / 2;
                stats["TIME_CCING_OTHERS"] = row[6];
            }
            return new { championId = mismatch && i == 2 ? 16 : int.Parse(hero), stats };
        }).Reverse().ToArray();
        return Element(new
        {
            gameId = id,
            championId = 222,
            teams = new[] { new {
            isPlayerTeam = true, teamId = 100, isWinningTeam = true, players } }
        });
    }

    public static JsonElement History() => Element(new
    {
        gameId = Game,
        teams = new[] { new { teamId = 100, win = "Win" } },
        participants = Home.Select((championId, i) => new
        {
            championId,
            teamId = 100,
            stats = new
            {
                kills = Stats[i][0],
                deaths = Stats[i][1],
                assists = Stats[i][2],
                totalDamageDealtToChampions = Stats[i][3],
                totalDamageTaken = Stats[i][4],
                timeCCingOthers = Stats[i][6],
                playerAugment1 = i == 0 ? 1336 : 1022,
                playerAugment2 = i == 0 ? 2010 : 0,
                playerAugment3 = 0,
                totalHeal = 23000
            }
        })
    });

    public static Update Draft()
    {
        var draft = GameReader.Select(Selection())!;
        return new("draft", draft.Hero, draft.Allies, Bench: draft.Bench, Status: "选人中", Preview: true);
    }
    public static Update Play()
    {
        var live = GameReader.Current(Response(), Playing, out _)!;
        return new("start", live.Hero, live.Allies, live.Enemies, live.Items, Status: "已进入对局", Preview: true);
    }
    public static Update End()
    {
        var live = GameReader.Current(Response(true), Over, out _)!;
        return new("report", Hero: live.Hero, Report: GameReader.Result(Result(), Game, live, false)!, Preview: true);
    }
    public static string[] Deck(int stage, bool changed)
    {
        string[] titles = stage switch
        {
            0 => ["关键暴击", changed ? "升级：无尽之刃" : "火上浇油", "暴击律动"],
            1 => ["双发快射", "珠光护手", changed ? "踢踏舞" : "终极刷新"],
            2 => [changed ? "升级：收集者" : "灵巧", "万用瞄准镜", "远射天资", "大力"],
            _ => ["灵魂虹吸", changed ? "更万用的瞄准镜" : "穿针引线", "易损"]
        };
        return titles.Select(n => Catalog.Cards.Single(x => x.Value == n).Key).ToArray();
    }

    public static string[] Cards(bool reroll)
    {
        string[] names = reroll ? ["超凡邪恶", "杀戮时间到了", "急急小子"] : ["灵巧", "大力", "万用瞄准镜"];
        return names.Select(n => Catalog.Cards.Single(x => x.Value == n).Key).ToArray();
    }
}

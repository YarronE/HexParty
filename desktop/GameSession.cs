using System.Text.Json;

namespace HexParty;

// Pure per-game state machine, shared by the polling loop and deterministic replay tests.
// Timings are monotonic milliseconds, never wall-clock times.
internal sealed class GameSession
{
    public long GameId { get; private set; }
    public Live? Last { get; private set; }
    public bool Active { get; private set; }
    public bool Finalized { get; private set; }
    public long Generation { get; private set; }
    private long? missingSince, endSeen, firstResult;
    private bool reported, reusedCounters;
    private Final? bestResult;
    private long nextDetail;
    private string lastView = "";
    private string lastStatus = "";

    public void Disconnected()
    {
        Active = false;
        lastStatus = lastView = "";
    }

    public Update? Change(Update update)
    {
        var json = JsonSerializer.Serialize(update, Assets.Json);
        if (json == lastView) return null;
        lastView = json;
        return update;
    }

    private Update? Note(string status)
    {
        if (lastStatus == status) return null;
        lastStatus = status;
        return Change(new("status", Status: status));
    }

    public void Reset()
    {
        Last = null;
        GameId = nextDetail = 0;
        Active = reported = Finalized = reusedCounters = false;
        bestResult = null;
        firstResult = endSeen = missingSince = null;
        lastStatus = lastView = "";
        Generation++;
    }

    public Update? Step(Flow? flow, Live? current, long now, bool gameRunning, string note = "")
    {
        var id = flow is { InGame: true } ? flow.Game : 0;
        if (GameId > 0 && id > 0 && id != GameId)
            Reset();
        if (current != null)
        {
            if (Last != null &&
                (Last.Time - current.Time > 25 || Last.Hero != current.Hero || Last.Team != current.Team))
                Reset();
            if (GameId == 0 && id > 0) GameId = id;

            // Do not turn the last few seconds of a confirmed end back into a live game.
            if (Finalized) return null;
            missingSince = null;
            reusedCounters = false;
            if (Last?.Allies.Length == 5 && current.Allies.All(Last.Allies.Contains))
            {
                if (current.Players.Length < 5 && Last.Players.Length == 5)
                {
                    current = current with { Players = Last.Players };
                    reusedCounters = true;
                }
                if (current.Allies.Length < 5) current = current with { Allies = Last.Allies };
                if (current.Enemies.Length < 5 && current.Enemies.All(Last.Enemies.Contains))
                    current = current with { Enemies = Last.Enemies };
            }
            if (Last?.Ended == true) current = current with { Ended = true, Win = Last.Win ?? current.Win };
            Last = current;
        }
        if (Finalized) return null;
        if (Last == null)
        {
            Active = false;
            return Note(note != "" ? note : gameRunning ? "正在连接本机对局" :
                flow == null ? "等待对局 · 本机客户端未连接" : "等待海克斯大乱斗");
        }
        var sameEnd = flow?.Finished == true && GameId > 0 && flow.Game == GameId;
        if (Last.Ended || sameEnd || endSeen.HasValue)
        {
            Active = false;
            endSeen ??= now;
            if (Last.Ended && Last.Players.Length == 5 && !reported)
                return Snapshot("event");
            return reported ? null : Note("正在核对本局结算");
        }
        if (current != null)
        {
            var first = !Active;
            Active = true;
            reported = false;
            bestResult = null;
            endSeen = firstResult = null;
            lastStatus = "";
            return Change(new(first ? "start" : "live", current.Hero, current.Allies, current.Enemies,
                current.Items, Status: flow == null ? "已连接 · 局内数据" : "已连接 · 自动识别中",
                Completed: current.Completed));
        }
        Active = false;
        // A disconnected API is not proof of a win, loss or even a finished match.
        if (gameRunning || flow?.InGame == true)
        {
            missingSince = null;
            return Note(note != "" ? note : "连接中断 · 等待重连");
        }
        missingSince ??= now;
        if (now - missingSince < 12000) return Note("等待本局结算");
        if (!reported && Last.Players.Length == 5) return Snapshot("interrupted");
        return reported ? null : Note("本局数据不完整，暂时无法评分");
    }

    private Update Snapshot(string source)
    {
        reported = true;
        if (source == "event" && reusedCounters) source = "recent";
        return Change(new("report", Hero: Last!.Hero, Report: new(Last.Players, Last.Win, source)))!;
    }

    public bool WantsDetails(long now)
    {
        if (Last == null || Active || Finalized || GameId <= 0 || now < nextDetail ||
            (endSeen == null && missingSince == null)) return false;
        if (now - (endSeen ?? missingSince!.Value) > 90000) return false;
        nextDetail = now + 2700;
        return true;
    }

    internal static Final Merge(Final? previous, Final next)
    {
        if (previous == null) return next;
        if (previous.Win != null && next.Win != null && previous.Win != next.Win) return previous;
        if (previous.Players.Length != next.Players.Length) return previous;
        var advanced = false;
        for (int i = 0; i < previous.Players.Length; i++)
        {
            var a = previous.Players[i];
            var b = next.Players[i];
            if (a.Hero != b.Hero || b.K < a.K || b.D < a.D || b.A < a.A) return previous;
            advanced |= b.K > a.K || b.D > a.D || b.A > a.A;
        }
        // Updated takedowns identify a later sample. Never attach old damage totals to it.
        if (advanced) return next with { Win = next.Win ?? previous.Win };
        return next with
        {
            Win = next.Win ?? previous.Win,
            Augments = next.Augments ?? previous.Augments,
            Players = next.Players.Zip(previous.Players, (a, b) => a with
            {
                Hit = a.Hit ?? b.Hit,
                Tank = a.Tank ?? b.Tank,
                Save = a.Save ?? b.Save,
                Cc = a.Cc ?? b.Cc
            }).ToArray()
        };
    }

    public Update? Settle(Final? detail, long now)
    {
        if (Active || Last == null || Finalized) return null;
        if (detail != null)
        {
            firstResult ??= now;
            // A client endpoint can return useful values only once.
            bestResult = Merge(bestResult, detail);
        }
        if (bestResult != null)
        {
            var complete = bestResult.Win.HasValue && bestResult.Players.All(x => x.Hit.HasValue && x.Tank.HasValue);
            if (!complete && now - firstResult < 7000) return null;
            Finalized = true;
            return Change(new("report", Hero: Last.Hero, Report: bestResult));
        }
        if (endSeen.HasValue && now - endSeen > 8000 && !reported)
        {
            if (Last.Players.Length == 5) return Snapshot("event");
            return Note("结算缺少队友战绩，暂时无法评分");
        }
        return null;
    }
}

internal sealed class GameMonitor(Action<Update> send, Action<bool, long> setActive)
{
    public async Task Run(CancellationToken token)
    {
        using var client = new LocalClient();
        var session = new GameSession();
        bool drafting = false;
        int failures = 0;
        while (!token.IsCancellationRequested)
        {
            var running = false;
            try
            {
                running = WindowLocator.GameRunning();
                var flow = await client.GetFlow(token);
                token.ThrowIfCancellationRequested();
                Update? change;
                if (flow?.Phase == "ChampSelect" && flow.Mayhem && !running)
                {
                    if (!drafting) session.Reset();
                    drafting = true;
                    var draft = await client.GetDraft(token);
                    change = session.Change(draft == null ? new("status", Status: "等待分配英雄") :
                        new("draft", Hero: draft.Hero, Allies: draft.Allies, Bench: draft.Bench, Status: "选人中 · 已同步备选池"));
                }
                else
                {
                    if (drafting) session.Reset();
                    drafting = false;
                    var (live, notice) = running || flow?.InGame == true
                        ? await client.GetLive(flow, token) : (null, "");
                    change = session.Step(flow, live, Environment.TickCount64, running, notice);
                }
                token.ThrowIfCancellationRequested();
                setActive(session.Active, session.Generation);
                if (change != null) send(change with { Round = session.Generation });
                var now = Environment.TickCount64;
                if (session.WantsDetails(now))
                {
                    var result = await client.GetResult(session.GameId, session.Last!, token);
                    token.ThrowIfCancellationRequested();
                    if (session.Settle(result, now) is { } update) send(update with { Round = session.Generation });
                }
                else if (session.Settle(null, now) is { } partial) send(partial with { Round = session.Generation });
                failures = 0;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception)
            {
                // Do not surface private exception strings from client data or local paths.
                session.Disconnected();
                setActive(false, session.Generation);
                if (failures++ == 0) send(new("status", Status: "本机接口暂不可用，正在重试"));
            }
            await Task.Delay(running || drafting ? 1150 : session.Last != null && !session.Finalized ? 1650 : 2300, token);
        }
    }
}

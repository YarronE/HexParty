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
    private static long counter;
    // A new monitor (including after leaving a demo) must never reuse the
    // previous game's round, even with the same champion and no client ID.
    public long Generation { get; private set; } = Interlocked.Increment(ref counter);
    private long? missingSince, endSeen, firstResult;
    private bool reported, reusedCounters, awaitingFinalRoster;
    private Final? bestResult;
    private long nextDetail;
    private string lastView = "";
    private string lastStatus = "";

    // The live-only path can produce a valid report without ever seeing
    // an official game ID or a detailed settlement. Do not wait forever for
    // Finalized in that case. Probing alone must not discard the old report.
    internal bool CanReadDraft(long now) => Last == null || Finalized || !Active &&
        (reported || endSeen.HasValue || missingSince is long since && now - since >= 12000);

    public void Disconnected()
    {
        Active = false;
        lastStatus = lastView = "";
    }

    public Update? Change(Update update)
    {
        var json = JsonSerializer.Serialize(update, Assets.Json);
        if (update.Visual) json = update.Lease + "/" + json;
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
        Active = reported = Finalized = reusedCounters = awaitingFinalRoster = false;
        bestResult = null;
        firstResult = endSeen = missingSince = null;
        lastStatus = lastView = "";
        Generation = Interlocked.Increment(ref counter);
    }

    private static bool MatchesEnd(Live previous, Live incoming) =>
        incoming.Ended && incoming.Time >= previous.Time && incoming.Players.Length == 5 &&
        incoming.Allies.Length == 5 && previous.Allies.All(incoming.Allies.Contains) &&
        previous.Enemies.All(incoming.Enemies.Contains) &&
        !(previous.Win.HasValue && incoming.Win.HasValue && previous.Win != incoming.Win) &&
        previous.Players.All(old => incoming.Players.Any(row => row.Hero == old.Hero &&
            row.K >= old.K && row.D >= old.D && row.A >= old.A));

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
            if (Last != null && (Last.Ended || reported && current.Ended))
            {
                // Only an actual final roster may replace a provisional
                // snapshot. A stale live frame cannot inherit an end flag.
                if (reported && !awaitingFinalRoster || !MatchesEnd(Last, current)) return null;
                current = current with { Win = current.Win ?? Last.Win };
                reported = false;
                if (bestResult != null && bestResult.Players.Any(old => current.Players.Any(p =>
                    p.Hero == old.Hero && (old.K < p.K || old.D < p.D || old.A < p.A))))
                {
                    bestResult = null;
                    firstResult = null;
                }
            }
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
            Last = current;
        }
        if (Finalized) return null;
        if (Last == null)
        {
            Active = false;
            return Note(note != "" ? note : gameRunning ? "正在连接本机对局" :
                flow == null ? "等待对局 · 本机客户端未连接" : "等待排位选人或海克斯大乱斗");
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
            reported = awaitingFinalRoster = false;
            bestResult = null;
            endSeen = firstResult = null;
            lastStatus = "";
            return Change(new(first ? "start" : "live", current.Hero, current.Allies, current.Enemies,
                current.Items, Status: flow == null ? "已连接 · 局内数据" : "已连接 · 自动识别中",
                Completed: current.Completed, Boots: current.Boots, Opponents: current.Opponents,
                Level: current.Level, Gold: current.Gold));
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

    public Update? EndFromTail(Live anchor, bool win, long now)
    {
        if (!Active || Finalized || !ReferenceEquals(Last, anchor) || anchor.Anchor == null || anchor.Ended) return null;
        // This event confirms the result, but the five counters still belong to
        // the preceding complete roster. Never present them as settled damage.
        Last = anchor with { Ended = true, Win = win };
        Active = false;
        endSeen = now;
        return Last.Players.Length == 5 ? Snapshot("recent") : Note("正在核对本局结算");
    }

    private Update Snapshot(string source)
    {
        reported = true;
        if (source == "event" && reusedCounters) source = "recent";
        awaitingFinalRoster = source is "recent" or "interrupted";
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

internal sealed class GameMonitor(Action<Update> send, Action<bool, long> setActive, BoardVision board)
{
    public async Task Run(CancellationToken token)
    {
        using var client = new LocalClient();
        using var lobby = new DraftReader();
        var session = new GameSession();
        bool drafting = false, wasRanked = false;
        var continuity = new RankContinuity();
        int failures = 0;
        while (!token.IsCancellationRequested)
        {
            var running = false;
            var clientFront = false;
            try
            {
                running = WindowLocator.GameRunning();
                var flow = await client.GetFlow(token);
                token.ThrowIfCancellationRequested();
                Update? change;
                bool ranking = !running && flow?.RankedSelect == true;
                bool selecting = !running && !ranking && flow is { Phase: "ChampSelect", Mayhem: true };
                var draft = selecting ? await client.GetDraft(token) : null;
                var ranked = ranking ? await client.GetRanked(flow!, token) : null;
                bool visual = false;
                long lease = board.Revision;
                bool Enabled() => board.Enabled && board.Revision == lease;
                if (!running && draft == null && ranked == null && board.Enabled && (flow == null || selecting || ranking) &&
                    (ranking || selecting || session.CanReadDraft(Environment.TickCount64)) &&
                    WindowLocator.Client() is { } window)
                {
                    clientFront = true;
                    if (!selecting)
                        ranked = await RankedVision.Observe(window, Enabled, flow?.Queue ?? 0, token);
                    if (!ranking && ranked == null && Enabled() && (!wasRanked || selecting))
                        draft = await lobby.Observe(window, Enabled, selecting, token);
                    visual = (ranked != null || draft != null) && Enabled();
                    if (!visual) { ranked = null; draft = null; }
                }
                else lobby.Release();
                if (ranking && ranked != null)
                {
                    var check = await client.GetFlow(token);
                    if (check?.RankedSelect != true || check.Queue != flow!.Queue || check.Game != flow.Game)
                    {
                        flow = check;
                        ranking = visual = false;
                        ranked = null;
                    }
                }
                if ((visual || ranking) && WindowLocator.GameRunning())
                {
                    running = true;
                    ranking = selecting = visual = false;
                    ranked = null;
                    draft = null;
                }
                var lastEpoch = continuity.Epoch;
                ranked = continuity.Observe(flow, ranked, running || draft != null, clientFront,
                    Enabled(), lease, Environment.TickCount64);
                if (ranked != null) visual = ranked.Visual;
                bool rankScreen = ranking || ranked != null;
                if (rankScreen || selecting || draft != null)
                {
                    if (!drafting || wasRanked != rankScreen || rankScreen && continuity.Epoch != lastEpoch)
                        session.Reset();
                    drafting = true;
                    wasRanked = rankScreen;
                    if (rankScreen)
                    {
                        var status = ranked?.Verifying == true ? "正在核对可选英雄" :
                            ranked?.Held == true ? ranked.Visual ? "已切出客户端 · 识别暂停" : "等待客户端重新连接" :
                            ranked?.Visual == true ? "征召选人 · 画面推断" :
                            ranked?.Phase == "locked" ? "已锁定英雄" :
                            ranked?.Phase == "ban" ? "排位 · 禁用中" : "排位 · 选人中";
                        change = session.Change(ranked == null ? new("status", Status: "等待排位选人数据") :
                            new("draft", Status: status, Ranked: ranked, Visual: visual, Lease: lease));
                    }
                    else
                    {
                        var status = visual ? "选人画面推断 · 按海克斯规则" :
                            draft?.Offers?.Length > 0 ? "选人中 · 比较手上的英雄卡" : "选人中 · 已同步备选池";
                        change = session.Change(draft == null ? new("status", Status: "等待分配英雄") :
                            new("draft", Hero: draft.Hero, Allies: draft.Allies, Bench: draft.Bench, Offers: draft.Offers,
                                Status: status, Visual: visual, Lease: lease));
                    }
                }
                else
                {
                    if (drafting) session.Reset();
                    drafting = wasRanked = false;
                    var (live, notice) = flow?.Ranked == true
                        ? (null, flow.InGame || running ? "排位对局中 · 选人提示已收起" : "")
                        : running || flow?.InGame == true ? await client.GetLive(flow, token) : (null, "");
                    change = session.Step(flow, live, Environment.TickCount64, running, notice);
                }
                token.ThrowIfCancellationRequested();
                setActive(session.Active, session.Generation);
                board.Bind(session.Generation, session.Active && running ? session.Last?.Team ?? 0 : 0);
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
                if (running && session.Active && session.Last is { Anchor: not null, Ended: false } anchor)
                {
                    // Two small requests inside the normal interval. No additional
                    // roster download. The event anchor never crosses a poll cycle.
                    var next = Environment.TickCount64 + 1150;
                    foreach (var remaining in new[] { 770, 385 })
                    {
                        var wait = next - remaining - Environment.TickCount64;
                        if (wait > 0) await Task.Delay((int)wait, token);
                        if (next - Environment.TickCount64 < 270 || !WindowLocator.GameRunning()) break;
                        var won = await client.GetEnd(anchor, token);
                        token.ThrowIfCancellationRequested();
                        if (won is not bool result || session.EndFromTail(anchor, result, Environment.TickCount64) is not { } report)
                            continue;
                        board.Bind(session.Generation, 0);
                        setActive(false, session.Generation);
                        send(report with { Round = session.Generation });
                        break;
                    }
                    var delay = next - Environment.TickCount64;
                    if (delay > 0) await Task.Delay((int)delay, token);
                    continue;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception)
            {
                // Do not surface private exception strings from client data or local paths.
                session.Disconnected();
                board.Bind(session.Generation, 0);
                setActive(false, session.Generation);
                if (failures++ == 0) send(new("status", Status: "本机接口暂不可用，正在重试"));
            }
            await Task.Delay(drafting ? 580 : running ? 1150 : clientFront ? 850 : session.Last != null && !session.Finalized ? 1650 : 2300, token);
        }
    }
}

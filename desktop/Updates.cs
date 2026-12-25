namespace HexParty;

internal sealed partial class MainWindow
{
    private readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 30000 };
    private readonly PackStore store = PackStore.Local();
    private readonly Feed feed = new(Feed.Get);
    private CancellationTokenSource? checking;
    private UpdatePack? currentPack, incoming;
    private bool autoUpdate, restoring, saving;
    private long checkAt;
    private string updateStatus = "bundled", region = "";
    private int revision;

    private bool BetweenGames => !sample && activeRound < 0 && draftView == null &&
        (smoke || !WindowLocator.GameRunning());

    private void StartData()
    {
        autoUpdate = !smoke && store.Enabled;
        if (!smoke)
        {
            var (pack, failed) = store.Load();
            if (failed) updateStatus = "recovered";
            if (pack != null) Introduce(pack, true);
            // Let the monitor establish draft/round state before checking the network.
            checkAt = Environment.TickCount64 + 4500;
            refreshTimer.Tick += (_, _) => CheckWhenDue();
            refreshTimer.Start();
            _ = FirstCheck();
        }
        DataStatus();
    }

    private async Task FirstCheck()
    {
        await Task.Delay(4800);
        if (!closing) CheckWhenDue();
    }

    private void CheckWhenDue()
    {
        if (autoUpdate && Environment.TickCount64 >= checkAt && BetweenGames) _ = CheckData(false);
    }

    private void DataStatus(string? state = null)
    {
        if (state != null) updateStatus = state;
        Post(new { kind = "feedStatus", state = updateStatus, autoUpdate, region,
            busy = checking != null || incoming != null || saving, cached = currentPack != null });
    }

    private void SetUpdates(bool enabled)
    {
        if (smoke) { autoUpdate = enabled; DataStatus(); return; }
        try
        {
            store.Enable(enabled);
            autoUpdate = enabled;
            if (!enabled) checking?.Cancel();
            else checkAt = 0;
            DataStatus();
            if (enabled) CheckWhenDue();
        }
        catch (Exception) { DataStatus("settingError"); }
    }

    private async Task CheckData(bool manual)
    {
        if (checking != null || saving || incoming != null || closing || (!manual && !autoUpdate)) return;
        if (!BetweenGames) { if (manual) DataStatus("game"); return; }
        if (smoke) { DataStatus("offline"); return; }
        using var timeout = checking = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        DataStatus("checking");
        var prior = currentPack;
        var retry = true;
        try
        {
            var result = await Task.Run(() => feed.Check(prior, manual, timeout.Token));
            if (closing) return;
            timeout.Token.ThrowIfCancellationRequested();
            region = result.Region;
            retry = result.State == "mismatch";
            if (result.Pack == null) updateStatus = result.State;
            else AcceptDownloaded(result.Pack);
        }
        catch (OperationCanceledException) { updateStatus = autoUpdate || manual ? "offline" : "stopped"; }
        catch (Exception e) when (e is HttpRequestException or IOException && e is not InvalidDataException)
        {
            updateStatus = "offline";
        }
        catch (Exception) { updateStatus = "rejected"; }
        finally
        {
            checking = null;
            checkAt = Environment.TickCount64 + (updateStatus == "game" ? 0 : retry ? 1800000 : 43200000);
            if (!closing) DataStatus();
        }
    }

    // Recheck after the download. A match or draft can start during any fetch.
    private void AcceptDownloaded(UpdatePack pack)
    {
        if (!BetweenGames) { updateStatus = "game"; return; }
        Introduce(pack, false);
    }

    // The page normalizes item stats with the same parser as the offline build.
    // Commit only the exact native candidate the page acknowledged, never web data.
    private void Introduce(UpdatePack pack, bool cached)
    {
        restoring = cached;
        incoming = pack;
        Post(new { kind = "dataPack", revision = ++revision, pack, cached, changes = PatchNumbers.Compare(pack) });
    }

    private async Task Applied(int id, bool success)
    {
        if (id != revision || incoming == null) return;
        var pack = incoming;
        incoming = null;
        if (!success) { DataStatus("rejected"); return; }
        currentPack = pack;
        foreach (var (key, row) in pack.Items)
            if (Catalog.Gear.TryGetValue(key, out var item))
                Catalog.Gear[key] = (item.Name, row.Price, item.Tile);
        if (restoring || smoke)
        {
            DataStatus(updateStatus == "recovered" ? "recovered" : "cached");
            return;
        }
        saving = true;
        try
        {
            await Task.Run(() => store.Save(pack));
            updateStatus = "updated";
        }
        catch (Exception) { updateStatus = "unsaved"; }
        finally { saving = false; if (!closing) DataStatus(); }
    }

    private void StopData()
    {
        refreshTimer.Dispose();
        checking?.Cancel();
    }
}

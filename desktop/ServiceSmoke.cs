namespace HexParty;

internal sealed partial class MainWindow
{
    // Stub only the subscription call. Keep the actual command surface, input
    // normalization, preview, cancellation, state invalidation and rendering.
    private async Task PreviewService(Func<string,string,Task> until, string view, bool send = false,
        Func<string,Task>? shot = null)
    {
        var before = testAnalysisRuns;
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=analysis]').click()");
        await until("pop.open && !!pop.querySelector('[data-service=send]') && document.querySelector('.fact-preview pre')?.textContent.includes('\"" +
            view + "\"') && !document.querySelector('.fact-preview pre').textContent.includes('PRIVATE_CANARY')",
            "Codex preview " + view);
        if (testAnalysisRuns != before) throw new InvalidDataException("request before consent");
        if (shot != null) await shot("codex-" + view);
        if (send)
        {
            var id = briefId;
            await Browser.ExecuteScriptAsync("document.querySelector('[data-service=send]').click()");
            _ = ConfirmAnalysis(id);
            await until("document.querySelector('.analysis-note')?.innerText.includes('示例分析')", "analysis response " + view);
            await ConfirmAnalysis(id);
            if (testAnalysisRuns != before + 1) throw new InvalidDataException("duplicate model turn");
        }
        await Browser.ExecuteScriptAsync("pop.close()");
        await until("!pop.open && !document.querySelector('.fact-preview')", "dismiss analysis " + view);
    }

    // Opt-in offline round trip from a verified public --feed-fixture pack.
    private async Task UpdateSmoke(Func<string,string,Task> until, Func<string,Task> shot, string path)
    {
        if (!smoke || new FileInfo(path).Length > 6000000) throw new InvalidDataException("fixture");
        var pack = System.Text.Json.JsonSerializer.Deserialize<UpdatePack>(await File.ReadAllBytesAsync(path), Assets.Json)!;
        pack.Validate();
        if (pack.Version != Catalog.BuiltVersion || pack.Seq != Catalog.BuiltSeq || !BetweenGames)
            throw new InvalidDataException("baseline fixture required");
        const string id = "3036";
        var price = pack.Items[id].Price;
        var changed = pack with { Items = new(pack.Items) { [id] = pack.Items[id] with { Price = price + 100 } } };
        activeRound = 42;
        AcceptDownloaded(changed);
        if (updateStatus != "game" || incoming != null) throw new InvalidDataException("accepted late update");
        activeRound = -1;
        AcceptDownloaded(changed);
        await until($"I[3036].price === {price+100} && !HotData.state.busy", "new price active in purchase planner");
        await Browser.ExecuteScriptAsync("document.querySelector('.tools [data-go=sources]').click()");
        await until("!!pop.querySelector('.feed-changes summary')", "show price-only update");
        await Browser.ExecuteScriptAsync("pop.querySelector('.feed-changes summary').click()");
        await until($"pop.querySelector('.change-list')?.innerText.includes('{price} → {price+100}')", "numeric patch lines");
        await shot("desktop-patch");
        if (Catalog.Gear[id].Price != price+100) throw new InvalidDataException("HUD price");
        await Browser.ExecuteScriptAsync("pop.querySelector('[data-service=patch]').click()");
        await until("pop.querySelector('.fact-preview')?.textContent.includes('售价')", "same change in optional model preview");
        await Browser.ExecuteScriptAsync("pop.close()");
        AcceptDownloaded(pack);
        await until($"I[3036].price === {price} && !HotData.changed().items.length", "restore original fixture");
        Console.WriteLine("PASS identical updates in WebView, HUD and preview, active game defers download");
    }

    private async Task ServiceSmoke(Func<string,string,Task> until, Func<string,Task> shot)
    {
        await Browser.ExecuteScriptAsync("document.querySelector('.tools [data-go=sources]').click()");
        await until("!!document.querySelector('#feedInfo [data-service=sync]')", "manual data check available");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=auto]').click()");
        await until("document.querySelector('[data-service=auto]')?.getAttribute('aria-checked')==='true'", "enable automatic data refresh");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=auto]').click()");
        await until("document.querySelector('[data-service=auto]')?.getAttribute('aria-checked')==='false'", "opt out of automatic checks");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=sync]').click()");
        await until("document.querySelector('#feedInfo').innerText.includes('继续使用本地数据')", "offline retains current database");
        await shot("desktop-updates");
        await Browser.ExecuteScriptAsync("pop.close()");
        await PreviewService(until, "aug", true);
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=analysis]').click()");
        await until("!!document.querySelector('[data-service=send]')", "analysis cancel available");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=send]').click();pop.close()");
        await Task.Delay(500);
        await until("!pop.open && !document.querySelector('.analysis-note')", "cancel discards answer");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=analysis]').click()");
        await until("!!document.querySelector('[data-service=send]')", "new analysis after cancel");
        await Browser.ExecuteScriptAsync("s.offer=['1022','1081','1328'];render()");
        await until("pop.innerText.includes('已变化') && !pop.querySelector('[data-service=send]')", "superseded choice invalidates preview");
        await Browser.ExecuteScriptAsync("pop.close();s.offer=[];render()");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=analysis]').click()");
        await until("!!document.querySelector('[data-service=send]')", "analysis before reroll");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=send]').click();s.offer=['1322','1022','1081'];render()");
        await Task.Delay(500);
        await until("pop.innerText.includes('已变化') && !pop.querySelector('.analysis-note')", "reroll discards an in-flight answer");
        await Browser.ExecuteScriptAsync("pop.close();s.offer=[];render()");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=analysis]').click()");
        await until("!!document.querySelector('[data-service=send]')", "preview before expiration");
        previewExpires = Environment.TickCount64 - 1;
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=send]').click()");
        await until("pop.innerText.includes('预览已过期')", "expired preview never sends");
        await Browser.ExecuteScriptAsync("pop.close()");
        if (testAnalysisRuns != 3) throw new InvalidDataException("unexpected subscription requests");
        if (Environment.GetEnvironmentVariable("HEXPARTY_TEST_PACK") is { Length: > 0 } path)
            await UpdateSmoke(until, shot, path);
        Console.WriteLine("PASS explicit consent, no duplicate runs, cancelled and stale result isolation");
    }
}

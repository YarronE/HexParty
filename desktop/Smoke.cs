using Microsoft.Web.WebView2.Core;
using System.Drawing.Imaging;
using System.Diagnostics;

namespace HexParty;

internal sealed partial class MainWindow
{
    // Runs in a separate off-screen window, disconnected from the actual game and client.
    private async Task Smoke()
    {
        var directory = Environment.GetEnvironmentVariable("HEXPARTY_TEST_OUTPUT");
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        async Task Until(string predicate, string step)
        {
            var limit = Stopwatch.StartNew();
            while (limit.ElapsedMilliseconds < 12000)
            {
                if (ready && await Browser.ExecuteScriptAsync($"Boolean({predicate})") == "true")
                {
                    Console.WriteLine("PASS " + step);
                    return;
                }
                await Task.Delay(90);
            }
            var stage = await Browser.ExecuteScriptAsync("document.body.innerText.slice(0,200)");
            throw new InvalidDataException(step + " timed out " + stage);
        }
        async Task Click(string id)
        {
            await Browser.ExecuteScriptAsync($"document.querySelector('[data-native=\"{id}\"]')?.click()");
        }
        async Task Shot(string name)
        {
            if (string.IsNullOrEmpty(directory)) return;
            await Task.Delay(320);
            using var output = File.Create(Path.Combine(directory, name + ".png"));
            await Browser.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
        }
        await Until("document.querySelector('.hp-tools') && document.querySelectorAll('.card').length>=3", "offline page");
        await Task.Delay(300);
        Console.WriteLine($"DPI {DeviceDpi} Zoom {web.ZoomFactor} Size {web.ClientSize} View " +
            await Browser.ExecuteScriptAsync("[innerWidth,innerHeight,devicePixelRatio]"));
        await Shot("desktop-home");
        await Click("record");
        await Until("document.querySelector('[data-native=record]').innerText.includes('关')", "mouse observation off");
        await Click("record");
        await Until("document.querySelector('[data-native=record]').innerText.includes('开')", "mouse observation on");
        await Click("pause");
        await Until("document.querySelector('.hp-status').innerText.includes('暂停')", "pause");
        await Click("pause");
        await Click("preview");
        await Until("s.view==='team' && s.pool.includes('222') && s.locked.length===4 && !s.locked.includes('67')", "team");
        await Shot("desktop-draft");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\"tab:aug\"]').click();document.querySelector('[data-go=addPick]').click()");
        await Until("pop.open && target==='pick'", "open a draft picker before live transition");
        await Click("play");
        await Until("s.hero==='222' && s.own.join()==='6676' && s.offer.length===3 && document.querySelectorAll('.hp-faces img').length===10", "live data");
        await Until("!pop.open && !pop.querySelector('#picker') && s.picks.length===0", "discard old picker on new game");
        await Browser.ExecuteScriptAsync("picker('hero');pop.querySelector('[data-go=\"choose:54\"]').click()");
        await Until("pop.open && s.hero==='222' && s.offer.length===3", "block stale hero choice during game");
        await Browser.ExecuteScriptAsync("pop.close()");
        if (!string.IsNullOrEmpty(directory))
            await Until("!toast.classList.contains('show')", "guard notice clears");
        if (!demoRecognized) throw new InvalidDataException("real offline OCR unavailable in demo");
        await Shot("desktop-game");
        await Click("hudPreview");
        await Until("document.querySelector('.hp-preview')?.naturalWidth===1600", "HUD preview");
        if (hud?.Cards.Length != 3 || !hud.Valid() || hud.Hero != "金克丝") throw new InvalidDataException("HUD payload");
        if (!string.IsNullOrEmpty(directory))
        {
            using var pic = OverlayArt.Preview(hud);
            pic.Save(Path.Combine(directory, "desktop-hud.png"), ImageFormat.Png);
        }
        await Browser.ExecuteScriptAsync("document.querySelector('dialog').close()");
        async Task ExpectHud(Func<Hud, bool> check, string step)
        {
            for (int i = 0; i < 80; i++)
            {
                if (hud != null && check(hud)) { Console.WriteLine("PASS " + step); return; }
                await Task.Delay(55);
            }
            throw new InvalidDataException(step);
        }
        async Task Choose(string id)
        {
            await Browser.ExecuteScriptAsync($"document.querySelector('.cards [data-go=\"pick:{id}\"]')?.click()");
        }
        var original = activeOffer;
        var initialGear = hud.Build;
        await Click("reroll");
        await Until("s.offer.join()==='1047,1336,1328' && s.picks.length===0 && document.querySelectorAll('.cards .card').length===3", "reroll middle only");
        if (!demoRecognized || activeOffer <= original) throw new InvalidDataException("reroll OCR failed");
        await ExpectHud(h => h.Cards.Length == 3 && h.Cards[1].Title == "升级：无尽之刃", "HUD changed after reroll");
        Deliver(new("chosen", Cards: Sample.Deck(0, false), Offer: original, Slot: 1, Preview: true));
        await Until("s.picks.length===0 && s.offer[1]==='1336'", "old offer rejected");
        await Choose("1336");
        await Until("s.picks.join()==='1336' && document.querySelector('.hp-status').innerText.includes('已自动记下')", "automatic selection through tracker");
        await Until("s.offer.join()==='2010,1048,1088' && document.querySelector('.cards').innerText.includes('强化联动')", "follow-up hand");
        if (!demoRecognized) throw new InvalidDataException("second hand OCR failed");
        await ExpectHud(h => h.Cards.Length == 3 && h.Cards[0].Highlight && h.Cards[0].Reason.Contains("无尽") &&
            h.Picks.Contains("无尽") && h.Build.StartsWith("无尽之刃") && h.Build != initialGear && h.Why.Contains("无尽"),
            "picked upgrade affects both HUD gear and card rank");
        await Shot("desktop-linked");
        if (!string.IsNullOrEmpty(directory))
        {
            using var pic = OverlayArt.Preview(hud!);
            pic.Save(Path.Combine(directory, "desktop-hud-linked.png"), ImageFormat.Png);
        }
        await Choose("2010");
        await Until("s.picks.join()==='1336,2010' && s.offer.join()==='1022,1170,3052,1007' && document.querySelectorAll('.cards.four .card').length===4", "second pick and four-card hand");
        await ExpectHud(h => h.Cards.Length == 4 && h.Cards[3].Title == "大力", "fourth card reaches overlay");
        if (!demoRecognized) throw new InvalidDataException("four-card OCR failed");
        await Shot("desktop-four");
        if (!string.IsNullOrEmpty(directory))
        {
            using var pic = OverlayArt.Preview(hud!);
            pic.Save(Path.Combine(directory, "desktop-hud-four.png"), ImageFormat.Png);
        }
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031"] });
        await ExpectHud(h => h.Picks.Contains("双发快射") && h.Why.Contains("双发快射") &&
            !h.Build.Contains("无尽") && h.Cards.Length == 4, "owned items remove fulfilled upgrade");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\"tab:items\"]').click()");
        await Until("document.querySelector('.nextGear').innerText.includes('双发快射') && !document.querySelector('.nextGear').innerText.includes('无尽')", "one equipment plan in both views");
        await Shot("desktop-build");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\"tab:aug\"]').click()");
        await Click("reroll");
        await Until("s.offer.join()==='1320,1170,3052,1007' && s.picks.length===2", "reroll first of four");
        await Choose("1007");
        await Until("s.picks.join()==='1336,2010,1007' && s.offer.join()==='1077,1084,1092'", "fourth choice leads to three-card hand");
        await ExpectHud(h => h.Cards.Length == 3 && h.Picks.Contains("大力"), "four to three updates summary");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\"unpick:1007\"]').click()");
        await Until("s.picks.join()==='1336,2010'", "correct fourth choice");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\"unpick:2010\"]').click()");
        await ExpectHud(h => !h.Picks.Contains("双发快射") && !h.Why.Contains("双发快射"), "manual correction removes influence immediately");
        Post(new { kind = "remember", index = 1, round = activeRound, offer = activeOffer, preview = true });
        await Until("s.picks.join()==='1336,1084' && s.offer.length===0", "optional fallback record");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\"unpick:1084\"]').click()");
        await Until("s.picks.join()==='1336'", "correction before reconnect");
        Deliver(new("status", Status: "等待重连", Preview: true));
        Deliver(Sample.Play() with { Enemies = ["67", "86"] });
        await Until("s.picks.length===1 && s.flags.length===0", "reconnect retains chosen augment");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\u0022tab:items\u0022]').click()");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\u0022issue:magic\u0022]').click()");
        Deliver(Sample.Play() with { Kind = "live" });
        await Until("s.picks.length===1 && s.flags.includes('magic') && s.flags.includes('hp')", "complete roster and manual flags");
        await Click("finish");
        await Until("s.report?.teamKills===46 && s.report.result.length===5 && s.fun && s.anon && s.demo && s.view==='recap'", "automatic funny report");
        await Until("recapText().includes('金克丝（我）') && recapText().includes('璐璐') && !recapText().includes('Sample')", "hero labels without account identifiers");
        await Until("document.querySelector('.recap-build')?.innerText.includes('助手记录') && recapText().includes('无尽之刃') && !recapText().includes('双发快射')", "report uses only retained assistant notes");
        var verified = GameReader.Result(Sample.History(), Sample.Game, GameReader.Current(Sample.Response(true), Sample.Over, out _)!, true);
        Deliver(Sample.End() with { Report = verified });
        await Until("document.querySelector('.recap-build')?.innerText.includes('结算持有') && recapText().includes('双发快射') && s.picks.join()==='1336'", "verified final holdings override notes for the report only");
        await Shot("desktop-recap");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=png]').click()");
        for (int n = 0; testPoster == null && n < 60; n++) await Task.Delay(100);
        if (testPoster == null || testPoster.Length < 50000) throw new InvalidDataException("PNG export");
        if (!string.IsNullOrEmpty(directory))
            await File.WriteAllBytesAsync(Path.Combine(directory, "desktop-poster.png"), testPoster);
        Console.WriteLine("PASS anonymous poster export");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=edit]').click()");
        Deliver(Sample.End());
        await Until("!s.report && document.querySelector('[data-native=openReport]')", "protect ongoing edits");
        Deliver(Sample.Draft() with { Round = 2 });
        Deliver(Sample.Play() with { Round = 3 });
        Deliver(new("cards", Cards: Sample.Cards(false), Preview: true, Round: 3, Offer: 4));
        Deliver(new("chosen", Cards: Sample.Cards(false), Preview: true, Round: 0, Offer: 4, Slot: 1));
        await Until("s.picks.length===0 && s.offer.length===3 && !document.querySelector('[data-native=openReport]')", "new game clears old report action");
        Deliver(Sample.End());
        await Until("s.offer.length===3 && s.view==='aug' && !document.querySelector('[data-native=openReport]')", "ignore stale report");
        await Click("exit");
        await Until("s.view==='aug' && s.picks.length===0 && s.report===null && !s.demo && document.querySelector('[data-native=preview]')", "restored state");
        await Click("preview");
        await Until("document.querySelector('[data-native=watch]')", "scripted demo available");
        await Click("watch");
        await Until("s.picks.join()==='1336,2010' && s.own.join()==='6676,3031' && s.view==='items'", "hands-free demo purchases");
        await Until("s.view==='recap' && s.report?.teamKills===46 && s.anon && s.fun", "hands-free demo to report");
        await Until("s.report.augments.source==='助手记录' && s.report.augments.ids.join()==='1336,2010'", "hands-free replay keeps both picks on recap");
        await Click("exit");
        await Until("s.picks.length===0 && s.view==='aug' && !s.report", "automatic demo isolated");
        await Click("preview");
        await Until("document.querySelector('[data-native=watch]')", "demo re-entry");
        await Click("watch");
        await Click("exit");
        await Task.Delay(600);
        await Until("s.view==='aug' && !s.offer.length && !s.picks.length && !s.demo", "cancel replay discards outstanding reads");
        if (externalRequests > 0 || rejected > 0) throw new InvalidDataException($"requests={externalRequests}, invalid={rejected}");
        Console.WriteLine("PASS zero external page requests, zero rejected messages");
        ExitCode = 0;
        Close();
    }
}

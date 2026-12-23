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
        await Click("pause");
        await Until("document.querySelector('.hp-status').innerText.includes('暂停')", "pause");
        await Click("pause");
        await Click("preview");
        await Until("s.view==='team' && s.pool.includes('222') && s.locked.length===4 && !s.locked.includes('67')", "team");
        await Shot("desktop-draft");
        await Click("play");
        await Until("s.hero==='222' && s.own.join()==='6676' && s.offer.length===3 && document.querySelectorAll('.hp-faces img').length===10", "live data");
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
        await Click("reroll");
        await Until("A[s.offer[0]]?.name==='超凡邪恶' && document.querySelectorAll('.cards .card').length===3", "reroll");
        if (!demoRecognized) throw new InvalidDataException("reroll OCR failed");
        Post(new { kind = "remember", index = 1, preview = true });
        await Until("s.picks.length===1 && A[s.picks[0]].name==='杀戮时间到了' && s.offer.length===0", "assistant choice");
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
        await Shot("desktop-recap");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=png]').click()");
        for (int n = 0; testPoster == null && n < 60; n++) await Task.Delay(100);
        if (testPoster == null || testPoster.Length < 50000) throw new InvalidDataException("PNG export");
        Console.WriteLine("PASS anonymous poster export");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=edit]').click()");
        Deliver(Sample.End());
        await Until("!s.report && document.querySelector('[data-native=openReport]')", "protect ongoing edits");
        Deliver(Sample.Draft() with { Round = 2 });
        Deliver(Sample.Play() with { Round = 3 });
        Deliver(new("cards", Cards: Sample.Cards(false), Preview: true));
        await Until("s.picks.length===0 && s.offer.length===3 && !document.querySelector('[data-native=openReport]')", "new game clears old report action");
        Deliver(Sample.End());
        await Until("s.offer.length===3 && s.view==='aug' && !document.querySelector('[data-native=openReport]')", "ignore stale report");
        await Click("exit");
        await Until("s.view==='aug' && s.picks.length===0 && s.report===null && !s.demo && document.querySelector('[data-native=preview]')", "restored state");
        if (externalRequests > 0 || rejected > 0) throw new InvalidDataException($"requests={externalRequests}, invalid={rejected}");
        Console.WriteLine("PASS zero external page requests, zero rejected messages");
        ExitCode = 0;
        Close();
    }
}

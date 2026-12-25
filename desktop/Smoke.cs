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
        // Use real windows over an off-screen rectangle. DrawToBitmap only
        // paints our synthetic control. No desktop pixels are collected.
        var focused = false;
        foreach (var surface in panels) surface.GotFocus += (_, _) => focused = true;
        void CheckPanels(bool strip, int cards, string name)
        {
            var model = hud ?? throw new InvalidDataException("missing HUD");
            var desktop = SystemInformation.VirtualScreen;
            var area = new Rectangle(desktop.Left - 5000, desktop.Top - 4000, 2560, 1440);
            PresentPanels(area, model);
            var panel = panels[OverlayArt.GearPanel];
            if (focused || panel.Presented != strip || panels.Skip(1).Take(4).Count(p => p.Presented) != cards ||
                panels.Any(p => p.Presented && (p.Bounds.IntersectsWith(desktop) || p.ContainsFocus || (SelfTest.WindowStyle(p.Handle, -20) & 8) == 0)))
                throw new InvalidDataException("native panel visibility or focus: " + name);
            if (strip)
            {
                var expected = OverlayArt.BoundsFor(area.Size, OverlayArt.GearPanel, model);
                expected.Offset(area.Location);
                if (expected != panel.Bounds) throw new InvalidDataException("native strip bounds: " + panel.Bounds);
                using var painting = new Bitmap(panel.Width, panel.Height);
                panel.DrawToBitmap(painting, panel.ClientRectangle);
                if (painting.GetPixel(2, 7).R < 180) throw new InvalidDataException("native strip not painted");
                if (!string.IsNullOrEmpty(directory)) painting.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
            }
            Console.WriteLine("PASS native panel " + name);
        }
        await Until("document.querySelector('.hp-tools') && document.querySelectorAll('.card').length>=3", "offline page");
        await Task.Delay(300);
        Console.WriteLine($"DPI {DeviceDpi} Zoom {web.ZoomFactor} Size {web.ClientSize} View " +
            await Browser.ExecuteScriptAsync("[innerWidth,innerHeight,devicePixelRatio]"));
        await Until("document.querySelectorAll('.hp-actions [role=switch]').length===3 && document.querySelector('[data-native=toggle]').getAttribute('aria-checked')==='true'", "recognition, recording and overlay switches");
        await Shot("desktop-home");
        await ServiceSmoke(Until, Shot);
        await RankedSmoke(Until, Click, Shot, ExpectHud, directory);
        if (focused) throw new InvalidDataException("ranked panel activated");
        await Click("observe");
        await Until("document.querySelector('[data-native=observe][role=switch]')?.getAttribute('aria-checked')==='false'", "disable visual scouting");
        await Click("observe");
        await Until("document.querySelector('[data-native=observe][role=switch]')?.getAttribute('aria-checked')==='true'", "enable visual scouting");
        await Click("record");
        await Until("document.querySelector('[data-native=record][role=switch]')?.getAttribute('aria-checked')==='false'", "mouse observation off");
        await Click("record");
        await Until("document.querySelector('[data-native=record][role=switch]')?.getAttribute('aria-checked')==='true'", "mouse observation on");
        await Click("toggle");
        await Until("document.querySelector('[data-native=toggle]').getAttribute('aria-checked')==='false'", "hide overlay switch");
        await Click("toggle");
        await Until("document.querySelector('[data-native=toggle]').getAttribute('aria-checked')==='true'", "restore overlay switch");
        await Click("pause");
        await Until("document.querySelector('.hp-status').innerText.includes('暂停')", "pause");
        await Click("pause");
        await Click("preview");
        await Until("s.view==='team' && s.pool.includes('222') && s.locked.length===4 && !s.locked.includes('67')", "team");
        await ExpectHud(h => h.Draft?.Any(r => r.Id == "222") == true, "bench suggestions keep the player's current champion in view");
        await Shot("desktop-draft");
        await PreviewService(Until, "team");
        Deliver(Sample.Draft() with { Hero = "", Allies = ["222", "99", "117", "45"], Bench = [], Offers = ["111", "67", "54"] });
        await Until("s.draftCurrent==='' && s.draftOffers.join()==='111,67,54' && document.querySelector('.draft-advice').innerText.includes('这轮选谁')", "three initial personal choices");
        await ExpectHud(h => h.Draft is [{ Id: "111" }, _, _] && h.Hero == "", "frontline suggestion on the selection overlay");
        var draftArea = new Rectangle(SystemInformation.VirtualScreen.Left - 5000, -3900, 1520, 855);
        PresentPanels(draftArea, hud!);
        var draftPanel = panels[OverlayArt.GearPanel];
        if (focused || !draftPanel.Presented || !draftArea.Contains(draftPanel.Bounds) ||
            panels.Count(p => p.Presented) != 1 || draftPanel.ContainsFocus ||
            (SelfTest.WindowStyle(draftPanel.Handle, -20) & 8) == 0)
            throw new InvalidDataException("draft panel position or focus");
        if (!string.IsNullOrEmpty(directory))
        {
            using var tip = new Bitmap(draftPanel.Width, draftPanel.Height);
            draftPanel.DrawToBitmap(tip, draftPanel.ClientRectangle);
            tip.Save(Path.Combine(directory, "desktop-draft-strip.png"), ImageFormat.Png);
        }
        Console.WriteLine("PASS native panel for initial picks without activation");
        var threeRowHeight = draftPanel.Height;
        await Shot("desktop-initial");
        Deliver(Sample.Draft() with { Hero = "", Allies = [], Bench = [], Offers = ["105", "26"] });
        await ExpectHud(h => h.Draft is [_, _], "two choices without teammates");
        PresentPanels(draftArea, hud!);
        if (focused || !draftPanel.Presented || draftPanel.Height >= threeRowHeight)
            throw new InvalidDataException("two draft choices should take two rows");
        Console.WriteLine("PASS compact draft panel");
        Deliver(Sample.Draft());
        await Until("!s.draftOffers.length && s.draftCurrent==='222' && !s.pool.includes('26')", "new bench supersedes initial cards");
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
        await Until("document.querySelector('.nextBuy')?.innerText.includes('下一件') && document.querySelector('.nextBuy img')?.naturalWidth>0", "visible item without opening build tab");
        CheckPanels(false, 3, "three recommendations replace strip");
        await Shot("desktop-game");
        await Click("hudPreview");
        await Until("document.querySelector('.hp-preview')?.naturalWidth===1600", "HUD preview");
        if (hud?.Cards.Length != 3 || !hud.Valid() || hud.Hero != "金克丝") throw new InvalidDataException("HUD payload");
        if (!string.IsNullOrEmpty(directory))
        {
            using var pic = OverlayArt.Preview(hud);
            pic.Save(Path.Combine(directory, "desktop-hud.png"), ImageFormat.Png);
        }
        await Click("seeGear");
        await Until("document.querySelector('.hp-preview')?.naturalWidth===1600 && document.querySelector('.hp-preview').alt.includes('出装推荐')", "inspect after-choice strip without a game");
        await Click("seeCards");
        await Until("document.querySelector('.hp-preview')?.alt==='选牌提示'", "return to card preview");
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
        await ExpectHud(h => h.Picks.Length == 0 && h.Cards.All(c => !c.Tag.Contains("人次")),
            "no empty pick message or sample totals over the game");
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
        await Until("document.querySelector('.nextBuy b')?.innerText==='无尽之刃' && document.querySelector('.nextBuy em')?.innerText.includes('无尽')", "main banner follows choice");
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
        CheckPanels(false, 4, "four recommendations replace strip");
        await Shot("desktop-four");
        if (!string.IsNullOrEmpty(directory))
        {
            using var pic = OverlayArt.Preview(hud!);
            pic.Save(Path.Combine(directory, "desktop-hud-four.png"), ImageFormat.Png);
        }
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031"] });
        await ExpectHud(h => h.Picks.Contains("双发快射") && h.Why.Contains("双发快射") &&
            !h.Build.Contains("无尽") && h.Cards.Length == 4, "owned items remove fulfilled upgrade");
        await ExpectHud(h => h.Gear?.Length == 2 && !h.Gear.Contains("3031") &&
            !PanelReady(new(2560, 1440), OverlayArt.GearPanel, h), "hand temporarily replaces gear");
        await Browser.ExecuteScriptAsync("document.querySelector('.nextBuy').click()");
        await Until("document.querySelector('.nextGear').innerText.includes('双发快射') && !document.querySelector('.nextGear').innerText.includes('无尽')", "one equipment plan in both views");
        await Shot("desktop-build");
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031", "3094", "3085", "3072"], Boots = "3047" });
        await Until("s.boots==='3047' && document.querySelector('.bag').innerText.includes('铁板靴') && document.querySelector('.nextGear .swap')", "footwear closes final slot and offers an exchange");
        await ExpectHud(h => h.Sell == "3094" && h.Gear is ["3153"] && h.Why.Contains("双发快射"), "exchange one item, never a seventh purchase");
        await Shot("desktop-fullswap");
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031", "3153", "3085", "3072"], Boots = "3047" });
        await Until("document.querySelector('.nextGear').innerText.includes('保留现装')", "keep completed build on small gains");
        await ExpectHud(h => h.Build == "装备已满" && h.Gear?.Length == 0 && h.Sell == "", "no seventh item in overlay");
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031", "3094", "3085", "3072"] });
        await Until("s.boots==='' && document.querySelectorAll('.nextGear article').length===1", "selling boots releases exactly one slot");
        await ExpectHud(h => h.Gear?.Length == 1, "one remaining HUD item after selling boots");
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031"] });
        await Until("s.own.length===2 && document.querySelectorAll('.nextGear article').length===2", "normal live inventory restored");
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
        await Until("document.querySelectorAll('details.report > summary.reportMain').length === 5 && !document.querySelector('.reports').innerText.includes('查看分项')",
            "one expandable row per teammate");
        await Shot("desktop-recap");
        await PreviewService(Until, "recap", false, Shot);
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=png]').click()");
        for (int n = 0; testPoster == null && n < 60; n++) await Task.Delay(100);
        if (testPoster == null || testPoster.Length < 50000) throw new InvalidDataException("PNG export");
        if (!string.IsNullOrEmpty(directory))
            await File.WriteAllBytesAsync(Path.Combine(directory, "desktop-poster.png"), testPoster);
        Console.WriteLine("PASS anonymous poster export");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=edit]').click()");
        Deliver(Sample.End());
        await Until("!s.report && document.querySelector('[data-native=openReport]')", "protect ongoing edits");
        Deliver(new("draft", Preview:true, Round:700, Ranked:new RankDraft(440,"utility","pick","","",[],[],[],[])));
        await Until("s.view==='ranked' && !!s.players[0].hero", "ranked page preserves ongoing recap input");
        Deliver(Sample.Play());
        Deliver(Sample.End());
        await Until("!s.report && document.querySelector('[data-native=openReport]')", "protect hand edits across ranked select");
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
        await Until("s.draftOffers.join()==='222,45,32' && document.querySelector('.leading')?.innerText.includes('金克丝')", "hands-free demo initial cards");
        await Until("s.picks.join()==='1336,2010' && s.own.join()==='6676,3031' && s.view==='items'", "hands-free demo purchases");
        await Until("s.boots==='3006' && document.querySelector('.swap')?.innerText.includes('多米尼克领主的致意')", "hands-free demo sees armor");
        await Until("s.board.length===2 && document.querySelector('.swap')?.innerText.includes('凡性的提醒')", "hands-free demo prioritizes healing reduction");
        await Until("s.own.includes('3033') && document.querySelector('.nextGear')?.innerText.includes('保留现装')", "hands-free demo keeps completed build");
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
        await Click("preview");
        await Until("document.querySelector('[data-native=watch]')", "synthetic exit scenarios");
        Deliver(Sample.Play());
        var rerolled = Sample.Deck(0, true);
        void CloseOffer(int n, string[] hand, int slot = -1)
        {
            Deliver(new("cards", Cards: hand, Offer: n, Preview: true));
            Deliver(new("cards", Cards: [], Offer: n, Preview: true));
            Deliver(new(slot < 0 ? "unconfirmed" : "chosen", Cards: hand, Offer: n, Slot: slot,
                Preview: true, Visual: slot >= 0));
        }
        CloseOffer(30, rerolled);
        await Until("s.picks.length===0 && document.querySelector('[data-native=review]')", "missed hand has no advice weight");
        await Click("review");
        await Until("document.querySelectorAll('.hp-missed button').length===4", "last three candidates retained for review");
        await Shot("desktop-missed");
        await Click("fix/30/1336");
        await Until("s.picks.join()==='1336' && !document.querySelector('[data-native=review]')", "recover a missing pick");
        await ExpectHud(h => h.Build.Contains("无尽"), "recovered upgrade affects purchases");
        CloseOffer(31, Sample.Deck(1, false), 0);
        await Until("s.picks.join()==='1336,2010' && document.querySelector('.hp-status').innerText.includes('画面推断')", "separate visual provenance");
        await ExpectHud(h => h.Picks.Contains("推断") && h.Picks.Contains("双发快射"), "inferred hand reaches HUD");
        await ExpectHud(h => h.Cards.Length == 0 && h.Gear?.FirstOrDefault() == "3031" &&
            PanelReady(new(2560, 1440), OverlayArt.GearPanel, h), "automatic item strip after inferred choice");
        if (!string.IsNullOrEmpty(directory))
        {
            using var pic = OverlayArt.Preview(hud!);
            pic.Save(Path.Combine(directory, "desktop-hud-gear.png"), ImageFormat.Png);
        }
        CheckPanels(true, 0, "desktop-strip");
        await Shot("desktop-after-choice");
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031"] });
        await ExpectHud(h => h.Gear?.Length == 2 && !h.Gear.Contains("3031") && h.Why.Contains("双发快射") &&
            PanelReady(new(2560, 1440), OverlayArt.GearPanel, h), "purchase updates visible strip without a click");
        await Until("!document.querySelector('.nextBuy b').innerText.includes('无尽') && document.querySelector('.nextBuy em').innerText.includes('双发快射')", "purchase updates main banner without a click");
        CheckPanels(true, 0, "desktop-strip-purchased");
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031", "3094", "3085", "3072"], Boots = "3047" });
        await ExpectHud(h => h.Sell == "3094" && h.Gear is ["3153"] && h.Cards.Length == 0, "late on-hit exchange");
        CheckPanels(true, 0, "desktop-strip-swap");
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031", "3153", "3085", "3072"], Boots = "3047" });
        await ExpectHud(h => h.Build == "装备已满" && h.Cards.Length == 0, "no card panel when bag is full");
        CheckPanels(false, 0, "full bag hides the gear strip");
        Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031", "3094", "3085", "3072"] });
        await ExpectHud(h => h.Gear?.Length == 1 && h.Cards.Length == 0, "shoe sale restores one recommendation");
        CheckPanels(true, 0, "desktop-strip-one");
        CloseOffer(32, Sample.Deck(2, false));
        Deliver(Sample.End() with { Report = Sample.End().Report! with { Source = "interrupted", Win = null } });
        if (panels.Any(p => p.Presented)) throw new InvalidDataException("residual overlay at game end");
        await Until("s.report?.augments?.source.includes('含画面推断') && document.querySelector('[data-native=review]')", "recap flags visual evidence");
        await Click("review");
        await Click("fix/32/1007");
        await Until("s.report.augments.ids.join()==='1336,2010,1007' && !document.querySelector('[data-native=review]') && s.report.teamKills===46", "post-match note does not alter scores");
        Deliver(Sample.Play());
        await Until("s.picks.join()==='1336,2010,1007' && !s.report && !document.querySelector('[data-native=review]')", "reconnect keeps correction from interrupted snapshot");
        Deliver(Sample.End());
        await Until("s.report?.augments?.ids.join()==='1336,2010,1007'", "next report preserves recovered picks");
        Deliver(Sample.End() with { Report = verified });
        await Until("s.report?.augments?.source==='结算持有' && s.report.augments.ids.join()==='1336,2010'", "verified data replaces inferred and corrected rows");
        Deliver(Sample.Draft());
        Deliver(Sample.Play());
        CloseOffer(40, rerolled);
        CloseOffer(41, Sample.Deck(1, false), 0);
        string[] box = ["12317", "1092", "1048"];
        CloseOffer(42, box, 0);
        await Until("s.picks.join()==='2010' && document.querySelector('[data-native=review]')?.innerText.includes('2 轮')", "visual conversion cannot clear confirmed choices");
        Deliver(new("cards", Cards: box, Offer: 43, Preview: true));
        Deliver(new("cards", Cards: [], Offer: 43, Preview: true));
        Deliver(new("chosen", Cards: box, Offer: 43, Slot: 0, Preview: true));
        await Until("s.picks.join()==='12317' && !document.querySelector('[data-native=review]')", "confirmed conversion drops stale offers");
        await ExpectHud(h => h.Picks.Contains("潘朵拉") && !h.Picks.Contains("推断") && !h.Why.Contains("双发快射"),
            "confirmed conversion removes old evidence and build effects");

        // A fresh synthetic roster and one item. The item order can stay the same
        // even though the recommendation now has an augment-specific explanation.
        Deliver(Sample.Draft());
        var onHit = Sample.Play() with { Hero = "10", Allies = ["10", .. Sample.Home.Skip(1)], Items = ["3153"] };
        Deliver(onHit);
        await ExpectHud(h => h.Hero == "凯尔" && h.Gear?.SequenceEqual(["3115", "2510"]) == true &&
            h.Why == "常用路线", "on-hit hero starts with the default build");
        CheckPanels(true, 0, "desktop-onhit-base");
        await Browser.ExecuteScriptAsync("""
            s.pool=['12'];s.own.push('3115');render();
            window.testEditor=document.querySelector('#filter');
            testEditor.focus();testEditor.value='保留输入';testEditor.setSelectionRange(2,2)
            """);
        Deliver(onHit with { Kind = "live", Gold = 1234 });
        await Until("s.gold===1234 && s.own.join()==='3153,3115' && s.pool.join()==='12' && testEditor===document.querySelector('#filter') && testEditor.value==='保留输入' && testEditor.selectionStart===2",
            "wallet keeps manual inventory, bench, editor and cursor");
        Deliver(onHit with { Kind = "live", Gold = 1235 });
        await Until("s.gold===1235 && s.own.length===2 && s.pool[0]==='12' && testEditor===document.querySelector('#filter')", "repeated passive gold does not redraw the editor");
        await Browser.ExecuteScriptAsync("delete window.testEditor;s.pool=[];s.own=['3153'];render()");
        // Use the native event path. The modal used to suppress normal redraws,
        // leaving an already completed answer visible across a card reroll.
        Deliver(new("cards", Cards: ["1047", "1336", "1328"], Offer: 49, Preview: true));
        await Until("s.offer.join()==='1047,1336,1328'", "new hand before modal");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-service=analysis]').click()");
        await Until("!!pop.querySelector('[data-service=send]')", "analyze a live hand");
        await Browser.ExecuteScriptAsync("pop.querySelector('[data-service=send]').click()");
        Deliver(new("cards", Cards: ["1047", "3004", "1328"], Offer: 50, Preview: true));
        await Until("pop.innerText.includes('已变化') && s.offer[1]==='3004'", "receiving new cards discards pending answer");
        await Task.Delay(450);
        await Until("!pop.querySelector('.analysis-note')", "late completion stays hidden after reroll");
        await Browser.ExecuteScriptAsync("pop.querySelector('[data-service=analysis]').click()");
        await Until("!!pop.querySelector('[data-service=send]')", "analyze the new hand");
        await Browser.ExecuteScriptAsync("pop.querySelector('[data-service=send]').click()");
        await Until("!!pop.querySelector('.analysis-note')", "answer visible before next reroll");
        string[] differentTitles = ["1047", "3004", "1322"];
        Deliver(new("cards", Cards: differentTitles, Offer: 51, Preview: true));
        await Until("s.offer[2]==='1322' && pop.innerText.includes('已变化') && !pop.querySelector('.analysis-note')",
            "live card reroll also replaces a completed answer");
        await Browser.ExecuteScriptAsync("pop.close()");
        await Until("!!document.querySelector('.cards [data-go=\"pick:1322\"]')", "new cards shown after closing Codex");
        await ExpectHud(h => h.Cards.Length == 3 && h.Cards[1].Title == "罪恶快感！" &&
            h.Cards[2].Title == "罪恶快感", "punctuation stays distinct in the card row");
        CheckPanels(false, 3, "card row replaces on-hit build");
        Deliver(new("cards", Cards: [], Offer: 51, Preview: true));
        Deliver(new("chosen", Cards: differentTitles, Offer: 51, Slot: 2, Preview: true, Visual: true));
        await ExpectHud(h => h.Hero == "凯尔" && h.Gear?.SequenceEqual(["3115", "2510"]) == true &&
            h.Why == "罪恶快感 · 攻击特效" && h.Picks.Contains("推断"), "unchanged gear order still updates the reason");
        await Until("s.picks.join()==='1322' && document.querySelector('.nextBuy em')?.innerText==='罪恶快感 · 攻击特效'",
            "matching hero, item and specific effect in the main window");
        CheckPanels(true, 0, "desktop-onhit-linked");
        Deliver(onHit with { Kind = "live", Items = ["3153", "3115"] });
        await ExpectHud(h => h.Gear?.FirstOrDefault() == "2510" && !h.Gear.Contains("3115") &&
            h.Why == "罪恶快感 · 攻击特效", "purchase advances the on-hit build");
        CheckPanels(true, 0, "desktop-onhit-purchased");

        // A public purchase, a later Tab observation and then an upgrade
        // should all affect the same six-slot build without opening the shop.
        Deliver(Sample.Draft());
        var packed = Sample.Play() with { Round = 60, Items = ["6676", "3085", "3094", "3153", "3072"],
            Boots = "3006", Opponents = [new Opponent("67", ["3075", "3143"])] };
        Deliver(packed);
        await ExpectHud(h => h.Sell == "3094" && h.Gear is ["3036"] &&
            h.Counter.Contains("荆棘之甲"), "enemy purchases change exchange without manual input");
        CheckPanels(true, 0, "desktop-swap-armor");
        Deliver(new("board", Round: 59, Preview: true, Board: [new(1, 0, ["1060"])]));
        await Until("s.board.length===0", "ignore prior-round icon result");
        Deliver(new("board", Round: 60, Preview: true, Board: [new(1, 0, ["1060"]), new(2, 1, ["1322", "1328"])]));
        await ExpectHud(h => h.Sell == "3094" && h.Gear is ["3033"] && h.Why.Contains("图标推断"),
            "visible opponent augment changes the same swap to anti-heal");
        CheckPanels(true, 0, "desktop-swap-healing");
        await Browser.ExecuteScriptAsync("document.querySelector('.nextBuy').click()");
        await Until("document.querySelector('.seen-marks')?.innerText.includes('同图 2 项') && document.querySelector('.swap')?.innerText.includes('凡性的提醒')", "show shared art without naming a single choice");
        await Shot("desktop-counter");
        await PreviewService(Until, "items", false, Shot);
        var net = hud!.TradeCost;
        if (net is null or <= 0) throw new InvalidDataException("net exchange price unavailable");
        await Browser.ExecuteScriptAsync("document.querySelector('.value-math summary').click()");
        await Until("document.querySelector('.value-math')?.open", "compare existing gear");
        Deliver(packed with { Kind = "live", Level = 18, Gold = net.Value - 1 });
        await ExpectHud(h => h.Gear is [] && h.Sell == "" && h.Keep.Contains("还差 1 金币"), "one gold short blocks suggested sale");
        await Until("s.level===18 && document.querySelector('.value-math')?.open && document.querySelector('.value-trade')?.innerText.includes('现有')", "live gold and level preserve comparison");
        await Shot("desktop-cost");
        Deliver(packed with { Kind = "live", Level = 18, Gold = net });
        await ExpectHud(h => h.Gear is ["3033"] && h.TradeCost == net, "buyable at the exact net price");
        await Until("document.querySelector('.value-math')?.open && document.querySelector('.swap')", "comparison still open at purchase threshold");
        Deliver(packed with { Kind = "live" });
        await Until("s.gold===null && s.level===null && document.querySelector('.seen-marks .chip')", "missing gold and level reset");
        await Browser.ExecuteScriptAsync("document.querySelector('.value-math summary').click()");
        await Browser.ExecuteScriptAsync("document.querySelector('.seen-marks .chip').click()");
        await ExpectHud(h => h.Gear is ["3036"], "correcting a visual hint removes its build weight");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=restoreMarks]').click()");
        await ExpectHud(h => h.Gear is ["3033"], "restore visual evidence");
        string[] situational = ["1084", "1336", "1047"];
        Deliver(new("cards", Cards: situational, Round: 60, Offer: 62, Preview: true));
        await ExpectHud(h => h.Cards.Length == 3 && h.Cards[0].Reason.Contains("荆棘之甲"), "the next hand also accounts for armor");
        Deliver(new("cards", Cards: [], Round: 60, Offer: 62, Preview: true));
        Deliver(new("chosen", Cards: situational, Round: 60, Offer: 62, Slot: 1, Preview: true));
        await ExpectHud(h => h.Gear is ["3031"] && h.Sell.Length > 0 && h.Why.Contains("无尽"), "a late personal upgrade takes priority");
        CheckPanels(true, 0, "desktop-swap-late");
        Deliver(packed with { Kind = "live", Items = ["6676", "3085", "3031", "3153", "3072"] });
        await ExpectHud(h => h.Gear is ["3033"] && h.Sell != "3031", "keep the new required item while countering");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\"tab:items\"]').click()");
        await Until("!!document.querySelector('.opponents')", "show opponents after a new card");
        await Browser.ExecuteScriptAsync("document.querySelector('[data-go=\"inspect:67\"]').click()");
        await Until("pop.open && !!document.querySelector('#scoutQuery')", "manual observation while connected");
        await Browser.ExecuteScriptAsync("scoutRows('饮血剑'); document.querySelector('[data-go=\"observe:67:items:3072\"]').click()");
        await Until("s.observations.some(x=>x.items.includes('3072'))", "supplement until automatic confirmation");
        Deliver(packed with { Kind = "live", Opponents = [new Opponent("67", ["3072"])] });
        await Until("s.observations.every(x=>!x.items.includes('3072'))", "automatic confirmation consumes the old manual note");
        Deliver(packed with { Kind = "live", Items = ["6676", "3085", "3031", "3153", "3033"], Opponents = [] });
        await ExpectHud(h => h.Sell.Length == 0 && h.Gear is [] && !h.Counter.Contains("荆棘之甲"), "enemy sale and completed counter leave a full bag alone");
        Deliver(Sample.Play() with { Round = 61 });
        await Until("s.board.length===0 && s.picks.length===0 && s.observations.length===0 && s.snapshots.length===0", "new match clears scouting and selection");
        await Click("exit");
        await Until("!s.picks.length && !s.report && document.querySelector('[data-native=preview]')", "demo review cannot leak");
        // The smoke window never starts a client monitor. These generated rows
        // exercise the non-demo branch without using a real account.
        Deliver(Sample.Play() with { Preview = false, Round = 61 });
        Deliver(Sample.End() with { Preview = false, Round = 61 });
        await Until("s.report?.teamKills===46 && s.anon && !s.demo", "automatic local recap");
        Deliver(Sample.Play() with { Preview = false, Round = 62 });
        await Until("!s.report && !s.picks.length && document.querySelector('[data-native=prior]')", "prior recap isolated from following game");
        await Click("prior");
        await Until("pop.open && !!pop.querySelector('[data-old-recap]') && pop.innerText.includes('金克丝（我）') && !pop.innerText.includes('Sample')", "prior report stays anonymous");
        await Browser.ExecuteScriptAsync("document.querySelector('#dropPrior').click()");
        await Until("!pop.open && !document.querySelector('[data-native=prior]') && !pop.querySelector('[data-old-recap]')", "forget prior recap");
        Deliver(Sample.End() with { Preview = false, Round = 62 });
        Deliver(Sample.Play() with { Preview = false, Round = 63 });
        await Until("document.querySelector('[data-native=prior]')", "only previous recap available");
        await Click("prior");
        await Until("pop.open && !!pop.querySelector('[data-old-recap]')", "view previous recap");
        Deliver(Sample.Play() with { Preview = false, Round = 64 });
        await Until("!pop.open && !document.querySelector('[data-native=prior]') && !pop.querySelector('[data-old-recap]')", "skipped recap cannot cross two rounds");
        if (externalRequests > 0 || rejected > 0) throw new InvalidDataException($"requests={externalRequests}, invalid={rejected}");
        Console.WriteLine("PASS zero external page requests, zero rejected messages");
        ExitCode = 0;
        Close();
    }
}

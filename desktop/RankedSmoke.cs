using System.Drawing.Imaging;

namespace HexParty;

internal sealed partial class MainWindow
{
    // All messages and controls belong to this offscreen WebView only.
    private async Task RankedSmoke(Func<string,string,Task> until, Func<string,Task> click,
        Func<string,Task> shot, Func<Func<Hud,bool>,string,Task> expect, string? directory)
    {
        async Task Go(string action) =>
            await Browser.ExecuteScriptAsync($"document.querySelector('[data-go=\"{action}\"]')?.click()");
        await Go("tab:ranked");
        await until("s.view==='ranked' && !RankPage.plan().role && !document.querySelector('.bpStar')", "empty personal defaults");
        await Go("bpExample");
        await Go("bpStar:54");
        await Go("bpStyle:damage");
        await Go("bpExample");
        await until("!RankPage.plan().role && RankPage.plan().style==='auto'", "ranked example is temporary");
        if (rankStore.Load().Stars.Length != 0) throw new InvalidDataException("sample persisted");
        await click("preview");
        await until("s.view==='team' && document.querySelector('[data-native=exit]')", "enter isolated desktop demo");
        await Go("tab:ranked");
        await Go("bpRole:middle");
        await Go("bpStyle:damage");
        await Go("bpStar:103");
        await Go("bpAdd:222");
        await until("document.querySelector('.bpTeam .bpChip') && RankPage.plan().picks.some(p=>p.favorite)", "demo rank inputs");
        await click("exit");
        await until("s.view==='ranked' && !RankPage.plan().role && !document.querySelector('.bpTeam .bpChip')", "desktop demo leaves manual draft alone");
        await Go("bpStyle:tank");
        await until("RankPage.plan().style==='tank'", "change a real preference after demo");
        await Go("tab:aug");
        if (rankStore.Load() is not { Role:"", Stars:[] }) throw new InvalidDataException("demo preferences leaked");
        await Go("tab:ranked");
        await Go("bpStyle:auto");
        await Go("tab:aug");
        var board = new RankDraft(420, "top", "ban", "", "516", ["222","61","117","64"], [],
            ["157","24","51","107"], ["89","238","111","67","126"], null, ["114","122","48"]);
        var update = new Update("draft", Status:"排位 · 禁用中", Round:701, Ranked:board);
        Deliver(update);
        await until("s.view==='ranked' && document.querySelector('.bpLanes .on')?.innerText==='上路'", "automatic position from solo queue");
        await expect(h => h.DraftTitle.Contains("建议禁用") && h.Draft is [{Id:"114"}, {Id:"122"}], "only legal ban suggestions");
        await until("document.querySelector('.bpBanPhase')?.innerText.includes('菲奥娜') && !document.querySelector('.bpStar')", "main ban phase matches HUD");
        await shot("ranked-ban");
        await Go("bpStyle:tank");
        await expect(h => h.DraftTitle.Contains("扛伤") && h.Draft!.Any(x=>x.Id=="48"), "play style affects bans");
        var previous = frame;
        var picks = board with { Phase="pick", Bannable=null };
        Deliver(update with { Ranked=picks, Status="排位 · 选人中" });
        await expect(h => h.Draft is [{ Id:"54" },_,_] && h.DraftTitle.Contains("选人建议"), "tank overlay against basic attacks");
        await Browser.ExecuteScriptAsync($"window.chrome.webview.postMessage({{type:'rankHud',payload:{{frame:{previous},tips:[]}}}})");
        await until("!document.querySelector('.bpBanPhase,.bpTips') && document.querySelector('.bpChoice h3')?.innerText==='墨菲特'", "pick stage has no stale ban tips");
        await shot("ranked-desktop");
        await PreviewService(until, "ranked", true, shot);
        if (hud?.Draft is not [{ Id:"54" },_,_]) throw new InvalidDataException("stale ban response");
        var area = new Rectangle(SystemInformation.VirtualScreen.Left - 4400,SystemInformation.VirtualScreen.Top - 3200,1920,1080);
        PresentPanels(area,hud);
        var panel = panels[OverlayArt.GearPanel];
        if (!area.Contains(panel.Bounds) || panel.ContainsFocus || !panel.Presented || panels.Count(p=>p.Presented) != 1 ||
            panel.Top < area.Top + 496 * 1080 / 720 || panel.Bounds.IntersectsWith(SystemInformation.VirtualScreen))
            throw new InvalidDataException("ranked panel position");
        if (!string.IsNullOrEmpty(directory))
        {
            using var tip = new Bitmap(panel.Width,panel.Height);
            panel.DrawToBitmap(tip,panel.ClientRectangle);
            tip.Save(Path.Combine(directory,"ranked-hud.png"),ImageFormat.Png);
        }
        await Go("bpStyle:damage");
        await expect(h => h.DraftTitle.Contains("输出") && h.Draft is [_,_,_] && h.Draft.All(t=>t.Id!="54"), "immediate ranked style refresh");
        await Go("bpStar:17");
        await until("document.querySelector('[data-go=\"bpStar:17\"]')?.getAttribute('aria-pressed')==='true'", "local favorite");
        await expect(h => h.Draft?[0].Id=="17" && rankStore.Load() is {Role:"",Style:"damage",Stars:["17"]}, "no automatic assignment persisted");
        Deliver(update with { Ranked=picks with {Role="middle", Queue=440, Pickable=["61","103","134","238"]}, Status="排位 · 选人中" });
        await expect(h => h.DraftTitle.Contains("中路") && h.Draft is [_,_] && h.Draft.All(t=>t.Id is "103" or "134"), "flex reassign plus owned, bans and locked filters");
        Deliver(update with { Ranked=picks with {Mine="103",Intent="",Phase="locked"} });
        await until("document.querySelector('.bpPrompt')?.innerText.includes('已锁定阿狸')", "locked rank clears suggestions");
        if (hud != null || panels.Any(p=>p.Presented)) throw new InvalidDataException("locked HUD stayed visible");
        Deliver(new("status", Status:"等待对局"));
        await until("!RankPage.plan().role && !document.querySelector('.bpTeam .bpChip')", "ranked ended, restore manual state");
        boardVision = new BoardVision(_ => { }, () => false);
        var inferred = picks with {Role="",Queue=0,Visual=true};
        var visual = update with { Round=702, Visual=true, Lease=boardVision.Revision, Ranked=inferred, Status="征召选人 · 画面推断" };
        Deliver(visual);
        await expect(h => h.DraftTitle.Contains("选择分路") && h.Draft is [], "no inferred user role");
        await Go("bpRole:top");
        await expect(h => h.DraftTitle.Contains("画面推断") && h.Draft?[0].Id=="17", "inferred draft respects explicit lane");
        Deliver(visual with { Ranked=inferred with { Bans=[..inferred.Bans,"17"] } });
        await expect(h => h.Draft is [_,_,_] && h.Draft.All(x=>x.Id!="17"), "uncorrected ban blocks a favorite");
        await Go("bpDrop:bans-17");
        await expect(h => h.Draft?[0].Id=="17", "incorrect ban dismissed for this strip");
        Deliver(visual with { Ranked=inferred with { Enemies=["17","157","24","51","107"] } });
        await expect(h => h.Draft is [_,_,_] && h.Draft.All(x=>x.Id!="17"), "raw observation blocks a favorite");
        await Go("bpDrop:enemies-17");
        await expect(h => h.Draft?[0].Id=="17", "manual visual correction immediately reaches HUD");
        await Go("bpGroup:enemies");
        await Go("bpAdd:36");
        await Go("bpDrop:enemies-36");
        await until("RankPage.corrections().enemies.join()==='17' && !RankPage.corrections().bans.length", "manual removal does not suppress future observations");
        await Go("bpDrop:enemies-157");
        await until("document.querySelectorAll('.bpTeam.enemies .bpChip').length===3", "correct a misread portrait");
        Deliver(visual with { Ranked=inferred with {Held=true}, Status="已切出客户端 · 识别暂停" });
        await until("document.querySelector('.hp-status').innerText.includes('已切出') && document.querySelectorAll('.bpTeam.enemies .bpChip').length===3", "brief focus loss keeps local corrections");
        if (hud != null) throw new InvalidDataException("held HUD");
        Deliver(visual);
        await expect(h => h.DraftTitle.Contains("画面推断"), "resume after foreground agreement");
        await click("observe");
        await until("!document.querySelector('.bpTeam .bpChip')", "disable foreground ranked fallback");
        Deliver(visual);
        if (draftView != null || hud != null) throw new InvalidDataException("stale visual rank");
        await click("observe");
        await until("document.querySelector('[data-native=observe]').getAttribute('aria-checked')==='true'", "restore recognition switch");
        boardVision = null;
        await Go("bpGroup:stars");
        await Go("bpReset");
        await Go("bpConfirm");
        await until("!RankPage.plan().role && RankPage.plan().style==='auto'", "reset local ranked profile");
        await Go("tab:aug");
    }
}

using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace HexParty;

internal sealed partial class MainWindow : Form
{
    private const string Home = "https://hexparty.invalid/";
    private readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(5, 13, 22) };
    private CoreWebView2 Browser => web.CoreWebView2;
    private readonly System.Windows.Forms.Timer ticker = new() { Interval = 95 };
    private readonly GlassPanel[] panels = Enumerable.Range(0, OverlayArt.PanelCount).Select(i => new GlassPanel(i)).ToArray();
    private readonly bool smoke;
    private readonly RankStore rankStore;
    private int frame, epoch;
    private long activeRound = -1, activeOffer, usedOffer = -1, gearResumeAt;
    private string[] lastOffer = [];
    private GameWindow? lastWindow;
    private bool ready, sample, reroll, overlay = true, paused, closing, hotkey = true;
    private bool autoRecord = true, observe = true;
    private BoardVision? boardVision;
    private CancellationTokenSource? lifetime;
    private Vision? vision;
    private Hud? hud;
    private Update? draftView;
    private string[] offered = [];
    private int externalRequests, rejected;
    public int ExitCode { get; private set; }
    private readonly HashSet<int> keys = [], tried = [], unavailable = [];

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint handle, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint handle, int id);

    public MainWindow(bool test)
    {
        smoke = test;
        rankStore = RankStore.Local(test);
        ExitCode = test ? 1 : 0;
        Text = "海克斯开黑局   ·   HexParty " + Application.ProductVersion;
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = test ? FormStartPosition.Manual : FormStartPosition.CenterScreen;
        MinimumSize = new Size(880, 630);
        ClientSize = new Size(1330, 860);
        var area = Screen.PrimaryScreen!.WorkingArea;
        Size = new(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        if (test)
        {
            Size = new(1366, 884);
            ShowInTaskbar = false;
            Location = new(SystemInformation.VirtualScreen.Left - 4400, -4400);
        }
        BackColor = web.DefaultBackgroundColor;
        Controls.Add(web);
        foreach (var panel in panels) panel.Init();
        ticker.Tick += (_, _) => DrawOverlay();
        Shown += async (_, _) => await Start();
    }

    protected override bool ShowWithoutActivation => smoke;
    private async Task Start()
    {
        try
        {
            var directory = smoke ? Path.Combine(Path.GetTempPath(), "HexParty-Tests", Guid.NewGuid().ToString("N")) :
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexParty", "View");
            var options = new CoreWebView2EnvironmentOptions(
                "--disable-background-networking --disable-sync --no-first-run --disable-breakpad --disk-cache-size=2097152");
            var env = await CoreWebView2Environment.CreateAsync(null, directory, options);
            if (closing) return;
            var control = env.CreateCoreWebView2ControllerOptions();
            control.IsInPrivateModeEnabled = true;
            await web.EnsureCoreWebView2Async(env, control);
            if (closing) return;
            web.AllowExternalDrop = false;
            double density = DeviceDpi / 96d;
            void Fit()
            {
                if (web.ClientSize.Width < 200 || web.ClientSize.Height < 200) return;
                var scale = Math.Min(web.ClientSize.Width / 1240d, web.ClientSize.Height / 780d);
                var target = Math.Clamp(scale / density, .66, 1);
                if (Math.Abs(web.ZoomFactor - target) > .025) web.ZoomFactor = target;
            }
            web.Resize += (_, _) => { if (!closing) Fit(); };
            async Task RefreshDensity()
            {
                if (closing) return;
                var value = await Browser.ExecuteScriptAsync("window.devicePixelRatio");
                if (!closing && double.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var ratio) && ratio > 0)
                {
                    density = ratio / web.ZoomFactor;
                    Fit();
                }
            }
            Browser.NavigationCompleted += async (_, _) => await RefreshDensity();
            DpiChanged += async (_, _) => await RefreshDensity();
            Fit();
            var settings = Browser.Settings;
            settings.AreDevToolsEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsWebMessageEnabled = true;
            settings.IsStatusBarEnabled = false;
            Browser.NavigationStarting += (_, e) => e.Cancel = e.Uri != Home || ready;
            Browser.NewWindowRequested += (_, e) => e.Handled = true;
            Browser.DownloadStarting += (_, e) => e.Cancel = true;
            Browser.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            Browser.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            Browser.WebResourceRequested += (_, e) =>
            {
                if (e.Request.Uri == Home && e.Request.Method == "GET" && e.ResourceContext == CoreWebView2WebResourceContext.Document)
                {
                    e.Response = env.CreateWebResourceResponse(Assets.Open("home.html"), 200, "OK",
                        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
                }
                else
                {
                    if (e.Request.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !e.Request.Uri.StartsWith(Home))
                        externalRequests++;
                    e.Response = env.CreateWebResourceResponse(Stream.Null, 403, "Forbidden", "Cache-Control: no-store");
                }
            };
            Browser.WebMessageReceived += OnWebMessage;
            Browser.Navigate(Home);
            if (smoke) await Smoke();
        }
        catch (Exception ex)
        {
            ExitCode = 1;
            if (smoke) Console.Error.WriteLine(ex);
            else if (!closing) MessageBox.Show(this,
                "无法加载本机页面。请确认系统已安装 Microsoft Edge WebView2 运行时，或打开随包的 HexParty.html 手动查询。",
                "海克斯开黑局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            if (!closing) Close();
        }
    }

    private void Post(object message)
    {
        if (!closing) Browser.PostWebMessageAsJson(JsonSerializer.Serialize(message, Assets.Json));
    }

    private void Settings() => Post(new { kind = "settings", paused, overlay, autoRecord, observe, hotkey, unavailable = unavailable.Order().ToArray() });

    private void Deliver(Update message)
    {
        if (closing || message.Preview != sample ||
            message.Kind == "report" && activeRound >= 0 && message.Round != activeRound) return;
        if (message.Kind == "draft" && message.Visual && !sample &&
            (!observe || boardVision?.Revision != message.Lease)) return;
        if (message.Kind == "board" && (message.Round != activeRound || message.Board == null ||
            !sample && message.Board.Length != 0 && (!observe || vision?.Active != true ||
                boardVision?.Revision != message.Lease))) return;
        if (message.Kind is "status" or "draft" or "report") activeRound = -1;
        if (message.Kind is "start" or "live") activeRound = message.Round;
        if (message.Kind is "cards" or "chosen" or "unconfirmed" or "vision" &&
            (message.Round != activeRound || !sample && (vision == null || message.Lease != vision.Revision ||
             !vision.Active && message.Cards is { Length: > 0 }))) return;
        if (message.Kind is "status" or "draft" or "report" or "start" or "live")
            draftView = message.Kind == "draft" ? message : null;
        if (message.Kind is "status" or "draft" or "report" or "start")
        {
            offered = lastOffer = [];
            usedOffer = -1;
            activeOffer = gearResumeAt = 0;
            hud = null;
            HidePanels();
        }
        if (message.Kind == "unconfirmed" && (!autoRecord || message.Offer != activeOffer ||
            usedOffer == message.Offer || message.Cards is not { Length: 3 or 4 } pending ||
            !pending.SequenceEqual(lastOffer) || offered.Length != 0)) return;
        if (message.Kind == "chosen")
        {
            if (message.Slot < 0 || message.Slot >= lastOffer.Length || message.Offer != activeOffer || usedOffer == message.Offer ||
                message.Cards is not { Length: 3 or 4 } chosen || !chosen.SequenceEqual(lastOffer)) return;
            usedOffer = message.Offer;
            lastOffer = offered = [];
            gearResumeAt = 0;
            hud = null;
            HidePanels();
        }
        if (message.Kind == "cards")
        {
            if (message.Offer < activeOffer || message.Cards is not { Length: 0 or 3 or 4 } cards) return;
            if (cards.Length > 0)
            {
                if (cards.Distinct().Count() != cards.Length || cards.Any(id => !Catalog.Cards.ContainsKey(id))) return;
                lastOffer = cards;
                activeOffer = message.Offer;
            }
            // A short OCR gap also happens while a single card is being rerolled.
            // Do not flash the previous build until the choice has settled.
            if (cards.Length == 0 && offered.Length > 0) gearResumeAt = Environment.TickCount64 + 520;
            offered = cards;
            if (hud != null) hud = hud with { Cards = [] };
            foreach (var panel in panels.Skip(1)) panel.Withdraw();
        }
        if (message.Kind != "vision") frame++;
        Post(message with { Frame = frame });
        if (message.Kind == "report" && !smoke && WindowState == FormWindowState.Minimized && WindowLocator.Foreground() == null)
            WindowState = FormWindowState.Normal;
    }

    private void StartMonitor()
    {
        if (smoke || sample || paused || closing || lifetime != null) return;
        var source = lifetime = new CancellationTokenSource();
        var token = source.Token;
        var generation = ++epoch;
        void Dispatch(Update u)
        {
            if (token.IsCancellationRequested || closing) return;
            try { BeginInvoke(() => { if (!closing && epoch == generation) Deliver(u); }); }
            catch (InvalidOperationException) { }
        }
        var scanner = vision = new Vision(Dispatch);
        scanner.SetRecording(autoRecord);
        var board = boardVision = new BoardVision(Dispatch, () => scanner.Active);
        board.Enable(observe);
        var monitor = new GameMonitor(Dispatch, scanner.SetActive, board);
        async Task Poll()
        {
            try
            {
                var tasks = new[] { Task.Run(() => scanner.Run(token)), Task.Run(() => monitor.Run(token)),
                    Task.Run(() => board.Run(token)) };
                await Task.WhenAny(tasks);
                if (!token.IsCancellationRequested) source.Cancel();
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception)
            {
                if (!closing && generation == epoch)
                {
                    StopMonitor();
                    Deliver(new("status", Status: "识别已停止，请暂停后重新开启"));
                }
            }
            finally
            {
                if (lifetime == source) lifetime = null;
                source.Dispose();
            }
        }
        _ = Poll();
        ticker.Start();
    }

    private void StopMonitor()
    {
        ++epoch;
        ticker.Stop();
        vision?.SetActive(false, -1);
        lifetime?.Cancel();
        vision = null;
        boardVision?.Enable(false);
        boardVision = null;
        lifetime = null;
        activeRound = -1;
        draftView = null;
        lastWindow = null;
        hud = null;
        offered = lastOffer = [];
        activeOffer = 0;
        usedOffer = -1;
        HidePanels();
        BindKeys(false, 0);
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != Home || closing) return;
        try
        {
            var text = e.WebMessageAsJson;
            if (text.Length > 4000000) return;
            using var json = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 10 });
            var node = json.RootElement;
            var payload = node.Prop("payload");
            switch (node.Str("type"))
            {
                case "ready" when !ready:
                    ready = true;
                    Post(new { kind = "rankPrefs", prefs = rankStore.Load() });
                    Settings();
                    StartData();
                    if (smoke) Deliver(new("status", Status: "等待对局 · 本机客户端未连接"));
                    StartMonitor();
                    break;
                case "analysisPreview" when ready && text.Length <= 12000:
                    PrepareAnalysis(payload); break;
                case "analysisSend" when ready:
                    _ = ConfirmAnalysis(payload.Metric("id") ?? -1); break;
                case "analysisCancel" when ready && payload.Metric("id") == briefId:
                    ForgetAnalysis(); break;
                case "checkData" when ready: _ = CheckData(true); break;
                case "toggleData" when ready && payload.ValueKind is JsonValueKind.True or JsonValueKind.False:
                    SetUpdates(payload.GetBoolean()); break;
                case "dataApplied" when ready:
                    _ = Applied(payload.Metric("revision") ?? -1, payload.Flag("ok") == true); break;
                case "rankSave" when ready && !sample:
                    if (!rankStore.Save(payload)) Post(new { kind = "rankSaveFailed" });
                    break;
                case "pause" when !sample:
                    paused = !paused;
                    if (paused) StopMonitor();
                    Settings();
                    if (!paused) StartMonitor();
                    break;
                case "toggle": Toggle(); break;
                case "observe" when !sample:
                    observe = !observe;
                    boardVision?.Enable(observe);
                    if (!observe && activeRound >= 0) Deliver(new("board", Round: activeRound, Board: []));
                    if (!observe && draftView?.Visual == true)
                        Deliver(new("status", Status: "已关闭选人和计分板画面识别"));
                    Settings();
                    break;
                case "record" when !sample:
                    autoRecord = !autoRecord;
                    vision?.SetRecording(autoRecord);
                    if (vision != null && activeRound >= 0)
                        Deliver(new("cards", Cards: [], Round: activeRound, Offer: activeOffer, Lease: vision.Revision));
                    Settings();
                    break;
                case "preview" when !sample:
                    StopMonitor();
                    sample = true;
                    reroll = false;
                    demoStage = 0;
                    demoTracker.Reset();
                    Post(new { kind = "demoStart" });
                    Deliver(Sample.Draft());
                    break;
                case "watch" when sample && !watching && activeRound < 0:
                    _ = WatchDemo();
                    break;
                case "play" when sample && !watching:
                    Deliver(Sample.Play());
                    _ = DemoHand(false);
                    break;
                case "reroll" when sample && !watching && offered.Length >= 3:
                    reroll = !reroll;
                    _ = DemoHand(reroll, true);
                    break;
                case "take" when sample && !watching && offered.Length >= 3 && payload.Metric("frame") == frame:
                    if (payload.Metric("slot") is int slot and >= 0 && slot < offered.Length) _ = DemoChoice(slot);
                    break;
                case "finish" when sample && !watching: demoRequest++; Deliver(Sample.End()); break;
                case "exit" when sample:
                    demoRequest++;
                    walkthrough++;
                    watching = false;
                    sample = false;
                    hud = null;
                    offered = [];
                    Post(new { kind = "demoExit" });
                    Settings();
                    StartMonitor();
                    break;
                case "rankHud" when payload.Metric("frame") == frame && draftView?.Ranked is { } ranked:
                    hud = ranked.Overlay(payload);
                    if (hud == null) HidePanels();
                    break;
                case "draftHud" when payload.Metric("frame") == frame && draftView is { Ranked: null }:
                    var options = draftView.Offers is { Length: > 0 } choices
                        ? choices : [draftView.Hero, ..draftView.Bench ?? []];
                    var lines = payload.Prop("tips").Deserialize<DraftLine[]>(Assets.Json);
                    if (lines is not { Length: >= 1 and <= 3 } ||
                        lines.Any(x => x == null || x.Id == null || !Catalog.Heroes.Contains(x.Id) ||
                            !options.Contains(x.Id) || x.Reason?.Length is not (> 0 and < 48)) ||
                        lines.Select(x => x.Id).Distinct().Count() != lines.Length) return;
                    hud = new(draftView.Hero, "", "", "", [], Draft: lines);
                    break;
                case "hud" when payload.Metric("frame") == frame && draftView == null:
                    var model = payload.Prop("hud").Deserialize<Hud>(Assets.Json);
                    if (model == null || !model.Valid()) return;
                    if (model.Cards.Length >= 3 && !model.Cards.Select(c => c.Title)
                        .SequenceEqual(offered.Select(id => Catalog.Cards[id]))) return;
                    hud = model;
                    if (sample && !watching)
                    {
                        static string PreviewImage(Hud source)
                        {
                            using var preview = OverlayArt.Preview(source);
                            using var bytes = new MemoryStream();
                            preview.Save(bytes, ImageFormat.Png);
                            return Convert.ToBase64String(bytes.ToArray());
                        }
                        var gear = PreviewImage(model with { Cards = [] });
                        var image = model.Cards.Length >= 3 ? PreviewImage(model) : "";
                        Post(new { kind = "previewImage", frame, image, gear });
                    }
                    break;
                case "save" when ready && payload.ValueKind == JsonValueKind.String:
                    Export(payload.GetString()!);
                    break;
                case "invalid": rejected++; break;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException or
            IOException or InvalidDataException or UnauthorizedAccessException or FormatException)
        {
            rejected++;
            if (smoke) Console.Error.WriteLine(ex);
        }
    }

    private int demoRequest, demoStage, walkthrough;
    private bool watching;
    private long demoTime;
    private bool demoRecognized;
    private readonly HandTracker demoTracker = new();

    private void DemoEvent(Update? change)
    {
        if (change != null) Deliver(change with { Preview = true });
    }

    private async Task DemoHand(bool redraw, bool clickedReroll = false)
    {
        var request = ++demoRequest;
        demoRecognized = false;
        if (clickedReroll)
        {
            DemoEvent(demoTracker.Button(true, Hit.Reroll, demoTime += 30));
            DemoEvent(demoTracker.Button(false, Hit.Reroll, demoTime += 50));
        }
        Post(new { kind = "vision", status = "正在自检本机文字识别…", preview = true });
        var expected = Sample.Deck(demoStage, redraw);
        bool passed;
        try
        {
            passed = await Task.Run(() =>
            {
                using var reader = new CardReader();
                var names = expected.Select(x => Catalog.Cards[x]).ToArray();
                for (int i = 0; i < 2; i++)
                    if (!SelfTest.Recognize(reader, SelfTest.DrawTitles(new(1920, 1080), names)).SequenceEqual(expected))
                        return false;
                return true;
            });
        }
        catch (Exception) { passed = false; }
        if (closing || !sample || request != demoRequest) return;
        demoRecognized = passed;
        demoTime += 1100;
        DemoEvent(demoTracker.Observe(new(expected, false), demoTime));
        DemoEvent(demoTracker.Observe(new(expected, false), demoTime += 95));
        DemoEvent(demoTracker.Button(false, Hit.Outside, demoTime += 10));
        Post(new { kind = "vision", status = passed ? "本机识别自检通过" : "识别自检未通过，正在使用预设示例", preview = true });
    }

    // The preview injects observations into the tracker, never into Windows or the game.
    private async Task DemoChoice(int slot)
    {
        var request = ++demoRequest;
        DemoEvent(demoTracker.Button(true, (Hit)slot, demoTime += 40));
        DemoEvent(demoTracker.Button(false, (Hit)slot, demoTime += 65));
        for (int n = 0; n < 3; n++)
        {
            if (n > 0) await Task.Delay(200);
            if (closing || !sample || request != demoRequest) return;
            DemoEvent(demoTracker.Observe(new([], true), demoTime += 200));
        }
        demoStage++;
        if (demoStage >= 4) return;
        await Task.Delay(650);
        if (closing || !sample || request != demoRequest) return;
        reroll = false;
        await DemoHand(false);
    }

    // A scripted, self-contained replay. Never drive Windows input or consult a live client.
    private async Task WatchDemo()
    {
        var run = ++walkthrough;
        watching = true;
        bool Valid() => !closing && sample && run == walkthrough;
        Task Hold() => Task.Delay(smoke ? 280 : 2450);
        void Label(string text) => Post(new { kind = "watch", status = text, preview = true });
        try
        {
            Label("阵容还缺持续输出，看看初选建议");
            Deliver(Sample.Draft() with { Hero = "", Bench = [], Offers = ["222", "45", "32"] });
            await Hold();
            if (!Valid()) return;
            Label("选了金克丝，和公共备选再比较一次");
            Deliver(Sample.Draft());
            await Hold();
            if (!Valid()) return;
            Label("先看三张黄金强化");
            Deliver(Sample.Play());
            await DemoHand(false);
            if (!Valid()) return;
            await Hold();
            if (!Valid()) return;
            Label("重掷中间一张，两侧保留");
            await DemoHand(true, true);
            if (!Valid()) return;
            await Hold();
            if (!Valid()) return;
            Label("选中无尽升级，下一轮看暴击联动");
            await DemoChoice(1);
            if (!Valid()) return;
            await Hold();
            if (!Valid()) return;
            Label("选中双发快射，买完无尽后看攻击特效");
            await DemoChoice(0);
            if (!Valid()) return;
            Deliver(Sample.Play() with { Kind = "live", Items = ["6676", "3031"] });
            await Hold();
            if (!Valid()) return;
            Label("两件成装已买，推荐随已选强化更新");
            Post(new { kind = "watchItems", preview = true });
            await Hold();
            if (!Valid()) return;
            Deliver(new("cards", Cards: [], Offer: activeOffer, Preview: true));
            var packed = Sample.Play() with { Kind = "live", Items = ["6676", "3031", "3153", "3085", "3072"],
                Boots = "3006", Opponents = [new("32", ["3075", "3143"])] };
            Label("六格已满，阿木木堆护甲，比较换装收益");
            Deliver(packed);
            await Hold();
            if (!Valid()) return;
            Label("又看见回复强化，换成同时提供重伤和穿透的装备");
            Deliver(new("board", Board: [new(1, 0, ["1060"]), new(2, 1, ["1322", "1328"])], Preview: true));
            await Hold();
            if (!Valid()) return;
            Label("重伤和穿透都已覆盖，保留现装");
            Deliver(packed with { Items = ["6676", "3031", "3153", "3085", "3033"] });
            await Hold();
            if (Valid()) Deliver(Sample.End());
        }
        catch (Exception ex)
        {
            if (smoke) Console.Error.WriteLine(ex);
            if (Valid()) Post(new { kind = "vision", status = "演示中断，请退出后重试", preview = true });
        }
        finally
        {
            if (Valid())
            {
                watching = false;
                Label("");
            }
        }
    }

    private byte[]? testPoster;
    private void Export(string url)
    {
        const string prefix = "data:image/png;base64,";
        if (!url.StartsWith(prefix, StringComparison.Ordinal)) return;
        var data = Convert.FromBase64String(url[prefix.Length..]);
        if (data.Length <= 8 || !data.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return;
        if (smoke) { testPoster = data; return; }
        using var dialog = new SaveFileDialog
        {
            Filter = "PNG 图片|*.png",
            DefaultExt = "png",
            FileName = sample ? "海克斯开黑局-示例.png" : "海克斯开黑局-战报.png",
            RestoreDirectory = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) File.WriteAllBytes(dialog.FileName, data);
    }

    private void Toggle()
    {
        overlay = !overlay;
        if (!overlay) HidePanels();
        Settings();
    }

    private void BindKeys(bool active, int count)
    {
        for (var i = 0; i <= 4; i++)
        {
            var wanted = active && i <= count;
            if (wanted == tried.Contains(i)) continue;
            if (!wanted)
            {
                tried.Remove(i);
                if (keys.Remove(i)) UnregisterHotKey(Handle, i + 1);
                continue;
            }
            tried.Add(i);
            var registered = RegisterHotKey(Handle, i + 1, 0x4006, (uint)(i == 0 ? 'H' : '0' + i));
            if (registered) keys.Add(i);
            bool changed;
            if (i == 0)
            {
                changed = hotkey != registered;
                hotkey = registered;
            }
            else changed = registered ? unavailable.Remove(i) : unavailable.Add(i);
            if (changed && !closing) Settings();
        }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312 && (vision?.Active == true && WindowLocator.Foreground() != null ||
            draftView != null && WindowLocator.Client() != null))
        {
            var id = m.WParam.ToInt32() - 1;
            if (id == 0) Toggle();
            if (id >= 1 && id <= offered.Length && hud?.Cards.Length == offered.Length)
            {
                usedOffer = activeOffer;
                Post(new { kind = "remember", index = id - 1, round = activeRound, offer = activeOffer });
                offered = lastOffer = [];
                hud = hud with { Cards = [] };
            }
            return;
        }
        base.WndProc(ref m);
    }

    private void HidePanels()
    {
        foreach (var panel in panels) panel.Withdraw();
    }

    private bool PanelReady(Size size, int i, Hud model)
    {
        if (model.Draft != null) return i == OverlayArt.GearPanel;
        if (i == OverlayArt.GearPanel && (offered.Length != 0 || Environment.TickCount64 < gearResumeAt)) return false;
        return OverlayArt.CanShow(size, i, model.Cards.Length, model.Gear?.Length ?? 0);
    }

    private void DrawOverlay()
    {
        var front = vision?.Active == true ? WindowLocator.Foreground() :
            draftView != null && hud?.Draft != null ? WindowLocator.Client() : null;
        if (lastWindow != front)
        {
            if (lastWindow != null)
            {
                vision?.ForgetHand();
                if (offered.Length != 0 && activeRound >= 0)
                    Deliver(new("cards", Cards: [], Round: activeRound, Lease: vision?.Revision ?? 0, Offer: activeOffer));
            }
            lastWindow = front;
        }
        BindKeys(front != null, overlay ? hud?.Cards.Length ?? 0 : 0);
        if (front == null || !overlay || hud == null)
        {
            HidePanels();
            return;
        }
        PresentPanels(front.Value.Area, hud);
    }

    private void PresentPanels(Rectangle area, Hud model)
    {
        for (var i = 0; i < panels.Length; i++)
        {
            if (PanelReady(area.Size, i, model)) panels[i].Present(area, model);
            else panels[i].Withdraw();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        closing = true;
        ForgetAnalysis();
        StopData();
        StopMonitor();
        ticker.Dispose();
        foreach (var panel in panels) panel.Dispose();
        web.Dispose();
        base.OnFormClosed(e);
    }
}

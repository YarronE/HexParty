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
    private readonly GlassPanel[] panels = Enumerable.Range(0, 4).Select(i => new GlassPanel(i)).ToArray();
    private readonly bool smoke;
    private int frame, epoch;
    private long activeRound = -1;
    private GameWindow? lastWindow;
    private bool ready, sample, reroll, overlay = true, paused, closing, hotkey = true;
    private CancellationTokenSource? lifetime;
    private Vision? vision;
    private Hud? hud;
    private string[] offered = [];
    private int externalRequests, rejected;
    public int ExitCode { get; private set; }
    private readonly HashSet<int> keys = [], tried = [], unavailable = [];

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint handle, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint handle, int id);

    public MainWindow(bool test)
    {
        smoke = test;
        ExitCode = test ? 1 : 0;
        Text = "海克斯开黑局   ·   HexParty";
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

    private void Settings() => Post(new { kind = "settings", paused, overlay, hotkey, unavailable = unavailable.Order().ToArray() });

    private void Deliver(Update message)
    {
        if (closing || message.Preview != sample) return;
        if (message.Kind is "status" or "draft" or "report") activeRound = -1;
        if (message.Kind is "start" or "live") activeRound = message.Round;
        if (message.Kind == "cards" && !sample && message.Round != activeRound) return;
        if (message.Kind is "status" or "draft" or "report" or "start")
        {
            offered = [];
            hud = null;
            HidePanels();
        }
        if (message.Kind == "cards")
        {
            offered = message.Cards ?? [];
            if (hud != null) hud = hud with { Cards = [] };
            foreach (var panel in panels.Skip(1)) panel.Hide();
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
        var monitor = new GameMonitor(Dispatch, scanner.SetActive);
        async Task Poll()
        {
            try
            {
                var tasks = new[] { Task.Run(() => scanner.Run(token)), Task.Run(() => monitor.Run(token)) };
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
        lifetime = null;
        activeRound = -1;
        lastWindow = null;
        hud = null;
        offered = [];
        HidePanels();
        BindKeys(false, false);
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
                    Settings();
                    if (smoke) Deliver(new("status", Status: "等待对局 · 本机客户端未连接"));
                    StartMonitor();
                    break;
                case "pause" when !sample:
                    paused = !paused;
                    if (paused) StopMonitor();
                    Settings();
                    if (!paused) StartMonitor();
                    break;
                case "toggle": Toggle(); break;
                case "preview" when !sample:
                    StopMonitor();
                    sample = true;
                    reroll = false;
                    Post(new { kind = "demoStart" });
                    Deliver(Sample.Draft());
                    break;
                case "play" when sample:
                    Deliver(Sample.Play());
                    _ = DemoHand(false);
                    break;
                case "reroll" when sample:
                    reroll = !reroll;
                    _ = DemoHand(reroll);
                    break;
                case "finish" when sample: demoRequest++; Deliver(Sample.End()); break;
                case "exit" when sample:
                    demoRequest++;
                    sample = false;
                    hud = null;
                    offered = [];
                    Post(new { kind = "demoExit" });
                    Settings();
                    StartMonitor();
                    break;
                case "hud" when payload.Metric("frame") == frame:
                    var model = payload.Prop("hud").Deserialize<Hud>(Assets.Json);
                    if (model == null || !model.Valid()) return;
                    if (model.Cards.Length == 3 && !model.Cards.Select(c => c.Title)
                        .SequenceEqual(offered.Select(id => Catalog.Cards[id]))) return;
                    hud = model;
                    if (sample && model.Cards.Length == 3)
                    {
                        using var preview = OverlayArt.Preview(model);
                        using var bytes = new MemoryStream();
                        preview.Save(bytes, ImageFormat.Png);
                        Post(new { kind = "previewImage", frame, image = Convert.ToBase64String(bytes.ToArray()) });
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
            if (smoke) Console.Error.WriteLine(ex.GetType().Name);
        }
    }

    private int demoRequest;
    private bool demoRecognized;

    private async Task DemoHand(bool redraw)
    {
        var request = ++demoRequest;
        demoRecognized = false;
        Deliver(new("cards", Cards: [], Preview: true));
        Post(new { kind = "vision", status = "正在自检本机文字识别…", preview = true });
        var expected = Sample.Cards(redraw);
        bool passed;
        try
        {
            passed = await Task.Run(() =>
            {
                using var reader = new CardReader();
                var names = expected.Select(x => Catalog.Cards[x]).ToArray();
                var stable = new StableCards();
                string[] confirmed = [];
                for (int i = 0; i < 2; i++)
                    confirmed = stable.Check(SelfTest.Recognize(reader, SelfTest.DrawTitles(new(1920, 1080), names)));
                return confirmed.SequenceEqual(expected);
            });
        }
        catch (Exception) { passed = false; }
        if (closing || !sample || request != demoRequest) return;
        demoRecognized = passed;
        Deliver(new("cards", Cards: expected, Preview: true));
        Post(new { kind = "vision", status = passed ? "本机识别自检通过" : "识别自检未通过，正在使用预设示例", preview = true });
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

    private void BindKeys(bool active, bool cards)
    {
        for (var i = 0; i <= 3; i++)
        {
            var wanted = active && (i == 0 || cards);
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
        if (m.Msg == 0x312 && vision?.Active == true && WindowLocator.Foreground() != null)
        {
            var id = m.WParam.ToInt32() - 1;
            if (id == 0) Toggle();
            if (id is >= 1 and <= 3 && offered.Length == 3 && hud?.Cards.Length == 3)
            {
                Post(new { kind = "remember", index = id - 1 });
                offered = [];
                hud = hud with { Cards = [] };
            }
            return;
        }
        base.WndProc(ref m);
    }

    private void HidePanels()
    {
        foreach (var panel in panels) if (panel.Visible) panel.Hide();
    }

    private void DrawOverlay()
    {
        var front = vision?.Active == true ? WindowLocator.Foreground() : null;
        if (lastWindow != front)
        {
            if (lastWindow != null)
            {
                vision?.ForgetHand();
                if (offered.Length != 0 && activeRound >= 0)
                    Deliver(new("cards", Cards: [], Round: activeRound));
            }
            lastWindow = front;
        }
        BindKeys(front != null, overlay && hud?.Cards.Length == 3);
        if (front == null || !overlay || hud == null)
        {
            HidePanels();
            return;
        }
        for (var i = 0; i < panels.Length; i++)
        {
            if (i == 0 || hud.Cards.Length == 3) panels[i].Present(front.Value.Area, hud);
            else if (panels[i].Visible) panels[i].Hide();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        closing = true;
        StopMonitor();
        ticker.Dispose();
        foreach (var panel in panels) panel.Dispose();
        web.Dispose();
        base.OnFormClosed(e);
    }
}

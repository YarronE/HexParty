namespace HexParty;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.FirstOrDefault() is "--self-test" or "--smoke-test" && Console.IsOutputRedirected)
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        if (args.FirstOrDefault() == "--self-test") return SelfTest.Run(args);
        var smoke = args.FirstOrDefault() == "--smoke-test";
        using var singleton = new Mutex(true, smoke ? null : @"Local\HexParty.Desktop", out var first);
        if (!first)
        {
            MessageBox.Show("助手已经在运行。要切换版本，请先保存需要的战报，关闭原来的助手，再打开新版。",
                "海克斯开黑局 · HexParty", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        using var app = new MainWindow(smoke);
        Application.Run(app);
        return app.ExitCode;
    }
}

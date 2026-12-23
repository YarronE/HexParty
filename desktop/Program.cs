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
        if (!first) return 0;
        using var app = new MainWindow(smoke);
        Application.Run(app);
        return app.ExitCode;
    }
}

using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace HexParty;

// Find the signed native CLI, including the one bundled with Codex for Windows.
// A file named codex.cmd in the workspace or the current directory is never executed.
internal static class CodexInstall
{
    private const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackagesByPackageFamily(string family, ref uint count, [Out] nint[]? names, ref uint size, nint buffer);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackagePathByFullName(string fullName, ref uint length, StringBuilder? path);

    private static IEnumerable<string> Packaged()
    {
        uint count = 0, size = 0;
        if (GetPackagesByPackageFamily(Family, ref count, null, ref size, 0) != 122 ||
            count is 0 or > 128 || size is 0 or > 65536) yield break;
        var pointers = new nint[count];
        var buffer = Marshal.AllocHGlobal((int)size * 2);
        try
        {
            if (GetPackagesByPackageFamily(Family, ref count, pointers, ref size, buffer) != 0) yield break;
            foreach (var ptr in pointers)
            {
                if (ptr == 0 || Marshal.PtrToStringUni(ptr) is not string name) continue;
                uint n = 0;
                if (GetPackagePathByFullName(name, ref n, null) != 122 || n is 0 or > 32768) continue;
                var folder = new StringBuilder((int)n);
                if (GetPackagePathByFullName(name, ref n, folder) == 0)
                    yield return Path.Combine(folder.ToString(), "app", "resources", "codex.exe");
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SignatureFile
    {
        internal uint Size;
        internal nint Path, File, Subject;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Trust
    {
        internal uint Size;
        internal nint Policy, Client;
        internal uint UI, Revoke, Choice;
        internal nint Info;
        internal uint State;
        internal nint Data, Url;
        internal uint Flags, Context;
        internal nint Settings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(nint hwnd, ref Guid action, ref Trust data);

    internal static bool Official(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetFileName(path), "codex.exe", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path)) return false;
        // Authenticode verification with no dialogs or network retrieval.
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        var file = new SignatureFile { Size = (uint)Marshal.SizeOf<SignatureFile>(), Path = Marshal.StringToCoTaskMemUni(path) };
        var trust = new Trust { Size = (uint)Marshal.SizeOf<Trust>(), UI = 2, Choice = 1,
            Info = Marshal.AllocHGlobal((int)file.Size), Flags = 0x1000 };
        try
        {
            Marshal.StructureToPtr(file, trust.Info, false);
            if (WinVerifyTrust(-1, ref action, ref trust) != 0) return false;
            // .NET's certificate loader reads DER/PEM certificates, not signed PE files.
            // Use the signed-file extractor only for the already verified PE.
#pragma warning disable SYSLIB0057
            using var cert = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            using var signer = X509CertificateLoader.LoadCertificate(cert.GetRawCertData());
            return signer.GetNameInfo(X509NameType.SimpleName, false) is "OpenAI OpCo, LLC" or "OpenAI, L.L.C." or "OpenAI, Inc.";
        }
        catch (Exception) { return false; }
        finally
        {
            Marshal.FreeHGlobal(trust.Info);
            Marshal.FreeCoTaskMem(file.Path);
        }
    }

    internal static string? Find()
    {
        var files = new List<string>();
        try { files.AddRange(Packaged()); } catch (Exception) { }
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var npm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "npm", "node_modules", "@openai", "codex");
        foreach (var folder in new[] { npm, Path.Combine(npm, "node_modules", "@openai", "codex-win32-x64") })
            files.Add(Path.Combine(folder, "vendor", "x86_64-pc-windows-msvc", "codex", "codex.exe"));
        files.Add(Path.Combine(user, ".local", "bin", "codex.exe"));
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var folder = dir.Trim().Trim('"');
            if (Path.IsPathFullyQualified(folder) && !folder.StartsWith(@"\\", StringComparison.Ordinal))
                files.Add(Path.Combine(folder, "codex.exe"));
        }
        return files.Distinct(StringComparer.OrdinalIgnoreCase).FirstOrDefault(Official);
    }
}

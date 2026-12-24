using System.Diagnostics;

namespace LauncherApp.UiTests;

/// <summary>
/// Um Wallpaper Engine de mentira que se comporta como o de verdade: é um programa de janela, responde no console de quem o
/// chamou e, sem a janela da bandeja de outro já aberto, fica aberto ele mesmo.
/// </summary>
internal sealed class FakeWallpaperEngine : IDisposable
{
    private const string Source = """
        using System;
        using System.IO;
        using System.Runtime.InteropServices;
        using System.Text;
        static class Program
        {
            delegate IntPtr WndProc(IntPtr w, uint m, IntPtr a, IntPtr b);
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            struct WNDCLASS { public uint style; public WndProc proc; public int c, w; public IntPtr instance, icon, cursor, back; public string menu, name; }
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WNDCLASS c);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint ex, string c, string t, uint s, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProcW(IntPtr w, uint m, IntPtr a, IntPtr b);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowW(string c, string t);
            [DllImport("user32.dll")] static extern int GetMessageW(byte[] m, IntPtr w, uint a, uint b);
            [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(byte[] m);
            [DllImport("kernel32.dll")] static extern bool AttachConsole(int id);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFileW(string n, uint a, uint s, IntPtr x, uint c, uint f, IntPtr t);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool WriteConsoleW(IntPtr h, string t, int n, out int w, IntPtr r);
            static WndProc keep = DefWindowProcW;

            static void Main(string[] args)
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                File.AppendAllText(Path.Combine(dir, "chamadas.txt"), "[" + string.Join(" ", args) + "]\r\n");
                if (args.Length > 0 && FindWindowW("WPETrayWindow", null) != IntPtr.Zero)
                {
                    if (args[1] == "getWallpaper" && AttachConsole(-1))
                    {
                        int written;
                        string answer = File.ReadAllText(Path.Combine(dir, "atual.txt")) + "\r\n";
                        WriteConsoleW(CreateFileW("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero), answer, answer.Length, out written, IntPtr.Zero);
                    }
                    return;
                }
                if (args.Length > 0) File.WriteAllText(Path.Combine(dir, "segunda.txt"), "");
                if (File.Exists(Path.Combine(dir, "abrindo.txt"))) System.Threading.Thread.Sleep(-1);
                WNDCLASS c = new WNDCLASS(); c.proc = keep; c.name = "WPETrayWindow";
                RegisterClassW(ref c);
                CreateWindowExW(0, "WPETrayWindow", "", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                byte[] m = new byte[64];
                while (GetMessageW(m, IntPtr.Zero, 0, 0) > 0) DispatchMessageW(m);
            }
        }
        """;

    private readonly string _dir;
    private Process? _open;

    public FakeWallpaperEngine(string dir)
    {
        _dir = Directory.CreateDirectory(dir).FullName;
        var source = Path.Combine(_dir, "fonte.cs");
        File.WriteAllText(source, Source);
        var csc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        using var compiler = Process.Start(new ProcessStartInfo(csc, $"/nologo /target:winexe \"/out:{Path.Combine(_dir, "wallpaper64.exe")}\" \"{source}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        var output = compiler.StandardOutput.ReadToEnd();
        compiler.WaitForExit();
        Assert.True(compiler.ExitCode == 0, output);
    }

    /// <summary>Alguém o chamou sem haver outro aberto, e ele abriu de novo.</summary>
    public bool OpenedAgain => File.Exists(Path.Combine(_dir, "segunda.txt"));

    /// <summary>Quantas vezes foi aberto ou chamado.</summary>
    public int Calls => File.Exists(Path.Combine(_dir, "chamadas.txt")) ? File.ReadAllLines(Path.Combine(_dir, "chamadas.txt")).Length : 0;

    public void Show(string file) => File.WriteAllText(Path.Combine(_dir, "atual.txt"), file);

    /// <param name="stillOpening">O processo existe, mas ainda não tem a janela da bandeja.</param>
    public void Open(bool stillOpening = false)
    {
        var flag = Path.Combine(_dir, "abrindo.txt");
        if (stillOpening)
        {
            File.WriteAllText(flag, "");
        }
        else
        {
            File.Delete(flag);
        }

        var before = Calls;
        _open = Process.Start(new ProcessStartInfo(Path.Combine(_dir, "wallpaper64.exe")) { UseShellExecute = false })!;
        for (var i = 0; i < 100 && Calls == before; i++)
        {
            Thread.Sleep(100);
        }

        Thread.Sleep(500); // a janela vem logo depois
    }

    public void Close()
    {
        _open?.Kill();
        _open?.WaitForExit(5000);
        _open?.Dispose();
        _open = null;
    }

    public void Dispose() => Close();
}

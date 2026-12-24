using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.Core.Actions;

/// <summary>O que o Windows deve executar: um arquivo com argumentos, ou um link (steam://, shell:...).</summary>
/// <param name="WorkingDirectory">Pasta de trabalho do programa; null para links e quando não dá para saber.</param>
public sealed record ProcessCommand(string FileName, string Arguments = "", bool UseShell = true, bool Elevate = false, string? WorkingDirectory = null);

/// <summary>
/// Decide como executar cada ação de um item, sem executar nada. A execução fica no app,
/// e estas regras ficam testáveis.
/// </summary>
public static partial class LaunchPlan
{
    /// <param name="elevate">Executar como administrador. Não vale para links (steam://...), que o launcher abre.</param>
    public static ProcessCommand? Open(AppEntry entry, string? launchArgs = null, bool elevate = false)
    {
        if (!string.IsNullOrWhiteSpace(entry.LaunchUri) && IsUri(entry.LaunchUri))
        {
            return new ProcessCommand(SteamLink(entry, launchArgs) ?? entry.LaunchUri);
        }

        if (!string.IsNullOrWhiteSpace(entry.LaunchUri))
        {
            // GOG e Riot gravam a linha de comando completa ("C:\jogo.exe" -arg).
            var (file, args) = SplitCommandLine(entry.LaunchUri);
            return new ProcessCommand(file, Join(args, launchArgs), Elevate: elevate, WorkingDirectory: WorkingDirectory(entry, file));
        }

        return string.IsNullOrWhiteSpace(entry.ExePath)
            ? null
            : new ProcessCommand(entry.ExePath, launchArgs?.Trim() ?? "", Elevate: elevate, WorkingDirectory: WorkingDirectory(entry, entry.ExePath));
    }

    /// <summary>Se dá para abrir com argumentos: um arquivo, ou um jogo da Steam.</summary>
    public static bool CanTakeArguments(AppEntry entry) => CanElevate(entry) || SteamLink(entry, "-") is not null;

    /// <summary>
    /// O link com que a Steam abre o jogo com argumentos, steam://run/id//argumentos/. Ela pede uma confirmação antes, então
    /// sem argumentos fica o link comum. Null quando não é um jogo da Steam: os atalhos que o usuário criou nela têm um
    /// número maior, que esse link não aceita.
    /// </summary>
    private static string? SteamLink(AppEntry entry, string? launchArgs)
    {
        const string Common = "steam://rungameid/";
        return entry.Source == AppSource.Steam && !string.IsNullOrWhiteSpace(launchArgs)
            && entry.LaunchUri is { } uri && uri.StartsWith(Common, StringComparison.OrdinalIgnoreCase)
            && uint.TryParse(uri.AsSpan(Common.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)
                ? $"steam://run/{id}//{Uri.EscapeDataString(launchArgs.Trim())}/"
                : null;
    }

    /// <summary>Se a opção "executar como administrador" faz sentido (abre um arquivo, não um link).</summary>
    public static bool CanElevate(AppEntry entry) => Open(entry) is { } command && !IsUri(command.FileName);

    /// <summary>Abre o Explorer na pasta, com o executável selecionado quando ele é conhecido.</summary>
    public static ProcessCommand? OpenFolder(AppEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.ExePath))
        {
            return new ProcessCommand("explorer.exe", $"/select,\"{Backslashes(entry.ExePath)}\"", UseShell: false);
        }

        return string.IsNullOrWhiteSpace(entry.InstallPath) ? null : new ProcessCommand("explorer.exe", $"\"{Backslashes(entry.InstallPath).TrimEnd('\\')}\"", UseShell: false);
    }

    public static ProcessCommand? OpenInOrigin(AppEntry entry) =>
        string.IsNullOrWhiteSpace(entry.OriginUri) ? null : new ProcessCommand(entry.OriginUri);

    /// <summary>
    /// Comando de desinstalação. Microsoft Store ("appx:") não tem comando: o app chama a API de pacotes.
    /// </summary>
    public static ProcessCommand? Uninstall(AppEntry entry)
    {
        var raw = entry.UninstallCommand?.Trim();
        if (string.IsNullOrEmpty(raw) || raw.StartsWith("appx:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (IsUri(raw))
        {
            return new ProcessCommand(raw);
        }

        var (file, args) = SplitCommandLine(raw);

        // Muitos instaladores MSI gravam "/I{GUID}" (reparar). Para desinstalar é "/X{GUID}".
        if (PathText.FileName(file).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || file.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            args = System.Text.RegularExpressions.Regex.Replace(args, @"(?i)(^|\s)/I(\s*\{)", "$1/X$2");
        }

        // Sem pasta de trabalho: um desinstalador aberto dentro da pasta do programa impediria o Windows de apagá-la.
        return new ProcessCommand(file, args, UseShell: true);
    }

    /// <summary>Separa "C:\Program Files\x\unins000.exe" /SILENT em arquivo e argumentos, com ou sem aspas.</summary>
    public static (string File, string Args) SplitCommandLine(string commandLine)
    {
        var text = commandLine.Trim();
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            return end > 0 ? (text[1..end], text[(end + 1)..].Trim()) : (text.Trim('"'), "");
        }

        // Sem aspas: procura o primeiro ".exe" para aceitar espaços no caminho.
        var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe > 0 && (exe + 4 == text.Length || text[exe + 4] == ' '))
        {
            return (text[..(exe + 4)], text[(exe + 4)..].Trim());
        }

        var space = text.IndexOf(' ');
        return space > 0 ? (text[..space], text[(space + 1)..].Trim()) : (text, "");
    }

    /// <summary>Rótulo da origem para o botão "Abrir no ...". Null quando não há launcher.</summary>
    public static AppSource? OriginLauncher(AppEntry entry) =>
        string.IsNullOrWhiteSpace(entry.OriginUri) ? null : entry.Source;

    /// <summary>
    /// A pasta que o atalho pedia ou, sem ela, a do próprio arquivo. Sem isso o Windows usa a pasta do LauncherAPP, e
    /// programas que leem arquivos ao lado do .exe não os encontram. Um .lnk ou .url já diz a sua.
    /// </summary>
    private static string? WorkingDirectory(AppEntry entry, string file)
    {
        if (!string.IsNullOrWhiteSpace(entry.WorkingDirectory))
        {
            return entry.WorkingDirectory.Trim();
        }

        var isLink = file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".url", StringComparison.OrdinalIgnoreCase);
        if (isLink || PathText.Directory(file) is not { } dir)
        {
            return null;
        }

        return dir.EndsWith(':') ? dir + "\\" : dir; // "D:" sozinho é a pasta atual do disco, não a raiz
    }

    /// <summary>A Epic e a Riot gravam caminhos com "/", e o Explorer só entende "\".</summary>
    private static string Backslashes(string path) => path.Replace('/', '\\');

    /// <summary>Só quando o texto começa pelo link: a Ubisoft grava "C:\upc.exe" uplay://uninstall/635, que é um programa com argumento.</summary>
    private static bool IsUri(string text) =>
        LinkStart().IsMatch(text) || text.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("ms-windows-store:", StringComparison.OrdinalIgnoreCase);

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*[a-z][a-z0-9+.\-]+://", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex LinkStart();

    private static string Join(string a, string? b) =>
        string.IsNullOrWhiteSpace(b) ? a : string.IsNullOrWhiteSpace(a) ? b.Trim() : a + " " + b.Trim();
}

using System.Text.RegularExpressions;
using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.Detection.StartMenu;

/// <summary>O que um atalho .lnk guarda, já resolvido.</summary>
/// <param name="IconPath">Arquivo do ícone, quando não é o do próprio programa.</param>
public sealed record ShortcutInfo(string? Target, string? Arguments = null, string? WorkingDirectory = null, string? IconPath = null);

/// <summary>Regras para transformar um atalho (.lnk) do Menu Iniciar em item da biblioteca.</summary>
public static partial class ShortcutMapper
{
    /// <param name="shortcutName">Nome do arquivo .lnk sem extensão.</param>
    /// <param name="windowsDir">Pasta do Windows (C:\Windows), cujos programas não entram.</param>
    public static AppEntry? Map(string shortcutName, ShortcutInfo shortcut, string? windowsDir)
    {
        var target = PathText.Normalize(shortcut.Target);
        if (target is null || !target.EndsWith(".exe", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(shortcutName))
        {
            return null;
        }

        if (PathText.Normalize(windowsDir) is { } win && PathText.IsSameOrInside(target, win))
        {
            return null;
        }

        if (NoiseName().IsMatch(shortcutName) || NoiseName().IsMatch(PathText.FileName(target)))
        {
            return null;
        }

        var exe = shortcut.Target!.Trim().Trim('"');
        var arguments = string.IsNullOrWhiteSpace(shortcut.Arguments) ? null : shortcut.Arguments.Trim();
        var entry = new AppEntry
        {
            Source = AppSource.StartMenu,
            SourceId = target,
            Name = shortcutName.Trim(),
            Kind = AppKind.App,
            LaunchUri = arguments is null ? null : $"\"{exe}\" {arguments}",
            WorkingDirectory = string.IsNullOrWhiteSpace(shortcut.WorkingDirectory) ? null : shortcut.WorkingDirectory.Trim(),
            IconSource = string.IsNullOrWhiteSpace(shortcut.IconPath) ? exe : shortcut.IconPath,
        };

        // Um app dentro de outro (site instalado pelo Chrome, app do Overwolf): o programa e a pasta são do outro, e o que
        // distingue um do outro são os argumentos.
        return arguments is not null && HostedApp().IsMatch(arguments)
            ? entry with { SourceId = AppKeys.ManualId(target, arguments) }
            : entry with { InstallPath = PathText.Directory(exe), ExePath = exe };
    }

    [GeneratedRegex(@"(^|\s)(--app-id=|--app=|-launchapp\s)", RegexOptions.IgnoreCase)]
    private static partial Regex HostedApp();

    [GeneratedRegex(@"(uninstall|unins\d*|desinstal|remove|readme|leia-me|help|ajuda|manual|documentation|website|site oficial|release notes|license|licen[cç]a|support|suporte|(error|crash) ?report)", RegexOptions.IgnoreCase)]
    private static partial Regex NoiseName();
}

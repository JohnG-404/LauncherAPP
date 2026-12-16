using System.Text.RegularExpressions;
using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.Detection.StartMenu;

/// <summary>Regras para transformar um atalho (.lnk) do Menu Iniciar em item da biblioteca.</summary>
public static partial class ShortcutMapper
{
    /// <param name="shortcutName">Nome do arquivo .lnk sem extensão.</param>
    /// <param name="targetPath">Para onde o atalho aponta, já resolvido.</param>
    /// <param name="windowsDir">Pasta do Windows (C:\Windows), cujos programas não entram.</param>
    public static AppEntry? Map(string shortcutName, string? targetPath, string? windowsDir)
    {
        var target = PathText.Normalize(targetPath);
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

        return new AppEntry
        {
            Source = AppSource.StartMenu,
            SourceId = target,
            Name = shortcutName.Trim(),
            Kind = AppKind.App,
            InstallPath = PathText.Directory(targetPath!.Trim('"')),
            ExePath = targetPath.Trim('"'),
            IconSource = targetPath.Trim('"'),
        };
    }

    [GeneratedRegex(@"(uninstall|unins\d*|desinstal|remove|readme|leia-me|help|ajuda|manual|documentation|website|site oficial|release notes|license|licen[cç]a|support|suporte)", RegexOptions.IgnoreCase)]
    private static partial Regex NoiseName();
}

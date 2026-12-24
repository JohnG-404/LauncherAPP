using System.Globalization;
using System.Text.RegularExpressions;
using LauncherApp.Core.Actions;
using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.Detection.Registry;

/// <summary>
/// Regras para transformar uma entrada de HKLM/HKCU\...\Uninstall em item da biblioteca,
/// descartando atualizações, componentes de sistema e redistribuíveis.
/// </summary>
public static partial class UninstallEntryMapper
{
    private static readonly string[] UpdateReleaseTypes = ["Update", "Hotfix", "Security Update", "Service Pack", "Update Rollup"];

    public static AppEntry? Map(RegistryRecord record)
    {
        var name = record.String("DisplayName");
        if (name is null || IsNoise(record, name))
        {
            return null;
        }

        var installPath = record.String("InstallLocation")?.Trim('"');
        var uninstall = record.String("UninstallString");
        var iconSource = PathText.StripIconIndex(record.String("DisplayIcon"));
        if (installPath is null && uninstall is null && iconSource is null)
        {
            return null; // nada que o app consiga fazer com ela
        }

        var publisher = record.String("Publisher");
        var exe = iconSource is not null && IsMainExecutable(iconSource) ? iconSource : null;

        return new AppEntry
        {
            Source = publisher?.Contains("Adobe", StringComparison.OrdinalIgnoreCase) == true ? AppSource.Adobe : AppSource.Registry,
            SourceId = record.KeyName,
            Name = name,
            // O pacote do Microsoft 365 não abre nada: quem abre são o Word, o Excel e os outros, cada um com o seu atalho.
            Kind = uninstall?.Contains("officeclicktorun.exe", StringComparison.OrdinalIgnoreCase) == true ? AppKind.Component : AppKind.App,
            Publisher = publisher?.Replace('\\', ' '), // o Chrome grava "Google\Chrome" nos sites instalados por ele
            Version = record.String("DisplayVersion"),
            InstallPath = installPath ?? (exe is not null ? PathText.Directory(exe) : null),
            ExePath = exe,
            LaunchUri = exe is null ? WebAppCommand(uninstall) : null,
            IconSource = iconSource,
            UninstallCommand = uninstall,
            SizeBytes = record.Number("EstimatedSize") is > 0 and var kb ? kb * 1024 : null,
            InstalledAt = ParseInstallDate(record.String("InstallDate")),
        };
    }

    /// <summary>
    /// Programas da Adobe são gerenciados pelo Creative Cloud. Se ele estiver instalado,
    /// "Abrir no launcher" de cada programa Adobe abre o Creative Cloud.
    /// </summary>
    public static IReadOnlyList<AppEntry> LinkAdobeLauncher(IReadOnlyList<AppEntry> entries)
    {
        var creativeCloud = entries.FirstOrDefault(e =>
            e.Source == AppSource.Adobe && e.ExePath is not null && e.Name.Contains("Creative Cloud", StringComparison.OrdinalIgnoreCase));
        if (creativeCloud is null)
        {
            return entries;
        }

        return entries
            .Select(e => e.Source == AppSource.Adobe && e != creativeCloud ? e with { OriginUri = creativeCloud.ExePath } : e)
            .ToList();
    }

    /// <summary>
    /// Sem a pasta no registro, vale a do desinstalador (o EA app só diz por aí), desde que ele seja só deste programa.
    /// Com a pasta dá para achar o executável e juntar os atalhos do Menu Iniciar.
    /// </summary>
    public static IReadOnlyList<AppEntry> FillInstallPaths(IReadOnlyList<AppEntry> entries)
    {
        var known = entries.Select(e => PathText.Normalize(e.InstallPath)).OfType<string>().ToList();
        var folders = entries.Select(e => e.InstallPath is null ? UninstallerFolder(e.UninstallCommand) : null).ToList();
        var used = folders.OfType<string>().CountBy(f => PathText.Normalize(f)!).ToDictionary();
        return entries.Select((entry, i) =>
        {
            if (folders[i] is not { } folder)
            {
                return entry;
            }

            var path = PathText.Normalize(folder)!;
            var shared = used[path] > 1 || known.Any(k => PathText.IsSameOrInside(k, path) || (PathText.Depth(k) >= 3 && PathText.IsSameOrInside(path, k)));
            return shared ? entry : entry with { InstallPath = folder };
        }).ToList();
    }

    /// <summary>A pasta de um desinstalador próprio. Um com "app=..." nos argumentos remove outra coisa, que não está nesta pasta.</summary>
    private static string? UninstallerFolder(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var (file, args) = LaunchPlan.SplitCommandLine(command);
        return file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && PathText.FileName(file).Contains("unins", StringComparison.OrdinalIgnoreCase)
            && !args.Contains('=')
            && PathText.Directory(file) is { } folder
            && PathText.Normalize(folder) is { } path
            && PathText.Depth(path) >= 3
            && !SharedFolder().IsMatch(path)
                ? folder
                : null;
    }

    /// <summary>Um site instalado como app pelo Chrome, Edge ou Brave: o registro só diz como tirar, e abrir é o mesmo com --app-id.</summary>
    private static string? WebAppCommand(string? uninstall)
    {
        if (uninstall is null || WebAppId().Match(uninstall) is not { Success: true } id)
        {
            return null;
        }

        var browser = LaunchPlan.SplitCommandLine(uninstall).File;
        var profile = WebAppProfile().Match(uninstall);
        return $"\"{browser}\" {(profile.Success ? profile.Value + " " : "")}--app-id={id.Groups[1].Value}";
    }

    [GeneratedRegex(@"--uninstall-app-id=""?([a-z0-9]+)", RegexOptions.IgnoreCase)]
    private static partial Regex WebAppId();

    [GeneratedRegex(@"--profile-directory=(""[^""]*""|\S+)", RegexOptions.IgnoreCase)]
    private static partial Regex WebAppProfile();

    [GeneratedRegex(@"\\(package cache|common files|installshield installation information|temp)(\\|$)|^[a-z]:\\windows(\\|$)")]
    private static partial Regex SharedFolder();

    public static bool IsNoise(RegistryRecord record, string name)
    {
        if (record.Number("SystemComponent") == 1)
        {
            return true;
        }

        if (record.String("ParentKeyName") is not null || record.String("ParentDisplayName") is not null)
        {
            return true; // atualização ou parte de outro produto
        }

        if (record.String("ReleaseType") is { } release && UpdateReleaseTypes.Contains(release, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        if (KbKey().IsMatch(record.KeyName))
        {
            return true;
        }

        // A Steam também registra seus jogos aqui; o detector da Steam já cuida deles.
        if (SteamKey().IsMatch(record.KeyName)
            || record.String("UninstallString")?.Contains("steam://uninstall", StringComparison.OrdinalIgnoreCase) == true)
        {
            return true;
        }

        return NoiseName().IsMatch(name);
    }

    private static bool IsMainExecutable(string path)
    {
        if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var file = PathText.FileName(path).ToLowerInvariant();
        return !(file.StartsWith("unins", StringComparison.Ordinal)
            || file.StartsWith("uninst", StringComparison.Ordinal)
            || SetupFile().IsMatch(file)
            || file.Contains("installer", StringComparison.Ordinal)
            || file is "msiexec.exe" or "officeclicktorun.exe"); // o segundo é o instalador do Microsoft 365
    }

    private static DateTimeOffset? ParseInstallDate(string? value) =>
        value is { Length: 8 } && DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var date)
            ? new DateTimeOffset(date)
            : null;

    /// <summary>"setup.exe", "OneDriveSetup.exe", "ACE-Setup64.exe": instaladores, com o nome do programa antes ou não.</summary>
    [GeneratedRegex(@"^setup|setup[-_ ]?(x?64|x?86|32)?\.exe$")]
    private static partial Regex SetupFile();

    [GeneratedRegex(@"^KB\d+", RegexOptions.IgnoreCase)]
    private static partial Regex KbKey();

    [GeneratedRegex(@"^Steam App \d+$", RegexOptions.IgnoreCase)]
    private static partial Regex SteamKey();

    [GeneratedRegex(
        @"^(Microsoft Visual C\+\+ .*(Redistributable|Runtime)|Visual C\+\+ .*Redistributable|Microsoft \.NET (Runtime|SDK|Host|Targeting Pack|Windows Desktop Runtime|AppHost|Toolset|Framework .*(Multi-Targeting|Targeting))|Microsoft Windows Desktop Runtime|Microsoft ASP\.NET Core|Windows Software Development Kit|Windows SDK|Microsoft Update Health Tools|Update for |Security Update for |Windows Driver Package|Microsoft GameInput|DirectX|Microsoft DirectX|vcpp_crt|vs_)",
        RegexOptions.IgnoreCase)]
    private static partial Regex NoiseName();
}

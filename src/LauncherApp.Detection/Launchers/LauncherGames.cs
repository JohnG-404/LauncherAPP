using System.Text.RegularExpressions;
using LauncherApp.Core.Actions;
using LauncherApp.Core.Models;
using LauncherApp.Core.Text;
using LauncherApp.Detection.Registry;

namespace LauncherApp.Detection.Launchers;

/// <summary>
/// Jogos de Ubisoft Connect, EA app, Battle.net e Riot. Esses launchers não têm um arquivo de biblioteca
/// fácil de ler, mas cada jogo deixa uma entrada em "Aplicativos instalados" com um desinstalador que
/// denuncia a origem. Daqui saem o id, como abrir e como abrir no launcher.
/// </summary>
public static partial class LauncherGames
{
    /// <summary>Códigos dos jogos da Blizzard (uid do desinstalador → código usado por "launch").</summary>
    private static readonly Dictionary<string, string> BattleNetCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["wow"] = "WoW",
        ["wow_classic"] = "WoW",
        ["wow_classic_era"] = "WoW",
        ["diablo3"] = "D3",
        ["d3"] = "D3",
        ["fenris"] = "Fen",
        ["osi"] = "OSI",
        ["anbs"] = "ANBS",
        ["hs_beta"] = "WTCG",
        ["heroes"] = "Hero",
        ["prometheus"] = "Pro",
        ["s1"] = "S1",
        ["s2"] = "S2",
        ["w3"] = "W3",
        ["viper"] = "VIPR",
        ["odin"] = "ODIN",
        ["lazarus"] = "LAZR",
        ["zeus"] = "ZEUS",
        ["fore"] = "FORE",
        ["auks"] = "AUKS",
        ["rtro"] = "RTRO",
        ["wlby"] = "WLBY",
        ["gryphon"] = "GRY",
    };

    /// <summary>De qual launcher é este jogo, ou null se não é de nenhum deles.</summary>
    public static AppSource? Classify(RegistryRecord record)
    {
        var uninstall = record.String("UninstallString") ?? "";
        if (UbisoftKey().IsMatch(record.KeyName) || uninstall.Contains("uplay://uninstall/", StringComparison.OrdinalIgnoreCase))
        {
            return AppSource.Ubisoft;
        }

        if (uninstall.Contains("Blizzard Uninstaller", StringComparison.OrdinalIgnoreCase) && BattleNetUid(uninstall) is not null)
        {
            return AppSource.BattleNet;
        }

        if (uninstall.Contains("--uninstall-product=", StringComparison.OrdinalIgnoreCase) && uninstall.Contains("RiotClientServices", StringComparison.OrdinalIgnoreCase))
        {
            return RiotProduct(uninstall) is "riot_client" ? null : AppSource.Riot;
        }

        if (uninstall.Contains(@"\EAInstaller\", StringComparison.OrdinalIgnoreCase))
        {
            return AppSource.EA;
        }

        return null;
    }

    /// <summary>
    /// Transforma a entrada do registro (já mapeada) em jogo do launcher.
    /// <paramref name="all"/> é a lista inteira, para achar o executável do Battle.net e do EA app.
    /// </summary>
    public static AppEntry? Apply(RegistryRecord record, AppEntry entry, IReadOnlyList<RegistryRecord> all)
    {
        var uninstall = record.String("UninstallString") ?? "";
        switch (Classify(record))
        {
            case AppSource.Ubisoft:
            {
                var id = UbisoftId(record.KeyName, uninstall);
                if (id is null)
                {
                    return null;
                }

                var launcher = LaunchPlan.SplitCommandLine(uninstall).File;
                return entry with
                {
                    Source = AppSource.Ubisoft,
                    SourceId = id,
                    Kind = AppKind.Game,
                    LaunchUri = $"uplay://launch/{id}/0",
                    OriginUri = launcher.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? launcher : "uplay://",
                };
            }

            case AppSource.BattleNet:
            {
                var uid = BattleNetUid(uninstall)!;
                var code = BattleNetCodes.GetValueOrDefault(uid);
                var exe = FindInstall(all, "Battle.net") is { } dir ? PathText.Combine(dir, "Battle.net.exe") : null;
                return entry with
                {
                    Source = AppSource.BattleNet,
                    SourceId = uid,
                    Kind = AppKind.Game,
                    LaunchUri = code is null ? entry.LaunchUri : exe is not null ? $"\"{exe}\" --exec=\"launch {code}\"" : $"battlenet://{code}",
                    OriginUri = code is not null ? $"battlenet://{code}" : exe ?? "battlenet://",
                };
            }

            case AppSource.Riot:
            {
                var product = RiotProduct(uninstall)!;
                var patchline = Arg(uninstall, "--uninstall-patchline") ?? "live";
                var client = LaunchPlan.SplitCommandLine(uninstall).File;
                return entry with
                {
                    Source = AppSource.Riot,
                    SourceId = $"{product}.{patchline}",
                    Kind = AppKind.Game,
                    LaunchUri = $"\"{client}\" --launch-product={product} --launch-patchline={patchline}",
                    OriginUri = client,
                };
            }

            case AppSource.EA:
            {
                var app = FindInstall(all, "EA app") is { } dir ? PathText.Combine(dir, "EADesktop.exe") : null;
                return entry with
                {
                    Source = AppSource.EA,
                    SourceId = record.KeyName,
                    Kind = AppKind.Game,
                    OriginUri = app ?? "origin2://library/open",
                };
            }

            default:
                return null;
        }
    }

    public static string? UbisoftId(string keyName, string uninstall)
    {
        var key = UbisoftKey().Match(keyName);
        if (key.Success)
        {
            return key.Groups[1].Value;
        }

        var uri = UbisoftUninstallUri().Match(uninstall);
        return uri.Success ? uri.Groups[1].Value : null;
    }

    public static string? BattleNetUid(string uninstall) => Arg(uninstall, "--uid");

    public static string? RiotProduct(string uninstall) => Arg(uninstall, "--uninstall-product");

    /// <summary>Valor de "--nome=valor" ou "--nome valor", com ou sem aspas.</summary>
    public static string? Arg(string commandLine, string name)
    {
        var match = Regex.Match(commandLine, Regex.Escape(name) + @"(?:=|\s+)(?:""([^""]*)""|([^\s""]+))", RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            return null;
        }

        var value = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string? FindInstall(IReadOnlyList<RegistryRecord> all, string displayName) =>
        all.FirstOrDefault(r => string.Equals(r.String("DisplayName"), displayName, StringComparison.OrdinalIgnoreCase))
            ?.String("InstallLocation")?.Trim('"');

    [GeneratedRegex(@"^Uplay Install (\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex UbisoftKey();

    [GeneratedRegex(@"uplay://uninstall/(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex UbisoftUninstallUri();
}

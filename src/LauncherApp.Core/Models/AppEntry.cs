namespace LauncherApp.Core.Models;

/// <summary>
/// Um programa ou jogo instalado, como o detector o encontrou.
/// As personalizações do usuário (favorito, nome próprio...) ficam em outra tabela
/// para não se perderem quando a biblioteca é reescaneada.
/// </summary>
public sealed record AppEntry
{
    public required AppSource Source { get; init; }

    /// <summary>Id dentro da origem: AppID da Steam, AppName da Epic, subchave do registro etc.</summary>
    public required string SourceId { get; init; }

    public required string Name { get; init; }

    public AppKind Kind { get; init; } = AppKind.App;

    public string? Publisher { get; init; }

    public string? Version { get; init; }

    public string? InstallPath { get; init; }

    public string? ExePath { get; init; }

    /// <summary>Pasta "Iniciar em" do atalho de onde o item veio; null usa a do executável.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Como abrir quando não é um exe direto: um link (steam://rungameid/570) ou a linha de comando completa.</summary>
    public string? LaunchUri { get; init; }

    public string? UninstallCommand { get; init; }

    /// <summary>Página do item no launcher de origem.</summary>
    public string? OriginUri { get; init; }

    /// <summary>Arquivo de onde o ícone pode ser extraído (.exe, .ico ou .png), como a origem informou.</summary>
    public string? IconSource { get; init; }

    /// <summary>Ícone já extraído para o cache do app (PNG).</summary>
    public string? IconPath { get; init; }

    public long? SizeBytes { get; init; }

    public DateTimeOffset? InstalledAt { get; init; }

    /// <summary>Último uso segundo a origem (a Steam guarda); null quando ela não diz.</summary>
    public DateTimeOffset? LastUsed { get; init; }

    /// <summary>Chave única na biblioteca: origem + id na origem.</summary>
    public string Key => AppKeys.For(Source, SourceId);
}

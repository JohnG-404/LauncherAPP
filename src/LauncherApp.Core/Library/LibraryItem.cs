using LauncherApp.Core.Models;

namespace LauncherApp.Core.Library;

/// <summary>Um item da biblioteca como a interface mostra: o que foi detectado + o que o usuário personalizou.</summary>
public sealed record LibraryItem
{
    public required AppEntry Entry { get; init; }

    public bool Favorite { get; init; }

    public bool Hidden { get; init; }

    /// <summary>Não apareceu no último escaneamento (ex.: disco externo desconectado).</summary>
    public bool Missing { get; init; }

    public string? CustomName { get; init; }

    public AppKind? KindOverride { get; init; }

    /// <summary>Argumentos extras ao abrir (itens adicionados manualmente).</summary>
    public string? LaunchArgs { get; init; }

    /// <summary>Ícone escolhido pelo usuário (PNG no cache), no lugar do detectado.</summary>
    public string? CustomIcon { get; init; }

    /// <summary>Capa vertical (escolhida pelo usuário ou baixada), no lugar da arte com ícone.</summary>
    public string? CoverPath { get; init; }

    /// <summary>
    /// Ícone baixado da internet quando o local é ruim (pequeno, genérico ou inexistente).
    /// null = nenhum; "" = fica o ícone local.
    /// </summary>
    public string? WebIcon { get; init; }

    /// <summary>O usuário escolheu pelo menu entre o ícone da internet e o do PC: a avaliação automática não mexe.</summary>
    public bool WebIconByUser { get; init; }

    /// <summary>O usuário tirou a capa pelo menu: não procurar outra sozinho.</summary>
    public bool CoverRemovedByUser { get; init; }

    /// <summary>Versão das regras de escolha do ícone. Aumentar faz todos os ícones serem avaliados de novo uma vez.</summary>
    public const int IconRules = 1;

    /// <summary>Versão das regras com que o ícone foi avaliado; 0 = ainda não foi.</summary>
    public int IconRulesUsed { get; init; }

    public bool NeedsIconCheck => CustomIcon is null && !Missing && !WebIconByUser && IconRulesUsed < IconRules;

    /// <summary>O ícone que o card mostra: o escolhido pelo usuário, o baixado ou o detectado.</summary>
    public string? DisplayIcon => CustomIcon ?? (string.IsNullOrEmpty(WebIcon) ? Entry.IconPath : WebIcon);

    public bool RunAsAdmin { get; init; }

    public const int MaxRating = 5;

    /// <summary>Em que pé o jogo está, segundo o usuário; null = não disse.</summary>
    public GameStatus? Status { get; init; }

    /// <summary>Nota do usuário, de 1 a <see cref="MaxRating"/>; null = sem nota.</summary>
    public int? Rating { get; init; }

    public string? Notes { get; init; }

    public TimeSpan PlayTime { get; init; }

    /// <summary>O último uso, pelo app ou pela origem (Steam), o que for mais novo.</summary>
    public DateTimeOffset? LastPlayed { get; init; }

    /// <summary>Quando o usuário tirou o item de Recentes. Um uso depois disso o traz de volta.</summary>
    public DateTimeOffset? RemovedFromRecentsAt { get; init; }

    public bool IsRecent => LastPlayed is { } last && !(RemovedFromRecentsAt >= last);

    /// <summary>Último uso segundo o Windows, que anota o que é aberto pelo Explorer e pelo Menu Iniciar.</summary>
    public DateTimeOffset? WindowsUsedAt { get; init; }

    /// <summary>
    /// O último uso conhecido, venha de onde vier. Recentes usa só <see cref="LastPlayed"/>, para não se encher com tudo o que
    /// é aberto no computador.
    /// </summary>
    public DateTimeOffset? LastUse => LastPlayed > WindowsUsedAt || WindowsUsedAt is null ? LastPlayed : WindowsUsedAt;

    /// <summary>Há algum sinal de que o item já foi aberto.</summary>
    public bool WasUsed => LastUse is not null || PlayTime > TimeSpan.Zero;

    /// <summary>
    /// Sem uso desde essa data. Um jogo sem registro de uso conta a partir da instalação. Um aplicativo sem registro não conta:
    /// ele pode abrir com o Windows ou por outro programa, sem que ninguém anote.
    /// </summary>
    public bool IsUnusedSince(DateTimeOffset date) =>
        LastUse is { } last ? last < date : !WasUsed && Kind == AppKind.Game && Entry.InstalledAt < date;

    /// <summary>Tamanho da pasta, calculado pelo app quando a origem não informa.</summary>
    public long? MeasuredBytes { get; init; }

    /// <summary>Quando o tamanho foi calculado; null pede um cálculo novo.</summary>
    public DateTimeOffset? MeasuredAt { get; init; }

    public long? SizeBytes => Entry.SizeBytes ?? MeasuredBytes;

    public string DisplayName => string.IsNullOrWhiteSpace(CustomName) ? Entry.Name : CustomName;

    public AppKind Kind => KindOverride ?? Entry.Kind;
}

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

    public string DisplayName => string.IsNullOrWhiteSpace(CustomName) ? Entry.Name : CustomName;

    public AppKind Kind => KindOverride ?? Entry.Kind;
}

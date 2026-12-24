using System.Globalization;
using LauncherApp.Core.Models;

namespace LauncherApp.Core.Library;

public enum CollectionRuleKind
{
    /// <summary>Sem nenhum registro de uso.</summary>
    NeverUsed,

    /// <summary>Sem uso há tantos meses.</summary>
    UnusedFor,

    /// <summary>Usados nos últimos tantos meses.</summary>
    UsedWithin,

    /// <summary>Instalados nos últimos tantos meses.</summary>
    InstalledWithin,

    /// <summary>Ocupam pelo menos tantos GB.</summary>
    LargerThan,
}

/// <summary>A regra de uma coleção automática: quem entra nela muda sozinho.</summary>
/// <param name="Value">Meses ou GB, conforme a regra; 0 quando ela não usa.</param>
/// <param name="Only">Só jogos ou só aplicativos; null aceita os dois.</param>
public sealed record CollectionRule(CollectionRuleKind Kind, int Value = 0, AppKind? Only = null)
{
    private const long Gb = 1024L * 1024 * 1024;

    /// <summary>Quem entra, na ordem que a regra pede. Componentes e itens escondidos nunca entram.</summary>
    public IReadOnlyList<LibraryItem> Apply(IEnumerable<LibraryItem> items, DateTimeOffset now)
    {
        var found = items.Where(i => Matches(i, now)).OrderBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase);
        return (Kind switch
        {
            CollectionRuleKind.UnusedFor => found.OrderBy(i => i.LastUse ?? DateTimeOffset.MinValue),
            CollectionRuleKind.UsedWithin => found.OrderByDescending(i => i.LastUse),
            CollectionRuleKind.InstalledWithin => found.OrderByDescending(i => i.Entry.InstalledAt),
            CollectionRuleKind.LargerThan => found.OrderByDescending(i => i.SizeBytes),
            _ => found,
        }).ToList();
    }

    public bool Matches(LibraryItem item, DateTimeOffset now) =>
        !item.Hidden && item.Kind != AppKind.Component && (Only is null || item.Kind == Only) && Kind switch
        {
            CollectionRuleKind.NeverUsed => !item.WasUsed,
            CollectionRuleKind.UnusedFor => item.IsUnusedSince(now.AddMonths(-Value)),
            CollectionRuleKind.UsedWithin => item.LastUse >= now.AddMonths(-Value),
            CollectionRuleKind.InstalledWithin => item.Entry.InstalledAt >= now.AddMonths(-Value),
            CollectionRuleKind.LargerThan => item.SizeBytes >= Value * Gb,
            _ => false,
        };

    /// <summary>Como a regra é guardada no banco: "UnusedFor:6:Game".</summary>
    public string Serialize() => string.Create(CultureInfo.InvariantCulture, $"{Kind}:{Value}:{Only}");

    /// <summary>Null se o texto não é uma regra que esta versão conheça.</summary>
    public static CollectionRule? Parse(string? text)
    {
        if (text?.Split(':') is not [var kindText, var valueText, var onlyText]
            || !Enum.TryParse<CollectionRuleKind>(kindText, out var kind) || !Enum.IsDefined(kind)
            || !int.TryParse(valueText, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        if (onlyText.Length == 0)
        {
            return new CollectionRule(kind, value);
        }

        return Enum.TryParse<AppKind>(onlyText, out var only) && Enum.IsDefined(only) ? new CollectionRule(kind, value, only) : null;
    }
}

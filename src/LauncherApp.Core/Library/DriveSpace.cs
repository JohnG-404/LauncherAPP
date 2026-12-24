namespace LauncherApp.Core.Library;

/// <summary>Quanto de um disco é dos itens da biblioteca, de outras coisas e livre, em bytes.</summary>
/// <param name="Root">"C:\".</param>
public sealed record DriveSpace(string Root, long Items, long Other, long Free)
{
    public long Total => Items + Other + Free;

    /// <summary>Só os discos em que há algum item com tamanho conhecido, na ordem das letras.</summary>
    public static IReadOnlyList<DriveSpace> Of(IEnumerable<LibraryItem> items, IEnumerable<(string Root, long Total, long Free)> drives)
    {
        var used = items.Where(i => i is { Missing: false, SizeBytes: > 0 })
            .Select(i => (Root: UnseenPolicy.RootOf(i.Entry.InstallPath ?? i.Entry.ExePath), Size: i.SizeBytes!.Value))
            .Where(i => i.Root is not null)
            .GroupBy(i => i.Root!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Size), StringComparer.OrdinalIgnoreCase);
        return drives.Where(d => d.Total > 0 && used.ContainsKey(d.Root))
            .OrderBy(d => d.Root, StringComparer.OrdinalIgnoreCase)
            .Select(d =>
            {
                // Os tamanhos informados pelas origens são aproximados e podem passar do que o disco diz estar ocupado.
                var taken = d.Total - d.Free;
                var ours = Math.Min(used[d.Root], taken);
                return new DriveSpace(d.Root, ours, taken - ours, d.Free);
            })
            .ToList();
    }
}

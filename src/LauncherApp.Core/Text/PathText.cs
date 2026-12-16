namespace LauncherApp.Core.Text;

/// <summary>
/// Normaliza caminhos do Windows como texto, sem tocar no disco.
/// Funciona igual em qualquer sistema, o que deixa as regras testáveis fora do Windows.
/// </summary>
public static class PathText
{
    public static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var p = path.Trim().Trim('"').Trim().Replace('/', '\\');
        while (p.Contains(@"\\", StringComparison.Ordinal) && !p.StartsWith(@"\\", StringComparison.Ordinal))
        {
            p = p.Replace(@"\\", @"\", StringComparison.Ordinal);
        }

        p = p.TrimEnd('\\');
        return p.Length == 0 ? null : p.ToLowerInvariant();
    }

    /// <summary>True quando <paramref name="child"/> é igual a <paramref name="parent"/> ou está dentro dele.</summary>
    public static bool IsSameOrInside(string child, string parent) =>
        child == parent || child.StartsWith(parent + "\\", StringComparison.Ordinal);

    /// <summary>Quantas partes o caminho tem (c:\program files\x = 3).</summary>
    public static int Depth(string normalized) => normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>Tira aspas e o sufixo ",0" de valores como DisplayIcon.</summary>
    public static string? StripIconIndex(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var v = value.Trim();
        if (v.StartsWith('"'))
        {
            var end = v.IndexOf('"', 1);
            return end > 1 ? v[1..end] : v.Trim('"');
        }

        var comma = v.LastIndexOf(',');
        if (comma > 0 && int.TryParse(v[(comma + 1)..].Trim(), out _))
        {
            v = v[..comma];
        }

        return v.Trim().Trim('"');
    }

    public static string FileName(string path)
    {
        var p = path.Replace('/', '\\').TrimEnd('\\');
        var i = p.LastIndexOf('\\');
        return i >= 0 ? p[(i + 1)..] : p;
    }

    public static string? Directory(string path)
    {
        var p = path.Replace('/', '\\').TrimEnd('\\');
        var i = p.LastIndexOf('\\');
        return i > 0 ? p[..i] : null;
    }

    /// <summary>Junta pasta e arquivo com barra do Windows (Path.Combine usaria "/" nos testes em Linux).</summary>
    public static string Combine(string dir, string file) => dir.Replace('/', '\\').TrimEnd('\\') + "\\" + file;
}

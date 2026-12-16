using System.Text;

namespace LauncherApp.Detection.Vdf;

/// <summary>Um nó do formato KeyValues (VDF) da Valve: chaves com texto ou com outros nós dentro.</summary>
public sealed class VdfNode
{
    private readonly Dictionary<string, object> _children = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<KeyValuePair<string, object>> Children => _children;

    public string? Value(string key) => _children.TryGetValue(key, out var v) ? v as string : null;

    public VdfNode? Node(string key) => _children.TryGetValue(key, out var v) ? v as VdfNode : null;

    internal void Set(string key, object value) => _children[key] = value;
}

/// <summary>
/// Leitor do formato texto VDF usado em libraryfolders.vdf e appmanifest_*.acf.
/// Aceita chaves com ou sem aspas, comentários com // e os escapes \\ \" \n \t.
/// </summary>
public static class VdfParser
{
    public static VdfNode Parse(string text)
    {
        var tokens = Tokenize(text).GetEnumerator();
        var root = new VdfNode();
        ParseInto(root, tokens, isRoot: true);
        return root;
    }

    private static void ParseInto(VdfNode node, IEnumerator<string?> tokens, bool isRoot)
    {
        while (tokens.MoveNext())
        {
            var key = tokens.Current;
            if (key is null)
            {
                // "}" fecha o nó atual.
                if (isRoot)
                {
                    throw new FormatException("VDF: '}' sem '{' correspondente.");
                }

                return;
            }

            if (!tokens.MoveNext())
            {
                throw new FormatException($"VDF: chave '{key}' sem valor.");
            }

            if (tokens.Current == "{")
            {
                var child = new VdfNode();
                ParseInto(child, tokens, isRoot: false);
                node.Set(key, child);
            }
            else if (tokens.Current is { } value)
            {
                node.Set(key, value);
            }
            else
            {
                throw new FormatException($"VDF: chave '{key}' seguida de '}}'.");
            }
        }

        if (!isRoot)
        {
            throw new FormatException("VDF: arquivo terminou com '{' aberto.");
        }
    }

    // Devolve "{" para abrir bloco, null para "}", e o texto das demais palavras.
    private static IEnumerable<string?> Tokenize(string text)
    {
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '{')
            {
                i++;
                yield return "{";
            }
            else if (c == '}')
            {
                i++;
                yield return null;
            }
            else if (c == '"')
            {
                var sb = new StringBuilder();
                i++;
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length)
                    {
                        i++;
                        sb.Append(text[i] switch { 'n' => '\n', 't' => '\t', _ => text[i] });
                    }
                    else
                    {
                        sb.Append(text[i]);
                    }

                    i++;
                }

                i++;
                yield return sb.ToString();
            }
            else
            {
                var start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('{' or '}' or '"'))
                {
                    i++;
                }

                yield return text[start..i];
            }
        }
    }
}

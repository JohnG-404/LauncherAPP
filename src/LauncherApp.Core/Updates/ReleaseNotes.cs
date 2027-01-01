using System.Text;
using System.Text.RegularExpressions;

namespace LauncherApp.Core.Updates;

/// <summary>
/// O "o que há de novo" do aviso de atualização, tirado do texto da release (docs/notas): o resumo, "Novidades",
/// "Correções" e "Bom saber", em texto simples. "Para instalar" fica de fora, porque quem atualiza já tem o app.
/// </summary>
public static partial class ReleaseNotes
{
    private const int MaxLength = 4000;

    public static string? ForDisplay(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return null;
        }

        var blocks = new List<StringBuilder>();
        StringBuilder? open = null; // o parágrafo ou item que ainda pode continuar na linha de baixo
        var skipping = false;
        foreach (var raw in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('#'))
            {
                open = null;
                var heading = line.TrimStart('#').Trim();
                skipping = heading.Equals("Para instalar", StringComparison.OrdinalIgnoreCase);
                // O título principal só repete o nome e a versão, que o aviso já diz.
                if (!skipping && line.StartsWith("##", StringComparison.Ordinal))
                {
                    blocks.Add(new StringBuilder("\n" + Plain(heading)));
                }
            }
            else if (line.Length == 0)
            {
                open = null;
            }
            else if (!skipping)
            {
                if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
                {
                    blocks.Add(open = new StringBuilder("• " + Plain(line[2..])));
                }
                else if (open is not null)
                {
                    open.Append(' ').Append(Plain(line));
                }
                else
                {
                    blocks.Add(open = new StringBuilder(Plain(line)));
                }
            }
        }

        var text = string.Join('\n', blocks).Trim();
        if (text.Length > MaxLength)
        {
            text = text[..MaxLength].TrimEnd() + "…";
        }

        return text.Length == 0 ? null : text;
    }

    /// <summary>Tira negrito, código e o endereço dos links.</summary>
    private static string Plain(string text) => Link().Replace(text, "$1").Replace("**", "").Replace("`", "");

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Link();
}

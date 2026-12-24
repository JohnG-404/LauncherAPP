using System.Text;
using System.Text.RegularExpressions;

namespace LauncherApp.Core.Updates;

/// <summary>Um programa com versão nova no WinGet.</summary>
/// <param name="Name">Pode vir cortado, terminado em "…", quando é comprido.</param>
/// <param name="NeedsChoice">O programa pede para ser atualizado só quando o usuário escolhe, e fica fora do "Atualizar tudo".</param>
public sealed record ProgramUpdate(string Name, string Id, string Version, string Available, bool NeedsChoice = false);

/// <summary>
/// O que o app pede ao WinGet e como lê a resposta. A lista só existe como a tabela que ele mostra no terminal, no idioma do
/// Windows, então a leitura usa a posição das colunas e não as palavras.
/// </summary>
public static partial class WinGetUpdates
{
    private const char Cut = '…';

    public static IReadOnlyList<string> ListArguments { get; } =
        ["upgrade", "--source", "winget", "--accept-source-agreements", "--disable-interactivity"];

    /// <summary>Atualiza um programa só, com as licenças aceitas: o app avisa disso antes.</summary>
    public static IReadOnlyList<string> UpgradeArguments(ProgramUpdate update)
    {
        if (!IdPattern().IsMatch(update.Id))
        {
            throw new ArgumentException("Identificador inesperado: " + update.Id, nameof(update));
        }

        // Um identificador cortado ainda serve para achar o programa, mas não por igualdade.
        string[] id = update.Id.EndsWith(Cut) ? ["--id", update.Id.TrimEnd(Cut)] : ["--id", update.Id, "--exact"];
        return ["upgrade", .. id, "--source", "winget", "--accept-source-agreements", "--accept-package-agreements", "--disable-interactivity"];
    }

    public static IReadOnlyList<ProgramUpdate> Parse(string output)
    {
        var lines = output.Split('\n').Select(Visible).ToList();
        var found = new List<ProgramUpdate>();
        for (var i = 1; i < lines.Count; i++)
        {
            if (!IsRule(lines[i]) || Columns(lines[i - 1]) is not { Count: 4 or 5 } columns)
            {
                continue;
            }

            // A segunda tabela, apresentada por uma frase com dois-pontos, é a dos que só se atualizam por escolha.
            var needsChoice = found.Count > 0 || lines.Take(i - 1).LastOrDefault(l => l.Length > 0) is { } before && before[^1] is ':' or '：';
            var rows = new List<ProgramUpdate>();
            for (var r = i + 1; r < lines.Count && Row(lines[r], columns, needsChoice) is { } row; r++)
            {
                rows.Add(row);
            }

            found.AddRange(rows);
        }

        return found.DistinctBy(u => u.Id).ToList();
    }

    /// <summary>A última frase do WinGet, que é onde ele diz por que não conseguiu. O caminho do log vem depois dela e não conta.</summary>
    public static string? LastMessage(string output) =>
        output.Split('\n').Select(Visible).Select(l => l.Trim()).LastOrDefault(l => l.Any(char.IsLetter) && !l.Contains(@":\", StringComparison.Ordinal));

    /// <summary>O que fica na tela: a barra de progresso volta ao começo da linha e escreve por cima.</summary>
    private static string Visible(string line)
    {
        line = line.TrimEnd();
        return line[(line.LastIndexOf('\r') + 1)..];
    }

    private static bool IsRule(string line) => line.Length >= 10 && line.All(c => c == '-');

    /// <summary>Onde começa cada título, contado em espaços de tela.</summary>
    private static List<int> Columns(string header)
    {
        var starts = new List<int>();
        var position = 0;
        var space = true;
        foreach (var rune in header.EnumerateRunes())
        {
            var isSpace = rune.Value == ' ';
            if (space && !isSpace)
            {
                starts.Add(position);
            }

            space = isSpace;
            position += Width(rune);
        }

        return starts;
    }

    /// <summary>Null quando a linha não é da tabela, como o total que vem depois dela.</summary>
    private static ProgramUpdate? Row(string line, List<int> starts, bool needsChoice)
    {
        var cells = starts.Select(_ => new StringBuilder()).ToList();
        var position = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            var column = starts.FindLastIndex(s => s <= position);
            if (column < 0 || rune.Value != ' ' && starts.Contains(position + Width(rune)))
            {
                return null; // toda coluna termina com um espaço
            }

            cells[column].Append(rune);
            position += Width(rune);
        }

        var text = cells.Select(c => c.ToString().Trim()).ToList();
        return text[0].Length > 0 && IdPattern().IsMatch(text[1]) && text[2].Length > 0 && text[3].Length > 0 && !text[3].Contains(' ')
            ? new ProgramUpdate(text[0], text[1], text[2], text[3], needsChoice)
            : null;
    }

    /// <summary>Letras chinesas, japonesas e coreanas ocupam dois espaços no terminal.</summary>
    private static int Width(Rune rune) => rune.Value switch
    {
        >= 0x1100 and <= 0x115F or >= 0x2E80 and <= 0xA4CF or >= 0xAC00 and <= 0xD7A3 or >= 0xF900 and <= 0xFAFF
            or >= 0xFE30 and <= 0xFE6F or >= 0xFF00 and <= 0xFF60 or >= 0xFFE0 and <= 0xFFE6 or >= 0x1F300 and <= 0x1FAFF or >= 0x20000 and <= 0x3FFFD => 2,
        _ when Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.NonSpacingMark => 0,
        _ => 1,
    };

    /// <summary>Sempre tem o ponto de Editor.Programa, como o repositório do WinGet exige. Nunca começa por "-", que seria uma opção.</summary>
    [GeneratedRegex(@"^(?=.*[.…])[\p{L}\p{N}][\p{L}\p{N}_+\-]*(\.[\p{L}\p{N}_+\-]+)*\.?…?$")]
    private static partial Regex IdPattern();
}

using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace LauncherApp.Tests;

public class XamlResourceTests
{
    /// <summary>
    /// Um &lt;sys:String&gt; vazio compila, mas derruba o app quando o recurso é usado (String não tem construtor padrão).
    /// Para texto vazio: &lt;x:Static x:Key="..." Member="sys:String.Empty" /&gt;.
    /// </summary>
    [Fact]
    public void No_xaml_declares_an_empty_string_resource()
    {
        var empty = XamlFiles().SelectMany(f => XDocument.Load(f).Descendants()
            .Where(e => e.Name.LocalName == "String" && string.IsNullOrWhiteSpace(e.Value))
            .Select(e => Path.GetFileName(f) + ": " + e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value));
        Assert.Empty(empty);
    }

    /// <summary>O leitor de tela lê o texto do botão. Só com um ícone ou "···", ele precisa de AutomationProperties.Name.</summary>
    [Fact]
    public void Buttons_without_text_have_a_name_for_screen_readers()
    {
        string[] buttons = ["Button", "ToggleButton", "RepeatButton"];
        var unnamed = XamlFiles().SelectMany(f => XDocument.Load(f, LoadOptions.SetLineInfo).Descendants()
            .Where(e => buttons.Contains(e.Name.LocalName))
            .Where(e => e.Attribute("AutomationProperties.Name") is null && !HasText(e.Attribute("Content")?.Value) && !e.Descendants().Any(d => HasText(d.Attribute("Text")?.Value)))
            .Where(e => !e.Ancestors().Any(a => a.Name.LocalName == "ControlTemplate")) // peças de um controle maior
            .Select(e => $"{Path.GetFileName(f)}:{((System.Xml.IXmlLineInfo)e).LineNumber}"));
        Assert.Empty(unnamed);

        static bool HasText(string? value) => value is not null && (value.StartsWith('{') || value.Any(char.IsLetter));
    }

    private static List<string> XamlFiles()
    {
        var files = Directory.GetFiles(AppFolder(), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();
        Assert.NotEmpty(files);
        return files;
    }

    internal static string AppFolder([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "src", "LauncherApp.App"));
}

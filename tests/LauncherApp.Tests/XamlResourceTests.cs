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
        var files = Directory.GetFiles(AppFolder(), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();
        Assert.NotEmpty(files);

        var empty = files.SelectMany(f => XDocument.Load(f).Descendants()
            .Where(e => e.Name.LocalName == "String" && string.IsNullOrWhiteSpace(e.Value))
            .Select(e => Path.GetFileName(f) + ": " + e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value));
        Assert.Empty(empty);
    }

    internal static string AppFolder([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "src", "LauncherApp.App"));
}

using System.Security.Cryptography;
using System.Text;
using LauncherApp.Core.Text;

namespace LauncherApp.Tests;

public class SecretTextTests
{
    // No app é a proteção do Windows; aqui, uma troca reversível basta.
    private static readonly SecretText Secret = new(b => b.Reverse().ToArray(), b => b.Reverse().ToArray());

    [Fact]
    public void Stored_text_does_not_show_the_secret_and_reads_back()
    {
        var stored = Secret.Protect("minha-chave");

        Assert.DoesNotContain("minha-chave", stored);
        Assert.DoesNotContain("minha-chave", Encoding.UTF8.GetString(Convert.FromBase64String(stored[SecretText.Prefix.Length..])));
        Assert.Equal("minha-chave", Secret.Read(stored));
    }

    [Fact]
    public void Key_saved_by_an_older_version_is_still_read() => Assert.Equal("abc123", Secret.Read("abc123"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("dpapi:isto não é base64")]
    public void Nothing_usable_reads_as_null(string? stored) => Assert.Null(Secret.Read(stored));

    [Fact]
    public void Key_protected_by_another_user_reads_as_null()
    {
        var other = new SecretText(b => b, _ => throw new CryptographicException("outro usuário"));

        Assert.Null(other.Read(other.Protect("abc")));
    }

    [Theory]
    [InlineData("""{ "SteamGridDbKey": "abc123" }""", true)]
    [InlineData("""{ "SteamGridDbKey": "dpapi:AAAA" }""", false)]
    [InlineData("""{ "SteamGridDbKey": null }""", false)]
    [InlineData("""{ "Language": "pt-BR" }""", false)]
    [InlineData("quebrado", false)]
    [InlineData("[]", false)]
    public void Finds_a_file_that_still_has_the_key_in_plain_text(string json, bool plain) =>
        Assert.Equal(plain, SecretText.IsPlainIn(json, "SteamGridDbKey"));
}

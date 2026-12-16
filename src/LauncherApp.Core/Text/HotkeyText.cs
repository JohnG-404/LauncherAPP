namespace LauncherApp.Core.Text;

/// <summary>Um atalho de teclado como "Ctrl+Alt+L": modificadores e o nome da tecla.</summary>
public sealed record Hotkey(bool Ctrl, bool Alt, bool Shift, bool Win, string Key)
{
    public override string ToString() => string.Join("+",
        new[] { Ctrl ? "Ctrl" : null, Alt ? "Alt" : null, Shift ? "Shift" : null, Win ? "Win" : null, Key }.Where(p => p is not null));
}

public static class HotkeyText
{
    /// <summary>
    /// Lê "Ctrl+Alt+L", "ctrl + shift + f1" etc. Exige pelo menos um modificador além de Shift,
    /// para não roubar uma tecla comum do sistema. Null se não for um atalho válido.
    /// </summary>
    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        bool ctrl = false, alt = false, shift = false, win = false;
        string? key = null;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl" or "control":
                    ctrl = true;
                    break;
                case "alt":
                    alt = true;
                    break;
                case "shift":
                    shift = true;
                    break;
                case "win" or "windows":
                    win = true;
                    break;
                default:
                    if (key is not null)
                    {
                        return null; // duas teclas comuns
                    }

                    key = raw.Length == 1 ? raw.ToUpperInvariant() : char.ToUpperInvariant(raw[0]) + raw[1..].ToLowerInvariant();
                    break;
            }
        }

        return key is null || !(ctrl || alt || win) ? null : new Hotkey(ctrl, alt, shift, win, key);
    }
}

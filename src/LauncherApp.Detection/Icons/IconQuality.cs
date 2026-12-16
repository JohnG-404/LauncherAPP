namespace LauncherApp.Detection.Icons;

/// <summary>Quão bom é o ícone local para o card.</summary>
public enum IconGrade
{
    /// <summary>Grande e próprio do app: fica.</summary>
    Good,

    /// <summary>Só existe em 16/32/48 px: no card vira um pontinho ou fica borrado.</summary>
    LowRes,

    /// <summary>Ícone padrão do Windows (exe sem ícone, dll, instalador).</summary>
    Generic,

    /// <summary>Não há ícone nenhum.</summary>
    None,
}

/// <summary>Medidas do ícone sem depender do Windows (testáveis).</summary>
public static class IconQuality
{
    /// <summary>Abaixo disso o ícone é pequeno demais para o card (que mostra uns 100 px, 200 px em tela 4K).</summary>
    public const int MinNativeSize = 64;

    /// <summary>Se o desenho firme ocupa menos que isto do quadrado, é um ícone pequeno dentro de uma moldura.</summary>
    public const double MinContentRatio = 0.45;

    /// <summary>
    /// Maior lado entre as imagens de um .ico (ICONDIR) ou de um grupo de ícones de .exe/.dll (GRPICONDIR).
    /// Os dois começam igual: reservado, tipo (1), quantidade e entradas com largura e altura no começo (0 = 256).
    /// </summary>
    /// <returns>0 se os bytes não são um ícone.</returns>
    public static int MaxIconSize(byte[] data, bool group)
    {
        if (data.Length < 6 || data[0] != 0 || data[1] != 0 || data[2] != 1 || data[3] != 0)
        {
            return 0;
        }

        var count = data[4] | (data[5] << 8);
        var entry = group ? 14 : 16;
        var max = 0;
        for (var i = 0; i < count; i++)
        {
            var at = 6 + (i * entry);
            if (at + entry > data.Length)
            {
                break;
            }

            var w = data[at] == 0 ? 256 : data[at];
            var h = data[at + 1] == 0 ? 256 : data[at + 1];
            max = Math.Max(max, Math.Min(w, h));
        }

        return max;
    }

    /// <summary>Lado do retângulo com pixels firmes (alfa &gt; 50%) dividido pelo lado da imagem.</summary>
    public static double ContentRatio(IconPixels image)
    {
        int minX = image.Width, minY = image.Height, maxX = -1, maxY = -1;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image.Bgra[(((y * image.Width) + x) * 4) + 3] > 128)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        if (maxX < 0)
        {
            return 0;
        }

        var side = Math.Max(image.Width, image.Height);
        return Math.Max(maxX - minX + 1, maxY - minY + 1) / (double)side;
    }

    /// <summary>
    /// Impressão digital grosseira (16x16, 4 bits por canal) para reconhecer os ícones padrão do Windows
    /// mesmo com pequenas diferenças de reamostragem.
    /// </summary>
    public static string Fingerprint(IconPixels image)
    {
        var small = IconFraming.Resize(image, 16);
        var chars = new char[small.Bgra.Length];
        for (var i = 0; i < small.Bgra.Length; i++)
        {
            chars[i] = "0123456789abcdef"[small.Bgra[i] >> 4];
        }

        return new string(chars);
    }

    /// <summary>Quantos pixels (de 0 a 1) diferem bastante entre duas impressões digitais.</summary>
    public static double Distance(string a, string b)
    {
        if (a.Length != b.Length || a.Length == 0)
        {
            return 1;
        }

        var diff = 0;
        for (var i = 0; i < a.Length; i += 4)
        {
            for (var c = 0; c < 4; c++)
            {
                if (Math.Abs(Hex(a[i + c]) - Hex(b[i + c])) > 2)
                {
                    diff++;
                    break;
                }
            }
        }

        return diff / (a.Length / 4.0);
    }

    private static int Hex(char c) => c <= '9' ? c - '0' : c - 'a' + 10;
}

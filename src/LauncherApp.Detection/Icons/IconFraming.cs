namespace LauncherApp.Detection.Icons;

/// <summary>Pixels de um ícone em BGRA (alfa normal, sem pré-multiplicar), linha a linha de cima para baixo.</summary>
public readonly record struct IconPixels(int Width, int Height, byte[] Bgra);

/// <summary>Ajustes de enquadramento do ícone, sem depender do Windows (testáveis).</summary>
public static class IconFraming
{
    /// <summary>Pixels com alfa até este valor contam como fundo ao recortar.</summary>
    private const byte AlphaThreshold = 12;

    /// <summary>
    /// Converte o bitmap do Windows (alfa pré-multiplicado). Se nenhum pixel tem alfa, o bitmap não tinha
    /// canal alfa e tudo é opaco.
    /// </summary>
    public static IconPixels FromPremultiplied(int width, int height, byte[] bgra)
    {
        var anyAlpha = false;
        for (var i = 3; i < bgra.Length; i += 4)
        {
            if (bgra[i] != 0)
            {
                anyAlpha = true;
                break;
            }
        }

        for (var i = 0; i < bgra.Length; i += 4)
        {
            var a = bgra[i + 3];
            if (!anyAlpha)
            {
                bgra[i + 3] = 255;
            }
            else if (a is > 0 and < 255)
            {
                bgra[i] = (byte)Math.Min(255, bgra[i] * 255 / a);
                bgra[i + 1] = (byte)Math.Min(255, bgra[i + 1] * 255 / a);
                bgra[i + 2] = (byte)Math.Min(255, bgra[i + 2] * 255 / a);
            }
        }

        return new IconPixels(width, height, bgra);
    }

    /// <summary>
    /// Recorta a borda transparente e centraliza num quadrado transparente.
    /// Assim um ícone de 48 px desenhado num canto de uma imagem de 256 px vira um ícone que ocupa a imagem toda.
    /// </summary>
    /// <returns>null se a imagem é toda transparente.</returns>
    public static IconPixels? TrimAndSquare(IconPixels image)
    {
        int minX = image.Width, minY = image.Height, maxX = -1, maxY = -1;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image.Bgra[(((y * image.Width) + x) * 4) + 3] > AlphaThreshold)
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
            return null;
        }

        var w = maxX - minX + 1;
        var h = maxY - minY + 1;
        var side = Math.Max(w, h);
        var offsetX = (side - w) / 2;
        var offsetY = (side - h) / 2;
        var output = new byte[side * side * 4];
        for (var y = 0; y < h; y++)
        {
            Array.Copy(image.Bgra, (((minY + y) * image.Width) + minX) * 4, output, (((offsetY + y) * side) + offsetX) * 4, w * 4);
        }

        return new IconPixels(side, side, output);
    }
}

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
        if (ContentBounds(image) is not var (minX, minY, w, h))
        {
            return null;
        }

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

    /// <summary>Retângulo do desenho, sem a borda transparente; null se a imagem é toda transparente.</summary>
    private static (int X, int Y, int Width, int Height)? ContentBounds(IconPixels image)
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

        return maxX < 0 ? null : (minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    /// <summary>
    /// Deixa uma imagem baixada no padrão do card: recorta a borda vazia, centraliza num quadrado,
    /// arredonda os cantos se for um quadrado opaco (ícone de site, foto), passa logo preta para branco e redimensiona para <paramref name="size"/>.
    /// </summary>
    /// <returns>null se a imagem é toda transparente.</returns>
    public static IconPixels? NormalizeForCard(IconPixels image, int size = 256)
    {
        if (TrimAndSquare(image) is not { } square)
        {
            return null;
        }

        // Logo largo (só texto) fica com faixas vazias em cima e embaixo; tudo bem, o card tem fundo.
        var resized = Resize(square, size);
        if (IsOpaqueSquare(resized))
        {
            return RoundCorners(resized, 0.18);
        }

        return IsBlackMark(resized) ? ToWhite(resized) : resized;
    }

    /// <summary>Logo de uma cor só, preta ou quase (GitHub, Rust): some no fundo escuro do card.</summary>
    public static bool IsBlackMark(IconPixels image)
    {
        int opaque = 0, dark = 0;
        for (var i = 0; i < image.Bgra.Length; i += 4)
        {
            if (image.Bgra[i + 3] < 200)
            {
                continue;
            }

            opaque++;
            if (Math.Max(image.Bgra[i], Math.Max(image.Bgra[i + 1], image.Bgra[i + 2])) < 64)
            {
                dark++;
            }
        }

        return opaque > 0 && dark >= opaque * 0.98;
    }

    /// <summary>A mesma forma em branco, como as marcas usam sobre fundo escuro.</summary>
    private static IconPixels ToWhite(IconPixels image)
    {
        var output = (byte[])image.Bgra.Clone();
        for (var i = 0; i < output.Length; i += 4)
        {
            output[i] = output[i + 1] = output[i + 2] = 255;
        }

        return image with { Bgra = output };
    }

    /// <summary>
    /// A borda inteira é opaca: é um quadrado cheio, não um desenho recortado. Só os cantos não bastam:
    /// o logo da Microsoft tem os quatro cantos opacos e um vão no meio.
    /// </summary>
    public static bool IsOpaqueSquare(IconPixels image)
    {
        int w = image.Width, h = image.Height;
        bool Opaque(int x, int y) => image.Bgra[(((y * w) + x) * 4) + 3] >= 250;
        for (var x = 0; x < w; x++)
        {
            if (!Opaque(x, 0) || !Opaque(x, h - 1))
            {
                return false;
            }
        }

        for (var y = 0; y < h; y++)
        {
            if (!Opaque(0, y) || !Opaque(w - 1, y))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Largura dividida pela altura do desenho, sem a borda transparente; 0 se a imagem é toda transparente.
    /// Acima de <see cref="WideRatio"/> costuma ser o nome da marca escrito, que no card vira uma tira fina.
    /// </summary>
    public static double ContentAspect(IconPixels image) =>
        ContentBounds(image) is var (_, _, w, h) ? w / (double)h : 0;

    public const double WideRatio = 1.8;

    /// <summary>Cantos arredondados (raio como fração do lado), com borda suavizada.</summary>
    public static IconPixels RoundCorners(IconPixels image, double radiusFraction)
    {
        var output = (byte[])image.Bgra.Clone();
        var r = Math.Min(image.Width, image.Height) * radiusFraction;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                // distância até o centro do arco do canto mais próximo
                var cx = x + 0.5 < r ? r : x + 0.5 > image.Width - r ? image.Width - r : x + 0.5;
                var cy = y + 0.5 < r ? r : y + 0.5 > image.Height - r ? image.Height - r : y + 0.5;
                var d = Math.Sqrt(Math.Pow(x + 0.5 - cx, 2) + Math.Pow(y + 0.5 - cy, 2));
                var cover = Math.Clamp(r - d + 0.5, 0, 1);
                if (cover < 1)
                {
                    var i = (((y * image.Width) + x) * 4) + 3;
                    output[i] = (byte)(output[i] * cover);
                }
            }
        }

        return new IconPixels(image.Width, image.Height, output);
    }

    /// <summary>
    /// Redimensiona para um quadrado de <paramref name="size"/> (a imagem já deve ser quadrada).
    /// Reduz pela média da área e amplia de forma bilinear, sempre com alfa pré-multiplicado para não escurecer as bordas.
    /// </summary>
    public static IconPixels Resize(IconPixels image, int size)
    {
        if (image.Width == size && image.Height == size)
        {
            return image;
        }

        var output = new byte[size * size * 4];
        var sx = image.Width / (double)size;
        var sy = image.Height / (double)size;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                double b = 0, g = 0, r = 0, a = 0;
                if (sx > 1 || sy > 1)
                {
                    var x0 = (int)(x * sx);
                    var y0 = (int)(y * sy);
                    var x1 = Math.Max(x0 + 1, Math.Min(image.Width, (int)Math.Ceiling((x + 1) * sx)));
                    var y1 = Math.Max(y0 + 1, Math.Min(image.Height, (int)Math.Ceiling((y + 1) * sy)));
                    var n = 0;
                    for (var yy = y0; yy < y1; yy++)
                    {
                        for (var xx = x0; xx < x1; xx++)
                        {
                            Accumulate(image, xx, yy, 1, ref b, ref g, ref r, ref a);
                            n++;
                        }
                    }

                    b /= n;
                    g /= n;
                    r /= n;
                    a /= n;
                }
                else
                {
                    var fx = Math.Clamp(((x + 0.5) * sx) - 0.5, 0, image.Width - 1);
                    var fy = Math.Clamp(((y + 0.5) * sy) - 0.5, 0, image.Height - 1);
                    var ix = (int)fx;
                    var iy = (int)fy;
                    var tx = fx - ix;
                    var ty = fy - iy;
                    var ix1 = Math.Min(ix + 1, image.Width - 1);
                    var iy1 = Math.Min(iy + 1, image.Height - 1);
                    Accumulate(image, ix, iy, (1 - tx) * (1 - ty), ref b, ref g, ref r, ref a);
                    Accumulate(image, ix1, iy, tx * (1 - ty), ref b, ref g, ref r, ref a);
                    Accumulate(image, ix, iy1, (1 - tx) * ty, ref b, ref g, ref r, ref a);
                    Accumulate(image, ix1, iy1, tx * ty, ref b, ref g, ref r, ref a);
                }

                var o = ((y * size) + x) * 4;
                if (a > 0)
                {
                    output[o] = (byte)Math.Clamp(Math.Round(b / a * 255), 0, 255);
                    output[o + 1] = (byte)Math.Clamp(Math.Round(g / a * 255), 0, 255);
                    output[o + 2] = (byte)Math.Clamp(Math.Round(r / a * 255), 0, 255);
                }

                output[o + 3] = (byte)Math.Clamp(Math.Round(a), 0, 255);
            }
        }

        return new IconPixels(size, size, output);
    }

    private static void Accumulate(IconPixels image, int x, int y, double weight, ref double b, ref double g, ref double r, ref double a)
    {
        var i = ((y * image.Width) + x) * 4;
        var alpha = image.Bgra[i + 3] * weight;
        b += image.Bgra[i] * alpha / 255;
        g += image.Bgra[i + 1] * alpha / 255;
        r += image.Bgra[i + 2] * alpha / 255;
        a += alpha;
    }
}

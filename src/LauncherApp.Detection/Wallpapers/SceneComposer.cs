using System.Globalization;
using System.Text.Json;

namespace LauncherApp.Detection.Wallpapers;

/// <summary>
/// Monta a imagem parada de uma cena 2D: empilha as camadas do scene.json na posição, tamanho, giro e transparência
/// que o autor escolheu. Partículas, efeitos, textos e camadas que somam luz ficam de fora. Só memória: nada é gravado
/// nem executado, e os números do arquivo (feito por desconhecidos) são sempre conferidos.
/// </summary>
public static class SceneComposer
{
    private const int MaxLayers = 60;
    private const int MaxWidth = 2560;

    /// <summary>Abaixo disso a maior camada cobre pouco da tela: a cena é feita de efeitos e a montagem não ficaria parecida.</summary>
    private const double MinCoverage = 0.5;

    /// <param name="decode">Abre um PNG ou JPG guardado na textura (o Windows faz isso); null se não der.</param>
    public static SceneImage? Compose(string folder, Func<byte[], SceneImage?> decode, int maxWidth = MaxWidth)
    {
        try
        {
            return Compose(SceneFiles.Open(folder), decode, maxWidth);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException
            or ArgumentException or OverflowException or InvalidOperationException or FormatException)
        {
            return null; // pacote corrompido ou formato novo
        }
    }

    private static SceneImage? Compose(SceneFiles files, Func<byte[], SceneImage?> decode, int maxWidth)
    {
        using var scene = Json(files.Read("scene.json"));
        if (scene is null || Field(scene.RootElement, "general") is not { } general
            || Field(scene.RootElement, "objects") is not { ValueKind: JsonValueKind.Array } objects
            || Field(general, "orthogonalprojection") is not { ValueKind: JsonValueKind.Object } screen)
        {
            return null; // sem projeção ortogonal é cena 3D
        }

        double sw = Number(Field(screen, "width"), 0), sh = Number(Field(screen, "height"), 0);
        if (sw is < 16 or > 20000 || sh is < 16 or > 20000)
        {
            return null;
        }

        var scale = Math.Min(1, maxWidth / sw);
        int width = Math.Max(1, (int)Math.Round(sw * scale)), height = (int)Math.Round(sh * scale);
        if (height is < 1 or > 4096)
        {
            return null;
        }

        var canvas = new byte[width * height * 4];
        Fill(canvas, Color(Field(general, "clearcolor")) ?? (0, 0, 0));

        var byId = new Dictionary<string, JsonElement>();
        foreach (var o in objects.EnumerateArray())
        {
            if (Field(o, "id") is { ValueKind: JsonValueKind.Number } id)
            {
                byId.TryAdd(id.GetRawText(), o);
            }
        }

        var coverage = 0.0;
        var layers = 0;
        foreach (var o in objects.EnumerateArray())
        {
            if (layers >= MaxLayers)
            {
                break;
            }

            if (Text(Field(o, "image")) is not { } model || Math.Clamp(Number(Field(o, "alpha"), 1), 0, 1) is not (>= 0.01 and var alpha)
                || (layers > 0 && Number(Field(o, "colorBlendMode"), 0) != 0) // a primeira não tem com o que se misturar
                || Place(o, byId) is not { } place)
            {
                continue;
            }

            var tint = Color(Field(o, "color")) ?? (255, 255, 255);
            SceneImage? texture = null;
            var natural = (W: sw, H: sh);
            if (!model.EndsWith("solidlayer.json", StringComparison.OrdinalIgnoreCase))
            {
                texture = Texture(files, model, decode, out natural);
                if (texture is null)
                {
                    continue;
                }
            }

            var size = Pair(Field(o, "size"), natural);
            double w = size.X * place.ScaleX * scale, h = size.Y * place.ScaleY * scale;
            if (!double.IsFinite(w) || !double.IsFinite(h) || Math.Abs(w) is < 1 or > 1e5 || Math.Abs(h) is < 1 or > 1e5
                || !double.IsFinite(place.X) || !double.IsFinite(place.Y))
            {
                continue;
            }

            var align = Text(Field(o, "alignment")) ?? "center";
            var left = align.Contains("left", StringComparison.Ordinal) ? 0 : align.Contains("right", StringComparison.Ordinal) ? 1 : 0.5;
            var top = align.Contains("top", StringComparison.Ordinal) ? 0 : align.Contains("bottom", StringComparison.Ordinal) ? 1 : 0.5;
            Draw(canvas, width, height, texture, tint, alpha, place.X * scale, height - (place.Y * scale), w, h, left, top, place.Angle);
            layers++;
            if (texture is not null)
            {
                coverage = Math.Max(coverage, Math.Abs(w * h) / ((double)width * height));
            }
        }

        return coverage < MinCoverage ? null : new SceneImage(width, height, canvas, null);
    }

    /// <summary>modelo -> material -> primeira textura. Só materiais comuns (transparentes ou opacos).</summary>
    private static SceneImage? Texture(SceneFiles files, string model, Func<byte[], SceneImage?> decode, out (double W, double H) natural)
    {
        natural = default;
        using var m = Json(files.Read(model));
        using var material = m is null ? null : Json(files.Read(Text(Field(m.RootElement, "material"))));
        if (material is null || Field(material.RootElement, "passes") is not { ValueKind: JsonValueKind.Array } passes || passes.GetArrayLength() == 0)
        {
            return null; // camada só de efeito, com arquivos do próprio Wallpaper Engine
        }

        var pass = passes[0];
        if ("additive".Equals(Text(Field(pass, "blending")), StringComparison.OrdinalIgnoreCase)
            || Field(pass, "textures") is not { ValueKind: JsonValueKind.Array } textures || textures.GetArrayLength() == 0
            || Text(textures[0]) is not { } name || files.Read($"materials/{name}.tex") is not { } data
            || SceneArt.Decode(data) is not { } image)
        {
            return null;
        }

        if (image.Encoded is { } encoded)
        {
            // O arquivo pode ter sobra até a potência de 2; o tamanho útil é o do cabeçalho da textura.
            var useful = (image.Width, image.Height);
            image = decode(encoded);
            if (image?.Bgra is null)
            {
                return null;
            }

            if (useful.Width > 0 && useful.Height > 0 && (useful.Width < image.Width || useful.Height < image.Height))
            {
                image = SceneArt.Cropped(image, Math.Min(useful.Width, image.Width), Math.Min(useful.Height, image.Height));
            }
        }

        natural = (image.Width, image.Height);
        return image;
    }

    private readonly record struct Placement(double X, double Y, double ScaleX, double ScaleY, double Angle);

    /// <summary>Posição final, somando os grupos de fora; null se a camada ou um grupo está escondido. Na cena o y cresce para cima.</summary>
    private static Placement? Place(JsonElement o, Dictionary<string, JsonElement> byId)
    {
        if (!Visible(o))
        {
            return null;
        }

        var (x, y) = Pair(Field(o, "origin"), (0, 0));
        var (sx, sy) = Pair(Field(o, "scale"), (1, 1));
        var angle = Angle(o);
        for (var i = 0; i < 16 && Field(o, "parent") is { ValueKind: JsonValueKind.Number } id && byId.TryGetValue(id.GetRawText(), out var parent); i++)
        {
            o = parent;
            if (!Visible(o))
            {
                return null;
            }

            var (px, py) = Pair(Field(o, "origin"), (0, 0));
            var (psx, psy) = Pair(Field(o, "scale"), (1, 1));
            var pa = Angle(o);
            (x, y) = (x * psx, y * psy);
            (x, y) = (px + (x * Math.Cos(pa)) - (y * Math.Sin(pa)), py + (x * Math.Sin(pa)) + (y * Math.Cos(pa)));
            sx *= psx;
            sy *= psy;
            angle += pa;
        }

        return new Placement(x, y, sx, sy, angle);
    }

    /// <summary>Desenha uma camada (ou um retângulo liso, sem textura) por cima, com interpolação.</summary>
    private static void Draw(byte[] canvas, int width, int height, SceneImage? texture, (byte R, byte G, byte B) tint, double alpha,
        double cx, double cy, double w, double h, double left, double top, double angle)
    {
        // Reduz pela metade antes, enquanto a imagem for bem maior que o espaço: sem isso o resultado serrilha.
        while (texture is { Width: > 1, Height: > 1 } && texture.Width >= Math.Abs(w) * 2 && texture.Height >= Math.Abs(h) * 2)
        {
            texture = Half(texture);
        }

        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var (u, v) in new[] { (0.0, 0.0), (1, 0), (0, 1), (1, 1) })
        {
            double lx = (u - left) * w, ly = (v - top) * h;
            double x = cx + (lx * cos) + (ly * sin), y = cy - (lx * sin) + (ly * cos);
            (minX, maxX) = (Math.Min(minX, x), Math.Max(maxX, x));
            (minY, maxY) = (Math.Min(minY, y), Math.Max(maxY, y));
        }

        int x0 = (int)Math.Clamp(Math.Floor(minX), 0, width), x1 = (int)Math.Clamp(Math.Ceiling(maxX), 0, width);
        int y0 = (int)Math.Clamp(Math.Floor(minY), 0, height), y1 = (int)Math.Clamp(Math.Ceiling(maxY), 0, height);
        var px = texture?.Bgra;
        Parallel.For(y0, y1, y =>
        {
            for (var x = x0; x < x1; x++)
            {
                double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                var u = (((dx * cos) - (dy * sin)) / w) + left;
                var v = (((dx * sin) + (dy * cos)) / h) + top;
                if (u < 0 || u >= 1 || v < 0 || v >= 1)
                {
                    continue;
                }

                double b = 255, g = 255, r = 255, a = 255;
                if (px is not null)
                {
                    Sample(px, texture!.Width, texture.Height, u, v, out b, out g, out r, out a);
                }

                var k = a / 255 * alpha;
                if (k <= 0.002)
                {
                    continue;
                }

                var at = ((y * width) + x) * 4;
                canvas[at] = Over(canvas[at], b * tint.B / 255, k);
                canvas[at + 1] = Over(canvas[at + 1], g * tint.G / 255, k);
                canvas[at + 2] = Over(canvas[at + 2], r * tint.R / 255, k);
            }
        });
    }

    private static byte Over(byte under, double color, double k) => (byte)Math.Clamp((under * (1 - k)) + (color * k) + 0.5, 0, 255);

    /// <summary>Interpola os quatro vizinhos, com a cor pesada pela opacidade para não vazar o preto das bordas.</summary>
    private static void Sample(byte[] px, int w, int h, double u, double v, out double b, out double g, out double r, out double a)
    {
        double fx = Math.Clamp((u * w) - 0.5, 0, w - 1), fy = Math.Clamp((v * h) - 0.5, 0, h - 1);
        int ix = (int)fx, iy = (int)fy;
        double tx = fx - ix, ty = fy - iy;
        int jx = Math.Min(ix + 1, w - 1), jy = Math.Min(iy + 1, h - 1);
        b = g = r = a = 0;
        Add(px, ((iy * w) + ix) * 4, (1 - tx) * (1 - ty), ref b, ref g, ref r, ref a);
        Add(px, ((iy * w) + jx) * 4, tx * (1 - ty), ref b, ref g, ref r, ref a);
        Add(px, ((jy * w) + ix) * 4, (1 - tx) * ty, ref b, ref g, ref r, ref a);
        Add(px, ((jy * w) + jx) * 4, tx * ty, ref b, ref g, ref r, ref a);
        if (a > 0)
        {
            (b, g, r) = (b / a, g / a, r / a);
        }

        static void Add(byte[] px, int at, double weight, ref double b, ref double g, ref double r, ref double a)
        {
            var k = px[at + 3] * weight;
            b += px[at] * k;
            g += px[at + 1] * k;
            r += px[at + 2] * k;
            a += k;
        }
    }

    private static SceneImage Half(SceneImage image)
    {
        int w = image.Width / 2, h = image.Height / 2, stride = image.Width * 4;
        var source = image.Bgra!;
        var output = new byte[w * h * 4];
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * 2 * stride) + (x * 8);
                var o = ((y * w) + x) * 4;
                int a0 = source[i + 3], a1 = source[i + 7], a2 = source[i + stride + 3], a3 = source[i + stride + 7];
                var a = a0 + a1 + a2 + a3;
                if (a == 0)
                {
                    continue;
                }

                for (var c = 0; c < 3; c++)
                {
                    output[o + c] = (byte)(((source[i + c] * a0) + (source[i + 4 + c] * a1) + (source[i + stride + c] * a2) + (source[i + stride + 4 + c] * a3)) / a);
                }

                output[o + 3] = (byte)(a / 4);
            }
        });
        return new SceneImage(w, h, output, null);
    }

    private static void Fill(byte[] canvas, (byte R, byte G, byte B) color)
    {
        for (var i = 0; i < canvas.Length; i += 4)
        {
            canvas[i] = color.B;
            canvas[i + 1] = color.G;
            canvas[i + 2] = color.R;
            canvas[i + 3] = 255;
        }
    }

    // ---------- leitura tolerante: um campo pode ser o valor ou { "value": valor, "script": ... } ----------

    private static JsonDocument? Json(byte[]? data)
    {
        if (data is null)
        {
            return null;
        }

        var start = data is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0;
        try
        {
            return JsonDocument.Parse(data.AsMemory(start), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? Field(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v))
        {
            return null;
        }

        return v.ValueKind == JsonValueKind.Object && v.TryGetProperty("value", out var inner) ? inner : v;
    }

    private static bool Visible(JsonElement o) => Field(o, "visible") is not { ValueKind: JsonValueKind.False };

    private static double Angle(JsonElement o) => Numbers(Field(o, "angles")) is { Length: >= 3 } v ? v[2] : 0;

    private static string? Text(JsonElement? e) => e is { ValueKind: JsonValueKind.String } t ? t.GetString() : null;

    private static double Number(JsonElement? e, double fallback) => e switch
    {
        { ValueKind: JsonValueKind.Number } n when n.TryGetDouble(out var v) => v,
        { ValueKind: JsonValueKind.String } s when double.TryParse(s.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) => v,
        _ => fallback,
    };

    private static (double X, double Y) Pair(JsonElement? e, (double X, double Y) fallback) => Numbers(e) is { Length: >= 2 } v ? (v[0], v[1]) : fallback;

    private static (byte R, byte G, byte B)? Color(JsonElement? e)
    {
        static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return Numbers(e) is { Length: >= 3 } v ? (Byte(v[0]), Byte(v[1]), Byte(v[2])) : null;
    }

    /// <summary>"0.2 0.4 1" -> números; null se algum não for número.</summary>
    private static double[]? Numbers(JsonElement? e)
    {
        var parts = Text(e)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts is null)
        {
            return null;
        }

        var values = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) || !double.IsFinite(values[i]))
            {
                return null;
            }
        }

        return values;
    }
}

/// <summary>Os arquivos de uma cena pelo nome: de dentro do scene.pkg ou, nos projetos abertos, soltos na pasta.</summary>
internal sealed class SceneFiles
{
    private const int MaxFile = 256 * 1024 * 1024;
    private readonly string _folder;
    private readonly string _package;
    private readonly Dictionary<string, (int Offset, int Length)> _entries = new(StringComparer.OrdinalIgnoreCase);

    private SceneFiles(string folder)
    {
        _folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        _package = Path.Combine(_folder, "scene.pkg");
        if (!File.Exists(_package))
        {
            return;
        }

        using var stream = File.OpenRead(_package);
        foreach (var (name, offset, length) in SceneArt.ReadPackage(stream))
        {
            if (offset >= 0 && length is >= 0 and <= MaxFile && (long)offset + length <= stream.Length)
            {
                _entries.TryAdd(name.Replace('\\', '/'), (offset, length));
            }
        }
    }

    public static SceneFiles Open(string folder) => new(folder);

    public byte[]? Read(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        name = name.Replace('\\', '/');
        if (_entries.TryGetValue(name, out var entry))
        {
            return SceneArt.ReadRange(_package, entry.Offset, entry.Length);
        }

        // Nomes vêm do arquivo: nunca sair da pasta do papel de parede.
        var full = Path.GetFullPath(Path.Combine(_folder, name));
        return full.StartsWith(_folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && new FileInfo(full) is { Exists: true, Length: <= MaxFile } ? File.ReadAllBytes(full) : null;
    }
}

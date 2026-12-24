using System.Buffers.Binary;
using System.Text;

namespace LauncherApp.Detection.Wallpapers;

/// <summary>
/// Uma imagem já pronta para mostrar: ou pixels BGRA (32 bits, <see cref="Width"/> x <see cref="Height"/>),
/// ou os bytes de um PNG/JPG que o Windows decodifica (<see cref="Encoded"/>).
/// </summary>
public sealed record SceneImage(int Width, int Height, byte[]? Bgra, byte[]? Encoded);

/// <summary>
/// Tira a imagem de fundo em resolução total de um papel de parede do tipo cena. A prévia (preview.jpg/gif)
/// tem uns 512 px; a arte original fica nas texturas (.tex) dentro do scene.pkg ou na pasta materials.
/// Tudo é lido na memória e nada é gravado em disco: o conteúdo continua sendo de quem criou o papel de parede.
/// Formato descrito pelo projeto RePKG (MIT).
/// </summary>
public static class SceneArt
{
    private const int MaxSide = 16384;
    private const int MaxBytes = 512 * 1024 * 1024;

    /// <summary>Cabeçalho de uma textura: tamanho da imagem e se é animada.</summary>
    public sealed record TexInfo(string Name, int Width, int Height, bool Animated);

    /// <summary>
    /// A maior textura da cena, que quase sempre é o fundo. Devolve null se a cena não tiver nenhuma
    /// textura legível maior que <paramref name="minWidth"/>.
    /// </summary>
    public static SceneImage? Load(string folder, int minWidth = 640)
    {
        try
        {
            var textures = Textures(folder).ToList();
            foreach (var (info, read) in Rank(textures.Select(t => (t.Info, t.Read))))
            {
                if (info.Width < minWidth)
                {
                    break;
                }

                if (Decode(read()) is { } image)
                {
                    return image;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or EndOfStreamException or ArgumentException or OverflowException)
        {
            // pacote corrompido ou formato novo: fica a prévia
        }

        return null;
    }

    /// <summary>Ordena as candidatas: estáticas antes das animadas, depois a de maior área.</summary>
    public static IEnumerable<(TexInfo Info, T Item)> Rank<T>(IEnumerable<(TexInfo Info, T Item)> textures) =>
        textures
            .Where(t => t.Info.Width > 0 && t.Info.Height > 0)
            .OrderBy(t => t.Info.Animated)
            .ThenByDescending(t => (long)t.Info.Width * t.Info.Height);

    /// <summary>Lê um scene.pkg: lista (nome, início, tamanho) dos arquivos dentro.</summary>
    public static IReadOnlyList<(string Name, int Offset, int Length)> ReadPackage(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var magicLength = reader.ReadInt32();
        if (magicLength is <= 0 or > 32)
        {
            throw new InvalidDataException("scene.pkg sem cabeçalho");
        }

        var magic = Encoding.ASCII.GetString(reader.ReadBytes(magicLength));
        if (!magic.StartsWith("PKGV", StringComparison.Ordinal))
        {
            throw new InvalidDataException("scene.pkg desconhecido: " + magic);
        }

        var count = reader.ReadInt32();
        if (count is < 0 or > 100_000)
        {
            throw new InvalidDataException("scene.pkg com contagem inválida");
        }

        var entries = new List<(string, int, int)>(count);
        for (var i = 0; i < count; i++)
        {
            var nameLength = reader.ReadInt32();
            if (nameLength is < 0 or > 1024)
            {
                throw new InvalidDataException("scene.pkg com nome inválido");
            }

            var name = Encoding.UTF8.GetString(reader.ReadBytes(nameLength));
            entries.Add((name, reader.ReadInt32(), reader.ReadInt32()));
        }

        var dataStart = (int)stream.Position;
        return entries.Select(e => (e.Item1, dataStart + e.Item2, e.Item3)).ToList();
    }

    /// <summary>Lê só o cabeçalho de uma textura .tex (sem decodificar os pixels).</summary>
    public static TexInfo? ReadInfo(string name, byte[] data)
    {
        try
        {
            using var reader = new BinaryReader(new MemoryStream(data));
            var header = ReadHeader(reader);
            return header is null ? null : new TexInfo(name, header.Value.ImageWidth, header.Value.ImageHeight, header.Value.Animated);
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Decodifica a primeira imagem (mipmap maior) de uma textura .tex.</summary>
    public static SceneImage? Decode(byte[] data)
    {
        try
        {
            using var reader = new BinaryReader(new MemoryStream(data));
            if (ReadHeader(reader) is not { } header)
            {
                return null;
            }

            var container = ReadString(reader);
            var imageCount = reader.ReadInt32();
            if (imageCount < 1 || !container.StartsWith("TEXB", StringComparison.Ordinal) || !int.TryParse(container.AsSpan(4), out var version))
            {
                return null;
            }

            var imageFormat = -1; // FIF_UNKNOWN: pixels crus no formato do cabeçalho
            var isMp4 = false;
            if (version == 3)
            {
                imageFormat = reader.ReadInt32();
            }
            else if (version >= 4)
            {
                imageFormat = reader.ReadInt32();
                isMp4 = reader.ReadInt32() == 1;
            }

            if (isMp4)
            {
                return null; // textura de vídeo
            }

            if (reader.ReadInt32() < 1)
            {
                return null; // nenhum mipmap
            }

            var width = reader.ReadInt32();
            var height = reader.ReadInt32();
            var lz4 = false;
            var decompressedSize = 0;
            if (version >= 2)
            {
                lz4 = reader.ReadInt32() == 1;
                decompressedSize = reader.ReadInt32();
            }

            var size = reader.ReadInt32();
            if (width is <= 0 or > MaxSide || height is <= 0 or > MaxSide || size < 0 || size > reader.BaseStream.Length - reader.BaseStream.Position)
            {
                return null;
            }

            var bytes = reader.ReadBytes(size);
            if (lz4)
            {
                if (decompressedSize is <= 0 or > MaxBytes)
                {
                    return null;
                }

                bytes = Lz4Block(bytes, decompressedSize);
            }

            if (imageFormat != -1)
            {
                // A textura guarda um arquivo de imagem comum (PNG, JPG...).
                return new SceneImage(header.ImageWidth, header.ImageHeight, null, bytes);
            }

            var bgra = header.Format switch
            {
                0 => FromRgba(bytes, width, height),
                4 => Dxt(bytes, width, height, 5),
                6 => Dxt(bytes, width, height, 3),
                7 => Dxt(bytes, width, height, 1),
                8 => FromRg(bytes, width, height),
                9 => FromR(bytes, width, height),
                _ => null,
            };
            if (bgra is null)
            {
                return null;
            }

            // A textura pode ter sido aumentada para potência de 2: recorta o tamanho real da imagem.
            var w = Math.Clamp(header.ImageWidth > 0 ? header.ImageWidth : width, 1, width);
            var h = Math.Clamp(header.ImageHeight > 0 ? header.ImageHeight : height, 1, height);
            return new SceneImage(w, h, Crop(bgra, width, w, h), null);
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Descompressão de um bloco LZ4 (formato "block", sem moldura).</summary>
    public static byte[] Lz4Block(byte[] source, int outputSize)
    {
        var output = new byte[outputSize];
        int s = 0, d = 0;
        while (s < source.Length)
        {
            var token = source[s++];
            var literal = token >> 4;
            if (literal == 15)
            {
                byte b;
                do
                {
                    b = source[s++];
                    literal += b;
                }
                while (b == 255);
            }

            if (d + literal > outputSize || s + literal > source.Length)
            {
                throw new InvalidDataException("LZ4 inválido");
            }

            Buffer.BlockCopy(source, s, output, d, literal);
            s += literal;
            d += literal;
            if (s >= source.Length)
            {
                break; // a última sequência só tem literais
            }

            var offset = source[s] | (source[s + 1] << 8);
            s += 2;
            var match = (token & 15) + 4;
            if ((token & 15) == 15)
            {
                byte b;
                do
                {
                    b = source[s++];
                    match += b;
                }
                while (b == 255);
            }

            if (offset == 0 || offset > d || d + match > outputSize)
            {
                throw new InvalidDataException("LZ4 inválido");
            }

            for (var i = 0; i < match; i++, d++)
            {
                output[d] = output[d - offset]; // pode sobrepor: copia byte a byte
            }
        }

        return output;
    }

    /// <summary>Decodifica DXT1/DXT3/DXT5 (BC1/BC2/BC3) para BGRA.</summary>
    public static byte[] Dxt(byte[] data, int width, int height, int kind)
    {
        var output = new byte[checked(width * height * 4)];
        var blockSize = kind == 1 ? 8 : 16;
        var blocksX = (width + 3) / 4;
        var blocksY = (height + 3) / 4;
        Span<byte> colors = stackalloc byte[16];
        Span<byte> alphas = stackalloc byte[8];
        for (var by = 0; by < blocksY; by++)
        {
            for (var bx = 0; bx < blocksX; bx++)
            {
                var p = ((by * blocksX) + bx) * blockSize;
                if (p + blockSize > data.Length)
                {
                    return output;
                }

                var colorAt = kind == 1 ? p : p + 8;
                var c0 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(colorAt));
                var c1 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(colorAt + 2));
                Rgb565(c0, colors[..4]);
                Rgb565(c1, colors.Slice(4, 4));
                var opaqueMode = kind != 1 || c0 > c1;
                for (var i = 0; i < 3; i++)
                {
                    var a = colors[i];
                    var b = colors[4 + i];
                    colors[8 + i] = (byte)(opaqueMode ? ((2 * a) + b) / 3 : (a + b) / 2);
                    colors[12 + i] = (byte)(opaqueMode ? (a + (2 * b)) / 3 : 0);
                }

                colors[3] = colors[7] = colors[11] = 255;
                colors[15] = (byte)(opaqueMode ? 255 : 0);
                var indices = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(colorAt + 4));

                ulong alphaBits = 0;
                if (kind == 5)
                {
                    alphas[0] = data[p];
                    alphas[1] = data[p + 1];
                    for (var i = 2; i < 8; i++)
                    {
                        alphas[i] = alphas[0] > alphas[1]
                            ? (byte)((((8 - i) * alphas[0]) + ((i - 1) * alphas[1])) / 7)
                            : i < 6 ? (byte)((((6 - i) * alphas[0]) + ((i - 1) * alphas[1])) / 5) : (byte)(i == 6 ? 0 : 255);
                    }

                    for (var i = 0; i < 6; i++)
                    {
                        alphaBits |= (ulong)data[p + 2 + i] << (8 * i);
                    }
                }

                for (var y = 0; y < 4; y++)
                {
                    var py = (by * 4) + y;
                    if (py >= height)
                    {
                        break;
                    }

                    for (var x = 0; x < 4; x++)
                    {
                        var px = (bx * 4) + x;
                        if (px >= width)
                        {
                            continue;
                        }

                        var n = (y * 4) + x;
                        var ci = (int)((indices >> (2 * n)) & 3) * 4;
                        var o = ((py * width) + px) * 4;
                        output[o] = colors[ci + 2]; // B
                        output[o + 1] = colors[ci + 1]; // G
                        output[o + 2] = colors[ci]; // R
                        output[o + 3] = kind switch
                        {
                            3 => (byte)(((data[p + (n / 2)] >> (4 * (n % 2))) & 15) * 17),
                            5 => alphas[(int)((alphaBits >> (3 * n)) & 7)],
                            _ => colors[ci + 3],
                        };
                    }
                }
            }
        }

        return output;
    }

    private static void Rgb565(ushort c, Span<byte> rgba)
    {
        var r = (c >> 11) & 31;
        var g = (c >> 5) & 63;
        var b = c & 31;
        rgba[0] = (byte)((r << 3) | (r >> 2));
        rgba[1] = (byte)((g << 2) | (g >> 4));
        rgba[2] = (byte)((b << 3) | (b >> 2));
    }

    private static IEnumerable<(TexInfo Info, Func<byte[]> Read)> Textures(string folder)
    {
        var pkg = Path.Combine(folder, "scene.pkg");
        if (File.Exists(pkg))
        {
            var entries = new List<(TexInfo, Func<byte[]>)>();
            using (var stream = File.OpenRead(pkg))
            {
                foreach (var (name, offset, length) in ReadPackage(stream))
                {
                    if (!name.EndsWith(".tex", StringComparison.OrdinalIgnoreCase) || length < 64 || offset < 0 || (long)offset + length > stream.Length)
                    {
                        continue;
                    }

                    stream.Position = offset;
                    var head = new byte[Math.Min(length, 128)];
                    stream.ReadExactly(head);
                    if (ReadInfo(name, head) is { } info)
                    {
                        var (o, l) = (offset, length);
                        entries.Add((info, () => ReadRange(pkg, o, l)));
                    }
                }
            }

            foreach (var e in entries)
            {
                yield return e;
            }
        }

        var materials = Path.Combine(folder, "materials");
        if (Directory.Exists(materials))
        {
            foreach (var file in Directory.EnumerateFiles(materials, "*.tex", SearchOption.AllDirectories))
            {
                byte[] head;
                using (var stream = File.OpenRead(file))
                {
                    head = new byte[Math.Min(stream.Length, 128)];
                    stream.ReadExactly(head);
                }

                if (ReadInfo(file, head) is { } info)
                {
                    var path = file;
                    yield return (info, () => File.ReadAllBytes(path));
                }
            }
        }
    }

    internal static byte[] ReadRange(string file, int offset, int length)
    {
        using var stream = File.OpenRead(file);
        stream.Position = offset;
        var data = new byte[length];
        stream.ReadExactly(data);
        return data;
    }

    private static (int Format, int ImageWidth, int ImageHeight, bool Animated)? ReadHeader(BinaryReader reader)
    {
        if (ReadString(reader) != "TEXV0005" || ReadString(reader) != "TEXI0001")
        {
            return null;
        }

        var format = reader.ReadInt32();
        var flags = reader.ReadInt32();
        reader.ReadInt32(); // largura da textura
        reader.ReadInt32(); // altura da textura
        var imageWidth = reader.ReadInt32();
        var imageHeight = reader.ReadInt32();
        reader.ReadInt32();
        return (format, imageWidth, imageHeight, (flags & 4) != 0 || (flags & 32) != 0);
    }

    /// <summary>Texto terminado em zero.</summary>
    private static string ReadString(BinaryReader reader, int max = 16)
    {
        var builder = new StringBuilder();
        for (var i = 0; i <= max; i++)
        {
            var b = reader.ReadByte();
            if (b == 0)
            {
                return builder.ToString();
            }

            builder.Append((char)b);
        }

        throw new InvalidDataException("texto sem fim");
    }

    private static byte[]? FromRgba(byte[] data, int width, int height)
    {
        var n = width * height;
        if (data.Length < n * 4)
        {
            return null;
        }

        var output = new byte[n * 4];
        for (var i = 0; i < n; i++)
        {
            output[(i * 4) + 0] = data[(i * 4) + 2];
            output[(i * 4) + 1] = data[(i * 4) + 1];
            output[(i * 4) + 2] = data[i * 4];
            output[(i * 4) + 3] = data[(i * 4) + 3];
        }

        return output;
    }

    private static byte[]? FromRg(byte[] data, int width, int height)
    {
        var n = width * height;
        if (data.Length < n * 2)
        {
            return null;
        }

        var output = new byte[n * 4];
        for (var i = 0; i < n; i++)
        {
            var v = data[i * 2];
            output[(i * 4) + 0] = v;
            output[(i * 4) + 1] = v;
            output[(i * 4) + 2] = v;
            output[(i * 4) + 3] = data[(i * 2) + 1];
        }

        return output;
    }

    private static byte[]? FromR(byte[] data, int width, int height)
    {
        var n = width * height;
        if (data.Length < n)
        {
            return null;
        }

        var output = new byte[n * 4];
        for (var i = 0; i < n; i++)
        {
            output[(i * 4) + 0] = output[(i * 4) + 1] = output[(i * 4) + 2] = data[i];
            output[(i * 4) + 3] = 255;
        }

        return output;
    }

    internal static SceneImage Cropped(SceneImage image, int w, int h) => new(w, h, Crop(image.Bgra!, image.Width, w, h), null);

    private static byte[] Crop(byte[] bgra, int stride, int w, int h)
    {
        if (w == stride && bgra.Length == w * h * 4)
        {
            return bgra;
        }

        var output = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            Buffer.BlockCopy(bgra, y * stride * 4, output, y * w * 4, w * 4);
        }

        return output;
    }
}

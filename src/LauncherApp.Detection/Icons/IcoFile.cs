using System.Buffers.Binary;

namespace LauncherApp.Detection.Icons;

/// <summary>Atalhos e a barra de tarefas só aceitam .ico: embrulha um PNG, que o formato aceita desde o Windows Vista.</summary>
public static class IcoFile
{
    private const int HeaderLength = 22;
    private const int MaxSize = 256;
    private static readonly byte[] PngStart = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <returns>Null se não é um PNG de até 256 x 256.</returns>
    public static byte[]? FromPng(byte[] png)
    {
        if (png.Length < 24 || !png.AsSpan(0, PngStart.Length).SequenceEqual(PngStart))
        {
            return null;
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        if (width is < 1 or > MaxSize || height is < 1 or > MaxSize)
        {
            return null;
        }

        var ico = new byte[HeaderLength + png.Length];
        ico[2] = 1; // ícone
        ico[4] = 1; // uma imagem
        ico[6] = (byte)width; // 256 vira 0, como o formato pede
        ico[7] = (byte)height;
        ico[10] = 1; // planos
        ico[12] = 32; // bits por pixel
        BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(14), png.Length);
        BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(18), HeaderLength);
        png.CopyTo(ico, HeaderLength);
        return ico;
    }
}

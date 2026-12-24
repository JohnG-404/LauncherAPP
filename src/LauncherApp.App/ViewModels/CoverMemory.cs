using System.Windows.Media;

namespace LauncherApp.App.ViewModels;

/// <summary>
/// As últimas capas usadas, prontas para voltar à tela sem ler o disco. Cada uma ocupa perto de 1 MB: guardar todas custava
/// centenas de MB numa biblioteca grande. As que estão na tela continuam vivas mesmo fora daqui, seguras pelos próprios cards.
/// </summary>
internal static class CoverMemory
{
    public const int Limit = 100;

    private static readonly LinkedList<ImageSource> Recent = new();
    private static readonly Dictionary<ImageSource, LinkedListNode<ImageSource>> Nodes = [];

    /// <summary>Só na thread da interface.</summary>
    public static void Keep(ImageSource image)
    {
        if (Nodes.TryGetValue(image, out var node))
        {
            Recent.Remove(node);
            Recent.AddLast(node);
            return;
        }

        Nodes[image] = Recent.AddLast(image);
        if (Recent.Count > Limit)
        {
            Nodes.Remove(Recent.First!.Value);
            Recent.RemoveFirst();
        }
    }
}

/// <summary>Uma imagem que sai da memória quando não está na tela nem entre as últimas usadas; pedida de novo, é refeita.</summary>
internal sealed class CoverSlot
{
    private WeakReference<ImageSource>? _image;
    private bool _none;

    /// <summary>Já se sabe a resposta, sem ler nada: a imagem está na memória ou não existe.</summary>
    public bool IsReady => _none || _image?.TryGetTarget(out _) == true;

    public ImageSource? Get(Func<ImageSource?> make)
    {
        if (_none)
        {
            return null;
        }

        if (_image?.TryGetTarget(out var image) != true || image is null)
        {
            return Set(make());
        }

        CoverMemory.Keep(image);
        return image;
    }

    public ImageSource? Set(ImageSource? image)
    {
        _none = image is null;
        _image = image is null ? null : new WeakReference<ImageSource>(image);
        if (image is not null)
        {
            CoverMemory.Keep(image);
        }

        return image;
    }

    public void Clear() => (_image, _none) = (null, false);
}

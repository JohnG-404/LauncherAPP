using System.IO;
using System.Net;
using System.Net.Http;

namespace LauncherApp.App.Services;

/// <summary>
/// Uma busca de arte em várias fontes. Lembra se alguma não respondeu: nesse caso, não achar nada não quer dizer
/// que não existe, e a busca deve ser refeita.
/// </summary>
public sealed class ArtRun(CancellationToken token)
{
    public CancellationToken Token { get; } = token;

    /// <summary>Faltou internet, ou uma fonte falhou ou pediu para esperar.</summary>
    public bool Incomplete { get; private set; }

    public void Check(HttpResponseMessage response)
    {
        if ((int)response.StatusCode >= 500 || response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout)
        {
            Incomplete = true;
        }
    }

    public void Failed(Exception error)
    {
        if (error is HttpRequestException or TaskCanceledException or IOException)
        {
            Incomplete = true;
        }
    }
}

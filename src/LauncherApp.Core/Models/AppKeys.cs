namespace LauncherApp.Core.Models;

public static class AppKeys
{
    public static string For(AppSource source, string sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return $"{source.ToString().ToLowerInvariant()}:{sourceId.Trim().ToLowerInvariant()}";
    }
}

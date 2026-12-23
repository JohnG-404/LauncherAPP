using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace LauncherApp.Data;

public enum LibraryHealth
{
    Ok,

    /// <summary>Não há banco, ou o arquivo está vazio: instalação nova, ou o arquivo sumiu.</summary>
    Missing,

    Damaged,
}

public sealed record StoredBackup(string File, BackupInfo Info);

/// <summary>
/// O backup que o app faz sozinho uma vez por dia, na subpasta "backups", e a volta dele quando a biblioteca é danificada.
/// Vai sem as imagens, que continuam na pasta de dados: por isso é pequeno e só serve bem neste computador.
/// </summary>
public sealed partial class AutoBackup(string dataDir)
{
    private const string DateFormat = "yyyy-MM-dd-HHmmss";
    private const int KeepDaily = 7;
    private const int KeepWeekly = 4;
    private static readonly TimeSpan Every = TimeSpan.FromHours(24);

    /// <summary>Folga para quem abre o app todo dia na mesma hora.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromHours(2);

    private readonly string _database = Path.Combine(dataDir, "library.db");

    public static string FolderIn(string dataDir) => Path.Combine(dataDir, "backups");

    private string Folder => FolderIn(dataDir);

    /// <summary>Faz o backup, se já passou um dia do último e a biblioteca tem algo.</summary>
    /// <returns>True se fez.</returns>
    public bool Run(string appVersion, DateTimeOffset now)
    {
        Directory.CreateDirectory(Folder);
        if (Own().Any(b => b.At <= now.UtcDateTime && now.UtcDateTime - b.At < Every - Slack) || IsEmpty())
        {
            return false;
        }

        // Conferido antes de aparecer: um banco danificado não pode ocupar o lugar de um backup bom.
        var file = Path.Combine(Folder, "automatico-" + now.UtcDateTime.ToString(DateFormat, CultureInfo.InvariantCulture) + ".zip");
        var candidate = file + ".novo";
        try
        {
            new LibraryBackup(dataDir).Create(candidate, appVersion, now, images: false);
            LibraryBackup.Read(candidate);
            File.Move(candidate, file, overwrite: true);
        }
        finally
        {
            File.Delete(candidate);
        }

        DeleteOld();
        return true;
    }

    /// <summary>O backup mais novo que abre, automático ou feito antes de uma restauração. Null se não há nenhum.</summary>
    public StoredBackup? FindLatest()
    {
        if (!Directory.Exists(Folder))
        {
            return null;
        }

        foreach (var file in new DirectoryInfo(Folder).GetFiles("*.zip").OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name, StringComparer.Ordinal))
        {
            try
            {
                if (LibraryBackup.Read(file.FullName) is { Items: > 0 } info)
                {
                    return new StoredBackup(file.FullName, info);
                }
            }
            catch (Exception ex) when (ex is BackupException or IOException or UnauthorizedAccessException)
            {
                // estragado, ou de uma versão mais nova: tenta o anterior
            }
        }

        return null;
    }

    /// <summary>
    /// Troca a biblioteca pela do backup. As preferências ficam como estão, e o arquivo danificado é guardado. Só na
    /// abertura, antes de alguém usar o banco.
    /// </summary>
    public void Restore(string backup, DateTimeOffset now)
    {
        new LibraryBackup(dataDir).Stage(backup, libraryOnly: true); // confere tudo antes de mexer no que existe
        SetAside(now);
        LibraryBackup.ApplyPending(dataDir);
    }

    /// <summary>Guarda o banco danificado com outro nome; o app começa um novo.</summary>
    /// <returns>Onde ele ficou.</returns>
    public string SetAside(DateTimeOffset now)
    {
        var kept = Path.Combine(dataDir, "library-danificada-" + now.UtcDateTime.ToString(DateFormat, CultureInfo.InvariantCulture) + ".db");
        foreach (var part in new[] { "-wal", "-shm", "" }.Where(p => File.Exists(_database + p)))
        {
            File.Move(_database + part, kept + part, overwrite: true);
        }

        return kept;
    }

    private bool IsEmpty() => new LibraryRepository(_database).GetAll().Count == 0;

    /// <summary>Só os que o app fez sozinho; o que o usuário puser na pasta não conta e não é apagado.</summary>
    private List<(string File, DateTime At)> Own() => Directory.GetFiles(Folder, "automatico-*.zip")
        .Select(f => (File: f, Match: OwnName().Match(Path.GetFileName(f))))
        .Where(f => f.Match.Success)
        .Select(f => (f.File, At: DateTime.TryParseExact(f.Match.Groups[1].Value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : DateTime.MinValue))
        .OrderByDescending(f => f.At)
        .ToList();

    /// <summary>Ficam os 7 mais novos e, antes deles, o mais novo de cada uma de 4 semanas: um estrago notado tarde ainda tem volta.</summary>
    private void DeleteOld()
    {
        var own = Own();
        var weekly = own.Skip(KeepDaily).GroupBy(b => b.At.Ticks / TimeSpan.TicksPerDay / 7).Take(KeepWeekly).Select(g => g.First().File);
        var keep = own.Take(KeepDaily).Select(b => b.File).Concat(weekly).ToHashSet();
        foreach (var (file, _) in own.Where(b => !keep.Contains(b.File)))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // em uso: sai no próximo
            }
        }
    }

    [GeneratedRegex(@"^automatico-(\d{4}-\d{2}-\d{2}-\d{6})\.zip$")]
    private static partial Regex OwnName();
}

using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dapper;
using Microsoft.Data.Sqlite;

namespace LauncherApp.Data;

public sealed record BackupInfo(DateTimeOffset CreatedAt, string AppVersion, int Items);

public enum BackupProblem
{
    /// <summary>O arquivo não é um backup do LauncherAPP, ou está estragado.</summary>
    NotABackup,

    /// <summary>Feito por uma versão mais nova do app, que esta não sabe ler.</summary>
    Newer,
}

public sealed class BackupException(BackupProblem problem, Exception? inner = null) : Exception(problem.ToString(), inner)
{
    public BackupProblem Problem => problem;
}

/// <summary>
/// Backup da biblioteca num .zip: o banco, as preferências e as imagens em uso. A chave do SteamGridDB fica de fora,
/// porque o arquivo pode ser copiado para qualquer lugar.
/// Restaurar tem duas etapas: <see cref="Stage"/> confere e prepara tudo numa pasta à parte, com o app aberto;
/// <see cref="ApplyPending"/> troca os arquivos na abertura seguinte, antes de alguém usá-los.
/// </summary>
public sealed class LibraryBackup(string dataDir)
{
    private const int Format = 1;
    private const string ManifestName = "backup.json";
    private const string DatabaseName = "library.db";
    private const string SettingsName = "settings.json";
    private const string FilesPrefix = "files/";
    private const string KeyProperty = "SteamGridDbKey";
    private static readonly string[] ImageFolders = ["icons", "covers", "webart", "media"];

    private static readonly (string Table, string Column)[] PathColumns =
    [
        ("apps", "icon_path"), ("app_prefs", "custom_icon"), ("app_prefs", "cover_path"), ("app_prefs", "web_icon"), ("web_art", "path"),
    ];

    private sealed record Manifest(int Format, string AppVersion, DateTimeOffset CreatedAt, string DataDir);

    /// <summary>Grava o backup. O arquivo só aparece no destino quando está completo.</summary>
    /// <param name="images">False deixa as imagens de fora (backup automático, que fica junto delas).</param>
    public void Create(string zipPath, string appVersion, DateTimeOffset now, bool images = true)
    {
        var temp = Directory.CreateTempSubdirectory("launcherapp-backup-").FullName;
        var partial = zipPath + ".tmp";
        try
        {
            // Cópia consistente mesmo com o app gravando.
            var database = Path.Combine(temp, DatabaseName);
            using (var db = Open(Path.Combine(dataDir, DatabaseName)))
            {
                db.Execute("VACUUM INTO @Path", new { Path = database });
            }

            using (var db = Open(database))
            {
                db.Execute("DELETE FROM play_sessions"); // só valem para o que está rodando agora
            }

            var used = new LibraryRepository(database).GetImagePaths().ToList();
            var settings = ReadObject(Path.Combine(dataDir, SettingsName));
            if (settings is not null)
            {
                settings.Remove(KeyProperty);
                MapStrings(settings, text =>
                {
                    used.Add(text);
                    return text;
                });
            }

            File.Delete(partial);
            using (var zip = ZipFile.Open(partial, ZipArchiveMode.Create))
            {
                WriteText(zip, ManifestName, JsonSerializer.Serialize(new Manifest(Format, appVersion, now, dataDir)));
                zip.CreateEntryFromFile(database, DatabaseName);
                if (settings is not null)
                {
                    WriteText(zip, SettingsName, settings.ToJsonString());
                }

                var names = (images ? used : []).Select(i => Inside(i, dataDir)).OfType<string>().Select(r => r.Replace('\\', '/')).Where(IsImage);
                foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var file = Path.Combine([dataDir, .. name.Split('/')]);
                    if (File.Exists(file))
                    {
                        zip.CreateEntryFromFile(file, FilesPrefix + name, CompressionLevel.NoCompression); // já são comprimidas
                    }
                }
            }

            File.Move(partial, zipPath, overwrite: true);
        }
        finally
        {
            File.Delete(partial);
            Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>Confere o arquivo e diz o que há nele.</summary>
    /// <exception cref="BackupException">Não é um backup que esta versão possa restaurar.</exception>
    public static BackupInfo Read(string zipPath)
    {
        var temp = Directory.CreateTempSubdirectory("launcherapp-backup-").FullName;
        try
        {
            return Extract(zipPath, temp).Info;
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>Prepara a restauração, que acontece na próxima abertura. Até lá nada muda.</summary>
    /// <exception cref="BackupException">Não é um backup que esta versão possa restaurar.</exception>
    /// <param name="libraryOnly">Só a biblioteca: as preferências atuais ficam.</param>
    public void Stage(string zipPath, bool libraryOnly = false)
    {
        var partial = PendingDir(dataDir) + ".partial";
        DeleteDir(partial);
        try
        {
            Directory.CreateDirectory(partial);
            var (_, from) = Extract(zipPath, partial);
            RelocateDatabase(Path.Combine(partial, DatabaseName), from);

            var settingsFile = Path.Combine(partial, SettingsName);
            if (!libraryOnly && ReadObject(settingsFile) is { } settings)
            {
                MapStrings(settings, text => Relocate(text, from));

                // A chave é protegida para esta conta do Windows: fica a que já está aqui.
                if (ReadObject(Path.Combine(dataDir, SettingsName))?[KeyProperty] is { } key)
                {
                    settings[KeyProperty] = key.DeepClone();
                }

                File.WriteAllText(settingsFile, settings.ToJsonString());
            }
            else
            {
                File.Delete(settingsFile);
            }

            DeleteDir(PendingDir(dataDir));
            Directory.Move(partial, PendingDir(dataDir)); // a partir daqui a preparação está completa
        }
        finally
        {
            DeleteDir(partial);
        }
    }

    /// <summary>
    /// Chamado na abertura, antes de ler qualquer arquivo. Se for interrompido, a próxima abertura faz de novo.
    /// </summary>
    /// <returns>True se havia uma restauração preparada.</returns>
    public static bool ApplyPending(string dataDir)
    {
        var pending = PendingDir(dataDir);
        if (!Directory.Exists(pending))
        {
            return false;
        }

        foreach (var folder in ImageFolders.Where(f => Directory.Exists(Path.Combine(pending, f))))
        {
            Directory.CreateDirectory(Path.Combine(dataDir, folder));
            foreach (var file in Directory.EnumerateFiles(Path.Combine(pending, folder)))
            {
                File.Copy(file, Path.Combine(dataDir, folder, Path.GetFileName(file)), overwrite: true);
            }
        }

        if (File.Exists(Path.Combine(pending, SettingsName)))
        {
            File.Copy(Path.Combine(pending, SettingsName), Path.Combine(dataDir, SettingsName), overwrite: true);
        }

        // O registro de gravações do banco antigo não pode ser aplicado ao novo.
        var database = Path.Combine(dataDir, DatabaseName);
        File.Delete(database + "-wal");
        File.Delete(database + "-shm");
        File.Copy(Path.Combine(pending, DatabaseName), database, overwrite: true);
        DeleteDir(pending);
        return true;
    }

    private static string PendingDir(string dataDir) => Path.Combine(dataDir, "restore");

    /// <summary>Extrai só o que um backup tem: o banco, as preferências e arquivos direto nas pastas de imagens.</summary>
    private static (BackupInfo Info, string DataDir) Extract(string zipPath, string target)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var entry = zip.GetEntry(ManifestName) ?? throw new BackupException(BackupProblem.NotABackup);
            Manifest manifest;
            using (var stream = entry.Open())
            {
                manifest = JsonSerializer.Deserialize<Manifest>(stream) ?? throw new BackupException(BackupProblem.NotABackup);
            }

            if (manifest.Format > Format)
            {
                throw new BackupException(BackupProblem.Newer);
            }

            var database = Path.Combine(target, DatabaseName);
            (zip.GetEntry(DatabaseName) ?? throw new BackupException(BackupProblem.NotABackup)).ExtractToFile(database);
            zip.GetEntry(SettingsName)?.ExtractToFile(Path.Combine(target, SettingsName));
            foreach (var file in zip.Entries.Where(e => e.FullName.StartsWith(FilesPrefix, StringComparison.Ordinal) && IsImage(e.FullName[FilesPrefix.Length..])))
            {
                var path = Path.Combine([target, .. file.FullName[FilesPrefix.Length..].Split('/')]);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                file.ExtractToFile(path, overwrite: true);
            }

            using var db = Open(database);
            if (db.ExecuteScalar<long>("PRAGMA user_version") > LibraryRepository.SchemaVersion)
            {
                throw new BackupException(BackupProblem.Newer);
            }

            if (db.ExecuteScalar<string>("PRAGMA quick_check") != "ok" || string.IsNullOrEmpty(manifest.DataDir))
            {
                throw new BackupException(BackupProblem.NotABackup);
            }

            return (new BackupInfo(manifest.CreatedAt, manifest.AppVersion, db.ExecuteScalar<int>("SELECT COUNT(*) FROM apps")), manifest.DataDir);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or SqliteException)
        {
            throw new BackupException(BackupProblem.NotABackup, ex);
        }
    }

    /// <summary>"covers/a.jpg": uma das pastas de imagens e um nome simples, sem subpastas nem "..".</summary>
    private static bool IsImage(string name) =>
        name.Split('/') is [var folder, var file] && ImageFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)
        && file.Length > 0 && file is not ("." or "..") && file.IndexOfAny(['\\', ':']) < 0;

    private void RelocateDatabase(string database, string from)
    {
        using var db = Open(database);
        using var tx = db.BeginTransaction();
        foreach (var (table, column) in PathColumns)
        {
            var paths = db.Query<string>($"SELECT DISTINCT {column} FROM {table} WHERE {column} <> ''", transaction: tx).ToList();
            db.Execute($"UPDATE {table} SET {column} = @New WHERE {column} = @Old", paths.Select(p => new { Old = p, New = Relocate(p, from) }), tx);
        }

        tx.Commit();
    }

    /// <summary>Um caminho da pasta de dados de onde o backup veio passa a apontar para a daqui; o resto fica igual.</summary>
    private string Relocate(string text, string from) =>
        Inside(text, from) is { } rest ? Path.Combine([dataDir, .. rest.Split('\\', '/')]) : text;

    /// <summary>O caminho relativo, se <paramref name="path"/> está dentro da pasta.</summary>
    private static string? Inside(string path, string folder)
    {
        var root = folder.TrimEnd('\\', '/');
        return path.Length > root.Length + 1 && path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && path[root.Length] is '\\' or '/'
            ? path[(root.Length + 1)..]
            : null;
    }

    private static void MapStrings(JsonNode node, Func<string, string> map)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, value) in obj.ToList())
                {
                    if (AsText(value) is { } text)
                    {
                        obj[name] = map(text);
                    }
                    else if (value is not null)
                    {
                        MapStrings(value, map);
                    }
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (AsText(array[i]) is { } text)
                    {
                        array[i] = map(text);
                    }
                    else if (array[i] is { } value)
                    {
                        MapStrings(value, map);
                    }
                }

                break;
        }

        static string? AsText(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
    }

    private static JsonObject? ReadObject(string path)
    {
        try
        {
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null;
        }
        catch (JsonException)
        {
            return null; // preferências estragadas: o app abre com as padrão
        }
    }

    private static void WriteText(ZipArchive zip, string name, string text)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(text);
    }

    private static void DeleteDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }
}

using System.Globalization;
using Dapper;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using Microsoft.Data.Sqlite;

namespace LauncherApp.Data;

public sealed record ApplyScanResult(int Added, int Updated, int MarkedMissing, int Removed);

/// <summary>
/// A biblioteca em SQLite. Guarda o que foi detectado (tabela apps) separado do que o usuário
/// personalizou (app_prefs), para um reescaneamento nunca apagar favoritos ou nomes próprios.
/// </summary>
public sealed class LibraryRepository(string databasePath)
{
    private const int SchemaVersion = 1;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherAPP", "library.db");

    public void Initialize()
    {
        if (Path.GetDirectoryName(databasePath) is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
        }

        using var db = Open();
        var version = db.ExecuteScalar<long>("PRAGMA user_version");
        if (version >= SchemaVersion)
        {
            return;
        }

        db.Execute("""
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS apps (
                key           TEXT PRIMARY KEY,
                source        TEXT NOT NULL,
                source_id     TEXT NOT NULL,
                name          TEXT NOT NULL,
                kind          TEXT NOT NULL,
                publisher     TEXT,
                version       TEXT,
                install_path  TEXT,
                exe_path      TEXT,
                launch_uri    TEXT,
                uninstall_cmd TEXT,
                origin_uri    TEXT,
                icon_source   TEXT,
                icon_path     TEXT,
                size_bytes    INTEGER,
                installed_at  TEXT,
                first_seen_at TEXT NOT NULL,
                last_seen_at  TEXT NOT NULL,
                missing       INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS app_prefs (
                app_key       TEXT PRIMARY KEY,
                favorite      INTEGER NOT NULL DEFAULT 0,
                hidden        INTEGER NOT NULL DEFAULT 0,
                custom_name   TEXT,
                custom_icon   TEXT,
                kind_override TEXT,
                launch_args   TEXT
            );

            CREATE TABLE IF NOT EXISTS collections (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                name       TEXT NOT NULL,
                sort_order INTEGER NOT NULL DEFAULT 0,
                icon       TEXT
            );

            CREATE TABLE IF NOT EXISTS collection_items (
                collection_id INTEGER NOT NULL REFERENCES collections(id) ON DELETE CASCADE,
                app_key       TEXT NOT NULL,
                sort_order    INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (collection_id, app_key)
            );
            """);
        db.Execute($"PRAGMA user_version = {SchemaVersion}");
    }

    public IReadOnlyList<LibraryItem> GetAll()
    {
        using var db = Open();
        return db.Query<Row>("""
                SELECT a.*, p.favorite, p.hidden, p.custom_name, p.kind_override
                FROM apps a LEFT JOIN app_prefs p ON p.app_key = a.key
                ORDER BY a.name COLLATE NOCASE
                """)
            .Select(ToItem)
            .ToList();
    }

    /// <summary>
    /// Grava o resultado de um escaneamento. Itens que sumiram ficam marcados como ausentes por um ciclo;
    /// se continuarem sumidos no escaneamento seguinte, saem da biblioteca.
    /// </summary>
    public ApplyScanResult ApplyScan(IReadOnlyList<AppEntry> entries, DateTimeOffset now)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();

        var existing = db.Query<(string Key, long Missing)>("SELECT key, missing FROM apps", transaction: tx)
            .ToDictionary(r => r.Key, r => r.Missing, StringComparer.Ordinal);
        var stamp = now.ToString("O", CultureInfo.InvariantCulture);
        int added = 0, updated = 0;

        foreach (var e in entries)
        {
            var isNew = !existing.Remove(e.Key);
            db.Execute("""
                INSERT INTO apps (key, source, source_id, name, kind, publisher, version, install_path, exe_path, launch_uri,
                                  uninstall_cmd, origin_uri, icon_source, size_bytes, installed_at, first_seen_at, last_seen_at, missing)
                VALUES (@Key, @Source, @SourceId, @Name, @Kind, @Publisher, @Version, @InstallPath, @ExePath, @LaunchUri,
                        @UninstallCommand, @OriginUri, @IconSource, @SizeBytes, @InstalledAt, @Stamp, @Stamp, 0)
                ON CONFLICT(key) DO UPDATE SET
                    name = excluded.name, kind = excluded.kind, publisher = excluded.publisher, version = excluded.version,
                    install_path = excluded.install_path, exe_path = excluded.exe_path, launch_uri = excluded.launch_uri,
                    uninstall_cmd = excluded.uninstall_cmd, origin_uri = excluded.origin_uri,
                    icon_path = CASE WHEN excluded.icon_source IS apps.icon_source THEN apps.icon_path ELSE NULL END,
                    icon_source = excluded.icon_source, size_bytes = excluded.size_bytes, installed_at = excluded.installed_at,
                    last_seen_at = excluded.last_seen_at, missing = 0
                """,
                new
                {
                    e.Key,
                    Source = e.Source.ToString(),
                    e.SourceId,
                    e.Name,
                    Kind = e.Kind.ToString(),
                    e.Publisher,
                    e.Version,
                    e.InstallPath,
                    e.ExePath,
                    e.LaunchUri,
                    e.UninstallCommand,
                    e.OriginUri,
                    e.IconSource,
                    e.SizeBytes,
                    InstalledAt = e.InstalledAt?.ToString("O", CultureInfo.InvariantCulture),
                    Stamp = stamp,
                },
                tx);

            if (isNew)
            {
                added++;
            }
            else
            {
                updated++;
            }
        }

        // O que sobrou em "existing" não apareceu neste escaneamento.
        var toRemove = existing.Where(kv => kv.Value != 0).Select(kv => kv.Key).ToList();
        var toMark = existing.Where(kv => kv.Value == 0).Select(kv => kv.Key).ToList();
        db.Execute("UPDATE apps SET missing = 1 WHERE key = @Key", toMark.Select(k => new { Key = k }), tx);
        db.Execute("DELETE FROM apps WHERE key = @Key", toRemove.Select(k => new { Key = k }), tx);

        tx.Commit();
        return new ApplyScanResult(added, updated, toMark.Count, toRemove.Count);
    }

    public void SetIconPath(string key, string? iconPath)
    {
        using var db = Open();
        db.Execute("UPDATE apps SET icon_path = @IconPath WHERE key = @Key", new { Key = key, IconPath = iconPath });
    }

    public void SetFavorite(string key, bool favorite) => UpsertPref(key, "favorite", favorite ? 1 : 0);

    public void SetHidden(string key, bool hidden) => UpsertPref(key, "hidden", hidden ? 1 : 0);

    private void UpsertPref(string key, string column, object value)
    {
        using var db = Open();
        db.Execute(
            $"INSERT INTO app_prefs (app_key, {column}) VALUES (@Key, @Value) ON CONFLICT(app_key) DO UPDATE SET {column} = excluded.{column}",
            new { Key = key, Value = value });
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static LibraryItem ToItem(Row r) => new()
    {
        Entry = new AppEntry
        {
            Source = Enum.Parse<AppSource>(r.source),
            SourceId = r.source_id,
            Name = r.name,
            Kind = Enum.Parse<AppKind>(r.kind),
            Publisher = r.publisher,
            Version = r.version,
            InstallPath = r.install_path,
            ExePath = r.exe_path,
            LaunchUri = r.launch_uri,
            UninstallCommand = r.uninstall_cmd,
            OriginUri = r.origin_uri,
            IconSource = r.icon_source,
            IconPath = r.icon_path,
            SizeBytes = r.size_bytes,
            InstalledAt = r.installed_at is null ? null : DateTimeOffset.Parse(r.installed_at, CultureInfo.InvariantCulture),
        },
        Missing = r.missing != 0,
        Favorite = r.favorite == 1,
        Hidden = r.hidden == 1,
        CustomName = r.custom_name,
        KindOverride = r.kind_override is null ? null : Enum.Parse<AppKind>(r.kind_override),
    };

    // Linha como o SQLite devolve; nomes iguais às colunas para o Dapper mapear sozinho.
#pragma warning disable IDE1006, SA1300
    private sealed class Row
    {
        public string key { get; set; } = "";
        public string source { get; set; } = "";
        public string source_id { get; set; } = "";
        public string name { get; set; } = "";
        public string kind { get; set; } = "";
        public string? publisher { get; set; }
        public string? version { get; set; }
        public string? install_path { get; set; }
        public string? exe_path { get; set; }
        public string? launch_uri { get; set; }
        public string? uninstall_cmd { get; set; }
        public string? origin_uri { get; set; }
        public string? icon_source { get; set; }
        public string? icon_path { get; set; }
        public long? size_bytes { get; set; }
        public string? installed_at { get; set; }
        public long missing { get; set; }
        public long? favorite { get; set; }
        public long? hidden { get; set; }
        public string? custom_name { get; set; }
        public string? kind_override { get; set; }
    }
#pragma warning restore IDE1006, SA1300
}

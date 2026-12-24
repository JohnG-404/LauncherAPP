using System.Globalization;
using Dapper;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using Microsoft.Data.Sqlite;

namespace LauncherApp.Data;

public sealed record ApplyScanResult(int Added, int Updated, int MarkedMissing, int Removed);

/// <summary>Uma busca de arte guardada no banco, para não procurar de novo a cada escaneamento.</summary>
public sealed record WebArtRecord(string Query, string Kind, string? Path, string? Source, string? Url, DateTimeOffset FetchedAt);

/// <summary>
/// A biblioteca em SQLite. Guarda o que foi detectado (tabela apps) separado do que o usuário
/// personalizou (app_prefs), para um reescaneamento nunca apagar favoritos ou nomes próprios.
/// </summary>
public sealed class LibraryRepository(string databasePath)
{
    public const int SchemaVersion = 10;

    public static string DefaultPath => Path.Combine(LauncherApp.Core.AppPaths.DataDir, "library.db");

    public void Initialize()
    {
        if (Path.GetDirectoryName(databasePath) is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
        }

        using var db = Open();

        // Fica gravado no arquivo; um banco restaurado de backup vem sem ele. Não pode ser ligado dentro de uma transação.
        db.Execute("PRAGMA journal_mode = WAL");
        var version = db.ExecuteScalar<long>("PRAGMA user_version");
        if (version >= SchemaVersion)
        {
            return;
        }

        // Cada passo só roda uma vez, e todos numa transação: se algo falhar no meio, o banco volta inteiro
        // para a versão anterior e a próxima abertura tenta de novo.
        using var tx = db.BeginTransaction();
        if (version < 1)
        {
            CreateV1(db, tx);
        }

        if (version < 2)
        {
            // v2 (Fase 5): executar como administrador, capa própria, tempo de uso.
            db.Execute("""
                ALTER TABLE app_prefs ADD COLUMN run_as_admin INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE app_prefs ADD COLUMN cover_path TEXT;
                ALTER TABLE app_prefs ADD COLUMN play_seconds INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE app_prefs ADD COLUMN last_played TEXT;
                """, transaction: tx);
        }

        if (version < 3)
        {
            // v3: ícone baixado da internet por app e cache das buscas de arte por nome.
            db.Execute("""
                ALTER TABLE app_prefs ADD COLUMN web_icon TEXT;

                -- Jogos marcados como "sem capa" procuram de novo, agora com mais fontes.
                UPDATE app_prefs SET cover_path = NULL WHERE cover_path = '';

                CREATE TABLE IF NOT EXISTS web_art (
                    query      TEXT NOT NULL,
                    kind       TEXT NOT NULL,
                    path       TEXT,
                    source     TEXT,
                    url        TEXT,
                    fetched_at TEXT NOT NULL,
                    PRIMARY KEY (query, kind)
                );
                """, transaction: tx);
        }

        if (version < 4)
        {
            // v4: escolhas do usuário separadas da avaliação automática. As buscas antigas de ícone são refeitas,
            // porque guardavam falha de rede como "nada encontrado"; o ícone atual fica até a nova terminar.
            db.Execute("""
                ALTER TABLE app_prefs ADD COLUMN web_icon_by_user INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE app_prefs ADD COLUMN icon_rules INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE app_prefs ADD COLUMN cover_removed INTEGER NOT NULL DEFAULT 0;
                DELETE FROM web_art WHERE kind = 'icon';
                """, transaction: tx);
        }

        if (version < 5)
        {
            // v5: pasta "Iniciar em" dos itens adicionados por atalho.
            db.Execute("ALTER TABLE apps ADD COLUMN working_dir TEXT;", transaction: tx);
        }

        if (version < 6)
        {
            // v6: partidas em andamento, para o tempo de jogo não se perder se o app fechar.
            db.Execute("""
                CREATE TABLE IF NOT EXISTS play_sessions (
                    app_key      TEXT PRIMARY KEY,
                    started_at   TEXT NOT NULL,
                    last_seen_at TEXT NOT NULL
                );
                """, transaction: tx);
        }

        if (version < 7)
        {
            // v7: cada partida terminada, para o histórico. O nome fica junto: o jogo pode sair da biblioteca.
            db.Execute("""
                CREATE TABLE IF NOT EXISTS play_history (
                    id         INTEGER PRIMARY KEY,
                    app_key    TEXT NOT NULL,
                    name       TEXT,
                    started_at TEXT NOT NULL,
                    seconds    INTEGER NOT NULL
                );
                CREATE INDEX IF NOT EXISTS play_history_app ON play_history (app_key);
                """, transaction: tx);
        }

        if (version < 8)
        {
            // v8: último uso segundo a Steam, e o que o usuário tirou de Recentes.
            db.Execute("""
                ALTER TABLE apps ADD COLUMN last_used TEXT;
                ALTER TABLE app_prefs ADD COLUMN recent_removed_at TEXT;
                """, transaction: tx);
        }

        if (version < 9)
        {
            // v9: tamanho calculado pelo app, último uso segundo o Windows e coleções automáticas.
            db.Execute("""
                ALTER TABLE apps ADD COLUMN measured_bytes INTEGER;
                ALTER TABLE apps ADD COLUMN measured_at TEXT;
                ALTER TABLE apps ADD COLUMN windows_used TEXT;
                ALTER TABLE collections ADD COLUMN rule TEXT;
                """, transaction: tx);
        }

        if (version < 10)
        {
            // v10: em que pé o jogo está, a nota e as anotações do usuário.
            db.Execute("""
                ALTER TABLE app_prefs ADD COLUMN status TEXT;
                ALTER TABLE app_prefs ADD COLUMN rating INTEGER;
                ALTER TABLE app_prefs ADD COLUMN notes TEXT;
                """, transaction: tx);
        }

        db.Execute($"PRAGMA user_version = {SchemaVersion}", transaction: tx);
        tx.Commit();
    }

    /// <summary>Se o arquivo pode ser lido, sem criá-lo nem mudá-lo. Um banco ocupado por outro programa não está danificado.</summary>
    public LibraryHealth Check()
    {
        if (!File.Exists(databasePath) || new FileInfo(databasePath).Length == 0)
        {
            return LibraryHealth.Missing;
        }

        try
        {
            using var db = Open(timeout: 1);
            return db.ExecuteScalar<string>("PRAGMA quick_check(1)") == "ok" ? LibraryHealth.Ok : LibraryHealth.Damaged;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase)
        {
            return LibraryHealth.Damaged;
        }
        catch (SqliteException)
        {
            return LibraryHealth.Ok; // ocupado ou sem permissão: quem avisa é a abertura normal
        }
    }

    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    private static void CreateV1(SqliteConnection db, SqliteTransaction tx)
    {
        db.Execute("""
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
            """, transaction: tx);
    }

    public IReadOnlyList<LibraryItem> GetAll()
    {
        using var db = Open();
        return db.Query<Row>("""
                SELECT a.*, p.favorite, p.hidden, p.custom_name, p.custom_icon, p.kind_override, p.launch_args,
                       p.run_as_admin, p.cover_path, p.play_seconds, p.last_played, p.web_icon,
                       p.web_icon_by_user, p.icon_rules, p.cover_removed, p.recent_removed_at,
                       p.status, p.rating, p.notes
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
    /// <param name="keepUnseen">
    /// Itens que não apareceram mas não devem ser marcados nem removidos, pela origem e pela pasta de instalação (ou o programa, sem ela)
    /// (ex.: a origem falhou neste escaneamento, ou o disco do jogo está desconectado).
    /// </param>
    /// <param name="uninstalled">Itens que o usuário mandou desinstalar: se não apareceram, saem já neste escaneamento.</param>
    public ApplyScanResult ApplyScan(
        IReadOnlyList<AppEntry> entries, DateTimeOffset now, Func<AppSource, string?, bool>? keepUnseen = null, IReadOnlySet<string>? uninstalled = null)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();

        // Itens adicionados à mão não vêm de nenhum detector, então o escaneamento não mexe neles.
        var rows = db.Query<(string Key, string Source, string? InstallPath, long Missing)>(
            "SELECT key, source, COALESCE(install_path, exe_path), missing FROM apps WHERE source <> 'Manual'", transaction: tx).ToList();
        var existing = rows.ToDictionary(r => r.Key, r => r.Missing, StringComparer.Ordinal);
        var stamp = now.ToString("O", CultureInfo.InvariantCulture);
        int added = 0, updated = 0;

        foreach (var e in entries)
        {
            var isNew = !existing.Remove(e.Key);
            Upsert(db, tx, e, stamp);
            if (isNew)
            {
                added++;
            }
            else
            {
                updated++;
            }
        }

        // O que sobrou em "existing" não apareceu neste escaneamento; os protegidos ficam como estão.
        if (keepUnseen is not null)
        {
            foreach (var r in rows)
            {
                if (existing.ContainsKey(r.Key) && Enum.TryParse<AppSource>(r.Source, out var source) && keepUnseen(source, r.InstallPath))
                {
                    existing.Remove(r.Key);
                }
            }
        }

        var toRemove = existing.Where(kv => kv.Value != 0 || uninstalled?.Contains(kv.Key) == true).Select(kv => kv.Key).ToList();
        var toMark = existing.Keys.Except(toRemove).ToList();
        db.Execute("UPDATE apps SET missing = 1 WHERE key = @Key", toMark.Select(k => new { Key = k }), tx);
        db.Execute("DELETE FROM apps WHERE key = @Key", toRemove.Select(k => new { Key = k }), tx);

        tx.Commit();
        return new ApplyScanResult(added, updated, toMark.Count, toRemove.Count);
    }

    private void ApplyScanInternal(AppEntry entry, DateTimeOffset now)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        Upsert(db, tx, entry, now.ToString("O", CultureInfo.InvariantCulture));
        tx.Commit();
    }

    private static void Upsert(SqliteConnection db, SqliteTransaction tx, AppEntry e, string stamp)
    {
            db.Execute("""
                INSERT INTO apps (key, source, source_id, name, kind, publisher, version, install_path, exe_path, working_dir, launch_uri,
                                  uninstall_cmd, origin_uri, icon_source, size_bytes, installed_at, last_used, first_seen_at, last_seen_at, missing)
                VALUES (@Key, @Source, @SourceId, @Name, @Kind, @Publisher, @Version, @InstallPath, @ExePath, @WorkingDirectory, @LaunchUri,
                        @UninstallCommand, @OriginUri, @IconSource, @SizeBytes, @InstalledAt, @LastUsed, @Stamp, @Stamp, 0)
                ON CONFLICT(key) DO UPDATE SET
                    name = excluded.name, kind = excluded.kind, publisher = excluded.publisher, version = excluded.version,
                    install_path = excluded.install_path, exe_path = excluded.exe_path, working_dir = excluded.working_dir, launch_uri = excluded.launch_uri,
                    uninstall_cmd = excluded.uninstall_cmd, origin_uri = excluded.origin_uri,
                    icon_path = CASE WHEN excluded.icon_source IS apps.icon_source THEN apps.icon_path ELSE NULL END,
                    icon_source = excluded.icon_source, size_bytes = excluded.size_bytes, installed_at = excluded.installed_at,
                    last_used = COALESCE(excluded.last_used, apps.last_used),
                    -- Outra pasta ou outra versão: calcula o tamanho de novo, e até lá mostra o anterior.
                    measured_at = CASE WHEN excluded.install_path IS apps.install_path AND excluded.version IS apps.version THEN apps.measured_at ELSE NULL END,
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
                    e.WorkingDirectory,
                    e.LaunchUri,
                    e.UninstallCommand,
                    e.OriginUri,
                    e.IconSource,
                    e.SizeBytes,
                    InstalledAt = e.InstalledAt?.ToString("O", CultureInfo.InvariantCulture),
                    LastUsed = e.LastUsed?.ToString("O", CultureInfo.InvariantCulture),
                    Stamp = stamp,
                },
                tx);
    }

    /// <summary>Grava um item escolhido à mão. Escaneamentos nunca o removem.</summary>
    public void AddManual(AppEntry entry, string? launchArgs, DateTimeOffset now)
    {
        if (entry.Source != AppSource.Manual)
        {
            throw new ArgumentException("Só itens de origem Manual entram por aqui.", nameof(entry));
        }

        ApplyScanInternal(entry, now);
        if (!string.IsNullOrWhiteSpace(launchArgs))
        {
            UpsertPref(entry.Key, "launch_args", launchArgs.Trim());
        }
    }

    /// <summary>Tira da biblioteca um item adicionado à mão (não mexe no programa).</summary>
    public void RemoveManual(string key)
    {
        using var db = Open();
        db.Execute("DELETE FROM apps WHERE key = @Key AND source = 'Manual'; DELETE FROM app_prefs WHERE app_key = @Key; DELETE FROM collection_items WHERE app_key = @Key; DELETE FROM play_sessions WHERE app_key = @Key; DELETE FROM play_history WHERE app_key = @Key;", new { Key = key });
    }

    public IReadOnlyList<Collection> GetCollections()
    {
        using var db = Open();
        var collections = db.Query<(long Id, string Name, string? Rule)>("SELECT id, name, rule FROM collections ORDER BY sort_order, name COLLATE NOCASE").ToList();
        var items = db.Query<(long CollectionId, string AppKey)>("SELECT collection_id, app_key FROM collection_items ORDER BY sort_order, rowid")
            .GroupBy(i => i.CollectionId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(i => i.AppKey).ToList());
        return collections.Select(c => new Collection(c.Id, c.Name, items.GetValueOrDefault(c.Id, []), c.Rule is not null, CollectionRule.Parse(c.Rule))).ToList();
    }

    /// <param name="rule">A regra de uma coleção automática; null cria uma comum.</param>
    public long CreateCollection(string name, CollectionRule? rule = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        using var db = Open();
        return db.ExecuteScalar<long>(
            "INSERT INTO collections (name, sort_order, rule) VALUES (@Name, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM collections), @Rule); SELECT last_insert_rowid();",
            new { Name = name.Trim(), Rule = rule?.Serialize() });
    }

    /// <summary>Troca o nome e a regra de uma coleção automática.</summary>
    public void UpdateCollection(long id, string name, CollectionRule rule)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        using var db = Open();
        db.Execute("UPDATE collections SET name = @Name, rule = @Rule WHERE id = @Id AND rule IS NOT NULL", new { Id = id, Name = name.Trim(), Rule = rule.Serialize() });
    }

    public void RenameCollection(long id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        using var db = Open();
        db.Execute("UPDATE collections SET name = @Name WHERE id = @Id", new { Id = id, Name = name.Trim() });
    }

    /// <summary>Grava a ordem das coleções. Uma que não estiver na lista fica depois das outras.</summary>
    public void SetCollectionOrder(IReadOnlyList<long> ids)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        db.Execute("UPDATE collections SET sort_order = sort_order + @Count", new { ids.Count }, tx);
        db.Execute("UPDATE collections SET sort_order = @Order WHERE id = @Id", ids.Select((id, i) => new { Id = id, Order = i + 1 }), tx);
        tx.Commit();
    }

    public void DeleteCollection(long id)
    {
        using var db = Open();
        db.Execute("DELETE FROM collection_items WHERE collection_id = @Id; DELETE FROM collections WHERE id = @Id;", new { Id = id });
    }

    public void AddToCollection(long id, string key) => AddToCollection(id, [key]);

    public void AddToCollection(long id, IEnumerable<string> keys)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        db.Execute(
            "INSERT OR IGNORE INTO collection_items (collection_id, app_key, sort_order) VALUES (@Id, @Key, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM collection_items WHERE collection_id = @Id))",
            keys.Select(k => new { Id = id, Key = k }),
            tx);
        tx.Commit();
    }

    public void RemoveFromCollection(long id, string key) => RemoveFromCollection(id, [key]);

    public void RemoveFromCollection(long id, IEnumerable<string> keys)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        db.Execute("DELETE FROM collection_items WHERE collection_id = @Id AND app_key = @Key", keys.Select(k => new { Id = id, Key = k }), tx);
        tx.Commit();
    }

    /// <summary>Jogo ou aplicativo escolhido pelo usuário; null volta ao que a detecção disse.</summary>
    public void SetKindOverride(string key, AppKind? kind) => UpsertPref(key, "kind_override", kind?.ToString());

    public void SetLaunchArgs(string key, string? args) => UpsertPref(key, "launch_args", string.IsNullOrWhiteSpace(args) ? null : args.Trim());

    public void SetIconPath(string key, string? iconPath)
    {
        using var db = Open();
        db.Execute("UPDATE apps SET icon_path = @IconPath WHERE key = @Key", new { Key = key, IconPath = iconPath });
    }

    public void SetCustomName(string key, string? name) => UpsertPref(key, "custom_name", string.IsNullOrWhiteSpace(name) ? null : name.Trim());

    public void SetCustomIcon(string key, string? iconPath) => UpsertPref(key, "custom_icon", iconPath);

    /// <param name="removedByUser">O usuário tirou a capa: os próximos escaneamentos não procuram outra.</param>
    public void SetCover(string key, string? coverPath, bool removedByUser = false)
    {
        using var db = Open();
        db.Execute(
            """
            INSERT INTO app_prefs (app_key, cover_path, cover_removed) VALUES (@Key, @Path, @Removed)
            ON CONFLICT(app_key) DO UPDATE SET cover_path = excluded.cover_path, cover_removed = excluded.cover_removed
            """,
            new { Key = key, Path = coverPath, Removed = removedByUser ? 1 : 0 });
    }

    /// <summary>
    /// Capa achada pela busca automática ("" = nenhuma). Não troca a que o usuário escolheu, nem devolve a que ele
    /// tirou, enquanto a busca corria.
    /// </summary>
    public bool FillCover(string key, string coverPath)
    {
        using var db = Open();
        return db.Execute(
            """
            INSERT INTO app_prefs (app_key, cover_path) VALUES (@Key, @Path)
            ON CONFLICT(app_key) DO UPDATE SET cover_path = excluded.cover_path
            WHERE COALESCE(app_prefs.cover_path, '') = '' AND app_prefs.cover_removed = 0
            """,
            new { Key = key, Path = coverPath }) > 0;
    }

    /// <summary>Resultado da avaliação automática do ícone; a escolha feita pelo usuário enquanto ela corria fica.</summary>
    public bool FillWebIcon(string key, string iconPath)
    {
        using var db = Open();
        return db.Execute(
            """
            INSERT INTO app_prefs (app_key, web_icon, icon_rules) VALUES (@Key, @Path, @Rules)
            ON CONFLICT(app_key) DO UPDATE SET web_icon = excluded.web_icon, icon_rules = excluded.icon_rules
            WHERE app_prefs.web_icon_by_user = 0
            """,
            new { Key = key, Path = iconPath, Rules = LibraryItem.IconRules }) > 0;
    }

    /// <summary>Ícone baixado da internet, ou "" para usar o do PC. Conta como avaliado pelas regras atuais.</summary>
    /// <param name="byUser">Escolha feita no menu: a avaliação automática não troca mais.</param>
    public void SetWebIcon(string key, string? iconPath, bool byUser = false)
    {
        using var db = Open();
        db.Execute(
            """
            INSERT INTO app_prefs (app_key, web_icon, web_icon_by_user, icon_rules) VALUES (@Key, @Path, @ByUser, @Rules)
            ON CONFLICT(app_key) DO UPDATE SET web_icon = excluded.web_icon, web_icon_by_user = excluded.web_icon_by_user, icon_rules = excluded.icon_rules
            """,
            new { Key = key, Path = iconPath, ByUser = byUser ? 1 : 0, Rules = LibraryItem.IconRules });
    }

    /// <summary>O ícone do PC mudou: avalia de novo no próximo passo, sem tirar o atual do card.</summary>
    public void ResetIconCheck(string key) => UpsertPref(key, "icon_rules", 0);

    /// <summary>Resultado guardado de uma busca de arte ("icon" ou "cover") por nome. Path null = nada encontrado.</summary>
    public WebArtRecord? GetWebArt(string query, string kind)
    {
        using var db = Open();
        var row = db.QuerySingleOrDefault<(string? Path, string? Source, string? Url, string FetchedAt)>(
            "SELECT path, source, url, fetched_at FROM web_art WHERE query = @Query AND kind = @Kind",
            new { Query = query, Kind = kind });
        return row.FetchedAt is null
            ? null
            : new WebArtRecord(query, kind, row.Path, row.Source, row.Url, DateTimeOffset.Parse(row.FetchedAt, CultureInfo.InvariantCulture));
    }

    public void SaveWebArt(WebArtRecord record)
    {
        using var db = Open();
        db.Execute(
            """
            INSERT INTO web_art (query, kind, path, source, url, fetched_at) VALUES (@Query, @Kind, @Path, @Source, @Url, @At)
            ON CONFLICT(query, kind) DO UPDATE SET path = excluded.path, source = excluded.source, url = excluded.url, fetched_at = excluded.fetched_at
            """,
            new { record.Query, record.Kind, record.Path, record.Source, record.Url, At = record.FetchedAt.ToString("O", CultureInfo.InvariantCulture) });
    }

    /// <summary>Todas as imagens que a biblioteca usa, inclusive as escolhidas para itens que não estão instalados agora.</summary>
    public IReadOnlyList<string> GetImagePaths()
    {
        using var db = Open();
        return db.Query<string>("""
            SELECT icon_path FROM apps WHERE icon_path <> ''
            UNION SELECT custom_icon FROM app_prefs WHERE custom_icon <> ''
            UNION SELECT cover_path FROM app_prefs WHERE cover_path <> ''
            UNION SELECT web_icon FROM app_prefs WHERE web_icon <> ''
            """).ToList();
    }

    /// <summary>Esquece as buscas que acharam estes arquivos, que foram apagados.</summary>
    public void ForgetWebArt(IEnumerable<string> paths)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        db.Execute("DELETE FROM web_art WHERE path = @Path", paths.Select(p => new { Path = p }), tx);
        tx.Commit();
    }

    public void SetStatus(IEnumerable<string> keys, GameStatus? status) => UpsertPref(keys, "status", status?.ToString());

    /// <param name="rating">De 1 a 5; null tira a nota.</param>
    public void SetRating(string key, int? rating) => UpsertPref(key, "rating", rating is { } r ? Math.Clamp(r, 1, LibraryItem.MaxRating) : null);

    /// <summary>Grava a situação, a nota e as anotações de uma vez.</summary>
    public void SetReview(string key, GameStatus? status, int? rating, string? notes)
    {
        SetStatus([key], status);
        SetRating(key, rating);
        SetNotes(key, notes);
    }

    public void SetNotes(string key, string? notes) => UpsertPref(key, "notes", string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());

    public void SetRunAsAdmin(string key, bool runAsAdmin) => UpsertPref(key, "run_as_admin", runAsAdmin ? 1 : 0);

    /// <summary>Soma uma sessão ao tempo de uso e marca quando foi a última vez.</summary>
    public void RecordPlay(string key, DateTimeOffset startedAt, TimeSpan duration)
    {
        using var db = Open();
        RecordPlay(db, null, key, startedAt, duration);
    }

    private static void RecordPlay(SqliteConnection db, SqliteTransaction? tx, string key, DateTimeOffset startedAt, TimeSpan duration) =>
        db.Execute(
            """
            INSERT INTO app_prefs (app_key, play_seconds, last_played) VALUES (@Key, @Seconds, @At)
            ON CONFLICT(app_key) DO UPDATE SET
                play_seconds = play_seconds + excluded.play_seconds,
                last_played = CASE WHEN julianday(last_played) > julianday(excluded.last_played) THEN last_played ELSE excluded.last_played END
            """,
            new { Key = key, Seconds = (long)Math.Max(0, duration.TotalSeconds), At = Stamp(startedAt) },
            tx);

    /// <summary>Um jogo começou a rodar.</summary>
    public void StartSession(string key, DateTimeOffset startedAt)
    {
        using var db = Open();
        db.Execute(
            "INSERT OR REPLACE INTO play_sessions (app_key, started_at, last_seen_at) VALUES (@Key, @At, @At)",
            new { Key = key, At = Stamp(startedAt) });
    }

    /// <summary>Estes jogos continuam rodando.</summary>
    public void TouchSessions(IEnumerable<string> keys, DateTimeOffset now)
    {
        using var db = Open();
        db.Execute("UPDATE play_sessions SET last_seen_at = @At WHERE app_key IN @Keys", new { At = Stamp(now), Keys = keys.ToList() });
    }

    /// <summary>O PC ficou suspenso no meio da partida: o começo muda, para esse tempo não contar.</summary>
    public void MoveSession(string key, DateTimeOffset startedAt, DateTimeOffset now)
    {
        using var db = Open();
        db.Execute(
            "UPDATE play_sessions SET started_at = @Start, last_seen_at = @Now WHERE app_key = @Key",
            new { Key = key, Start = Stamp(startedAt), Now = Stamp(now) });
    }

    /// <summary>
    /// O jogo fechou: soma o tempo, se passou do mínimo, e tira a partida da lista de abertas. As duas coisas juntas,
    /// para uma queda no meio não contar a partida duas vezes.
    /// </summary>
    public void EndSession(string key, DateTimeOffset startedAt, DateTimeOffset endedAt, TimeSpan minimum)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        if (endedAt - startedAt >= minimum)
        {
            RecordPlay(db, tx, key, startedAt, endedAt - startedAt);
            db.Execute(
                """
                INSERT INTO play_history (app_key, name, started_at, seconds)
                VALUES (@Key, (SELECT name FROM apps WHERE key = @Key), @At, @Seconds)
                """,
                new { Key = key, At = Stamp(startedAt), Seconds = (long)(endedAt - startedAt).TotalSeconds },
                tx);
        }

        db.Execute("DELETE FROM play_sessions WHERE app_key = @Key", new { Key = key }, tx);
        tx.Commit();
    }

    /// <summary>As partidas terminadas, da mais nova para a mais antiga.</summary>
    /// <param name="key">Null traz as de todos os jogos.</param>
    public IReadOnlyList<PlayRecord> GetPlayHistory(string? key = null)
    {
        using var db = Open();
        return db.Query<(string Key, string Name, string Started, long Seconds)>(
                """
                SELECT h.app_key, COALESCE(NULLIF(p.custom_name, ''), a.name, h.name, h.app_key), h.started_at, h.seconds
                FROM play_history h
                LEFT JOIN apps a ON a.key = h.app_key
                LEFT JOIN app_prefs p ON p.app_key = h.app_key
                WHERE @Key IS NULL OR h.app_key = @Key
                ORDER BY julianday(h.started_at) DESC, h.id DESC
                """,
                new { Key = key })
            .Select(r => new PlayRecord(r.Key, r.Name, Time(r.Started), TimeSpan.FromSeconds(r.Seconds)))
            .ToList();
    }

    /// <summary>Partidas que estavam em andamento quando o app fechou.</summary>
    public IReadOnlyList<PlaySession> GetOpenSessions()
    {
        using var db = Open();
        return db.Query<(string Key, string Started, string Seen)>("SELECT app_key, started_at, last_seen_at FROM play_sessions")
            .Select(r => new PlaySession(r.Key, Time(r.Started), Time(r.Seen)))
            .ToList();
    }

    private static string Stamp(DateTimeOffset time) => time.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset Time(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    public void SetFavorite(string key, bool favorite) => SetFavorite([key], favorite);

    public void SetFavorite(IEnumerable<string> keys, bool favorite) => UpsertPref(keys, "favorite", favorite ? 1 : 0);

    /// <summary>O tamanho que o app calculou. Null (pasta vazia ou protegida) também conta como feito, para não tentar toda hora.</summary>
    public void SetMeasuredSize(string key, long? bytes, DateTimeOffset now)
    {
        using var db = Open();
        db.Execute("UPDATE apps SET measured_bytes = @Bytes, measured_at = @At WHERE key = @Key", new { Key = key, Bytes = bytes, At = Stamp(now) });
    }

    /// <summary>Guarda o último uso segundo o Windows. Uma data mais antiga que a guardada não vale: o Windows pode ter esquecido.</summary>
    /// <returns>True se algo mudou.</returns>
    public bool SetWindowsUse(IReadOnlyDictionary<string, DateTimeOffset> uses)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        var changed = db.Execute(
            "UPDATE apps SET windows_used = @At WHERE key = @Key AND (windows_used IS NULL OR julianday(windows_used) < julianday(@At))",
            uses.Select(u => new { u.Key, At = Stamp(u.Value) }),
            tx);
        tx.Commit();
        return changed > 0;
    }

    /// <summary>Tira o item de Recentes até ser usado de novo; null devolve.</summary>
    public void SetRemovedFromRecents(string key, DateTimeOffset? at) => UpsertPref(key, "recent_removed_at", at is { } time ? Stamp(time) : null);

    public void SetHidden(string key, bool hidden) => SetHidden([key], hidden);

    public void SetHidden(IEnumerable<string> keys, bool hidden) => UpsertPref(keys, "hidden", hidden ? 1 : 0);

    private void UpsertPref(string key, string column, object? value) => UpsertPref([key], column, value);

    private void UpsertPref(IEnumerable<string> keys, string column, object? value)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        db.Execute(
            $"INSERT INTO app_prefs (app_key, {column}) VALUES (@Key, @Value) ON CONFLICT(app_key) DO UPDATE SET {column} = excluded.{column}",
            keys.Select(k => new { Key = k, Value = value }),
            tx);
        tx.Commit();
    }

    private SqliteConnection Open(int timeout = 30)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false, DefaultTimeout = timeout }.ToString());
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
            WorkingDirectory = r.working_dir,
            LaunchUri = r.launch_uri,
            UninstallCommand = r.uninstall_cmd,
            OriginUri = r.origin_uri,
            IconSource = r.icon_source,
            IconPath = r.icon_path,
            SizeBytes = r.size_bytes,
            InstalledAt = r.installed_at is null ? null : DateTimeOffset.Parse(r.installed_at, CultureInfo.InvariantCulture),
            LastUsed = r.last_used is null ? null : Time(r.last_used),
        },
        Missing = r.missing != 0,
        Favorite = r.favorite == 1,
        Hidden = r.hidden == 1,
        CustomName = r.custom_name,
        KindOverride = r.kind_override is null ? null : Enum.Parse<AppKind>(r.kind_override),
        LaunchArgs = r.launch_args,
        CustomIcon = r.custom_icon,
        CoverPath = r.cover_path,
        WebIcon = r.web_icon,
        WebIconByUser = r.web_icon_by_user == 1,
        IconRulesUsed = (int)(r.icon_rules ?? 0),
        CoverRemovedByUser = r.cover_removed == 1,
        RunAsAdmin = r.run_as_admin == 1,
        PlayTime = TimeSpan.FromSeconds(r.play_seconds ?? 0),
        LastPlayed = new[] { r.last_played, r.last_used }.OfType<string>().Select(t => (DateTimeOffset?)Time(t)).Max(),
        WindowsUsedAt = r.windows_used is null ? null : Time(r.windows_used),
        MeasuredBytes = r.measured_bytes,
        MeasuredAt = r.measured_at is null ? null : Time(r.measured_at),
        RemovedFromRecentsAt = r.recent_removed_at is null ? null : Time(r.recent_removed_at),
        Status = Enum.TryParse<GameStatus>(r.status, out var status) ? status : null,
        Rating = r.rating is >= 1 and <= LibraryItem.MaxRating ? (int)r.rating : null,
        Notes = r.notes,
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
        public string? working_dir { get; set; }
        public string? launch_uri { get; set; }
        public string? uninstall_cmd { get; set; }
        public string? origin_uri { get; set; }
        public string? icon_source { get; set; }
        public string? icon_path { get; set; }
        public long? size_bytes { get; set; }
        public string? installed_at { get; set; }
        public string? last_used { get; set; }
        public string? windows_used { get; set; }
        public long? measured_bytes { get; set; }
        public string? measured_at { get; set; }
        public long missing { get; set; }
        public long? favorite { get; set; }
        public long? hidden { get; set; }
        public string? custom_name { get; set; }
        public string? custom_icon { get; set; }
        public long? run_as_admin { get; set; }
        public string? cover_path { get; set; }
        public string? web_icon { get; set; }
        public long? web_icon_by_user { get; set; }
        public long? icon_rules { get; set; }
        public long? cover_removed { get; set; }
        public long? play_seconds { get; set; }
        public string? last_played { get; set; }
        public string? recent_removed_at { get; set; }
        public string? kind_override { get; set; }
        public string? launch_args { get; set; }
        public string? status { get; set; }
        public long? rating { get; set; }
        public string? notes { get; set; }
    }
#pragma warning restore IDE1006, SA1300
}

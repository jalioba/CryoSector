using System.Security.Cryptography;
using CryoSector.Logic;
using Microsoft.Data.Sqlite;

namespace CryoSector.Data;

internal sealed class ProfileException(string message, Exception? inner = null) : Exception(message, inner);

internal sealed class Profiles(string path)
{
    internal static Profiles Local { get; set; } = new(Godot.ProjectSettings.GlobalizePath("user://cryosector.db"));
    internal record Player(long Id, string Name);
    internal record Stats(bool Completed, long Attempts, int Best, string Leader, int Record);
    public Player? Active { get; private set; }
    public Difficulty Mode { get; private set; } = Difficulty.Normal;
    public Stats? Progress { get; private set; }
    const int Rounds = 600_000;
    bool initialized;

    const string Schema = """
        CREATE TABLE IF NOT EXISTS profiles (
          id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, name_key TEXT UNIQUE NOT NULL,
          salt BLOB NOT NULL, password_hash BLOB NOT NULL, iterations INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS technologies (
          profile_id INTEGER NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
          kind TEXT NOT NULL, PRIMARY KEY(profile_id,kind));
        CREATE TABLE IF NOT EXISTS attempts (
          id INTEGER PRIMARY KEY, profile_id INTEGER NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
          sector INTEGER NOT NULL, difficulty TEXT NOT NULL DEFAULT 'normal',
          finished_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, won INTEGER NOT NULL,
          wave INTEGER NOT NULL, seconds INTEGER NOT NULL, kills INTEGER NOT NULL, core_percent REAL NOT NULL);
        CREATE INDEX IF NOT EXISTS attempts_player ON attempts(profile_id,sector,difficulty);
        """;

    T Run<T>(Func<SqliteConnection,T> work)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = path, ForeignKeys = true, Pooling = false, DefaultTimeout = 1
            }.ToString());
            db.Open();
            if (!initialized)
            {
                using var schema = Sql(db, Schema);
                schema.ExecuteNonQuery();
                initialized = true;
            }
            return work(db);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or
            InvalidCastException or OverflowException or DllNotFoundException or TypeInitializationException)
        {
            string reason = e switch
            {
                SqliteException { SqliteErrorCode: 5 or 6 } => "База занята. Повторите попытку.",
                SqliteException { SqliteErrorCode: 11 or 26 } => "База повреждена. Восстановите cryosector.db из копии.",
                SqliteException { SqliteErrorCode: 13 } => "Недостаточно места на диске.",
                _ => "Ошибка базы профилей. Проверьте доступ к cryosector.db."
            };
            throw new ProfileException(reason, e);
        }
    }

    static SqliteCommand Sql(SqliteConnection db, string text, params object[] args)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = text;
        for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("$" + i, args[i]);
        return cmd;
    }

    public List<Player> List() => Run(db =>
    {
        using var cmd = Sql(db, "SELECT id,name FROM profiles ORDER BY name_key");
        using var rows = cmd.ExecuteReader();
        var players = new List<Player>();
        while (rows.Read()) players.Add(new(rows.GetInt64(0), rows.GetString(1)));
        return players;
    });

    static byte[] Hash(string password, byte[] salt, int rounds) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, rounds, HashAlgorithmName.SHA256, 32);

    public void Create(string name, string password)
    {
        name = name.Trim().Normalize();
        if (name.Length is < 1 or > 20 || name.Any(char.IsControl))
            throw new ProfileException("Введите имя длиной от 1 до 20 символов.");
        if (string.IsNullOrWhiteSpace(password) || password.Length > 128)
            throw new ProfileException("Введите пароль длиной до 128 символов.");
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        var key = Hash(password, salt, Rounds);
        (Active, Progress) = Run(db =>
        {
            using var tx = db.BeginTransaction();
            using var cmd = Sql(db, """
                INSERT INTO profiles(name,name_key,salt,password_hash,iterations)
                VALUES($0,$1,$2,$3,$4) ON CONFLICT(name_key) DO NOTHING RETURNING id
                """, name, name.ToUpperInvariant(), salt, key, Rounds);
            cmd.Transaction = tx;
            if (cmd.ExecuteScalar() is not long id) throw new ProfileException("Это имя уже занято.");
            var stats = ReadStats(db, tx, id);
            tx.Commit();
            return (new Player(id, name), stats);
        });
        Mode = Difficulty.Normal;
    }

    public void Authenticate(long id, string password, bool delete = false)
    {
        (Active, Progress) = Run(db =>
        {
            using var tx = db.BeginTransaction(deferred: !delete);
            using var cmd = Sql(db, "SELECT name,salt,password_hash,iterations FROM profiles WHERE id=$0", id);
            cmd.Transaction = tx;
            using var row = cmd.ExecuteReader();
            if (!row.Read()) throw new ProfileException("Профиль больше не существует.");
            var salt = (byte[])row[1];
            var key = (byte[])row[2];
            int rounds = row.GetInt32(3);
            if (salt.Length != 16 || key.Length != 32 || rounds is < 1 or > 2_000_000)
                throw new ProfileException("Повреждены данные входа.");
            if (!CryptographicOperations.FixedTimeEquals(key, Hash(password, salt, rounds)))
                throw new ProfileException("Неверный пароль.");
            Player? result = new Player(id, row.GetString(0));
            row.Close();
            if (delete)
            {
                using var remove = Sql(db, "DELETE FROM profiles WHERE id=$0", id);
                remove.Transaction = tx;
                remove.ExecuteNonQuery();
                result = Active?.Id == id ? null : Active;
            }
            var stats = result == null ? null : ReadStats(db, tx, result.Id, delete ? Mode : Difficulty.Normal);
            tx.Commit();
            return (result, stats);
        });
        if (!delete || Active == null) Mode = Difficulty.Normal;
    }

    public void Logout() { Active = null; Progress = null; Mode = Difficulty.Normal; }
    long Id => Active?.Id ?? throw new ProfileException("Сначала войдите в профиль.");

    public void LoadResearch(Session session) => Run(db =>
    {
        using var cmd = Sql(db, "SELECT t.kind FROM profiles p LEFT JOIN technologies t ON t.profile_id=p.id WHERE p.id=$0", Id);
        using var rows = cmd.ExecuteReader();
        if (!rows.Read()) throw new ProfileException("Профиль удалён. Вернитесь в меню.");
        var kinds = new List<Kind>();
        do
        {
            if (rows.IsDBNull(0)) continue;
            var name = rows.GetString(0);
            if (!Enum.TryParse<Kind>(name, out var kind) || kind.ToString() != name || !Technology.Tree.ContainsKey(kind))
                throw new ProfileException("Неизвестная технология в сохранении.");
            kinds.Add(kind);
        } while (rows.Read());
        session.RestoreResearch(kinds);
        if (!kinds.All(session.Known)) throw new ProfileException("Нарушены зависимости исследований.");
        return true;
    });

    public bool SaveResearch(IEnumerable<Kind> kinds)
    {
        try
        {
            return Run(db =>
            {
                using var tx = db.BeginTransaction();
                using var cmd = Sql(db, "INSERT INTO technologies VALUES($0,$1) ON CONFLICT DO NOTHING", Id, "");
                cmd.Transaction = tx;
                foreach (var kind in kinds.Where(Technology.Tree.ContainsKey))
                {
                    cmd.Parameters[1].Value = kind.ToString();
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
                return true;
            });
        }
        catch (ProfileException e) { Godot.GD.PushWarning(e.ToString()); return false; }
    }

    public void ChooseDifficulty(Difficulty mode)
    {
        if (Mode == mode) return;
        Progress = Run(db =>
        {
            using var tx = db.BeginTransaction(deferred: true);
            var stats = ReadStats(db, tx, Id, mode);
            tx.Commit();
            return stats;
        });
        Mode = mode;
    }

    public void Finish(Session game)
    {
        if (!game.Lost && !game.Won) return;
        Progress = Run(db =>
        {
            using var tx = db.BeginTransaction();
            using var cmd = Sql(db, """
                INSERT INTO attempts(profile_id,sector,won,wave,seconds,kills,core_percent,difficulty)
                VALUES($0,$1,$2,$3,$4,$5,$6,$7)
                """, Id, Session.SectorNumber, game.Won, game.WaveIndex, game.Clock / Session.Rate,
                game.Kills, game.Lost ? 0 : game.CoreHealth * 100, game.Mode.ToString().ToLowerInvariant());
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
            var stats = ReadStats(db, tx, Id, game.Mode);
            tx.Commit();
            return stats;
        });
        Mode = game.Mode;
    }

    static Stats ReadStats(SqliteConnection db, SqliteTransaction tx, long id, Difficulty mode = Difficulty.Normal)
    {
        using var cmd = Sql(db, """
            WITH runs AS (SELECT * FROM attempts WHERE sector=$1 AND difficulty=$2),
            best AS (SELECT p.name,r.kills FROM runs r JOIN profiles p ON p.id=r.profile_id
                     ORDER BY r.kills DESC,r.core_percent DESC,r.id LIMIT 1)
            SELECT EXISTS(SELECT 1 FROM attempts WHERE profile_id=$0 AND sector=$1 AND won=1),
                   count(*),coalesce(max(kills),0),
                   coalesce((SELECT name FROM best),''),coalesce((SELECT kills FROM best),0)
            FROM runs WHERE profile_id=$0
            """, id, Session.SectorNumber, mode.ToString().ToLowerInvariant());
        cmd.Transaction = tx;
        using var row = cmd.ExecuteReader();
        row.Read();
        return new Stats(row.GetBoolean(0), row.GetInt64(1), row.GetInt32(2), row.GetString(3), row.GetInt32(4));
    }
}

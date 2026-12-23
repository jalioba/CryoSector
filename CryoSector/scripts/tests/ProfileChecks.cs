using CryoSector.Data;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

internal static partial class Checks
{
    static void CheckProfiles(string directory, Session game)
    {
        static void Reject(Action action, string description)
        {
            try { action(); }
            catch (ProfileException) { Check(true, description); return; }
            throw new InvalidOperationException(description);
        }

        string path = Path.Combine(directory, "cryosector.db");
        var db = new Profiles(path);
        Check(db.List().Count == 0, "Empty profile list on first launch");
        Reject(() => db.Create("  ", "test"), "Reject blank name");
        Reject(() => db.Create("Test", " "), "Reject blank password");
        db.Create(" Север ", "test");
        long id = db.Active!.Id;
        db.LoadResearch(game);
        Check(!game.Known(Cross) && !game.Known(Overflow), "New player starts with basic technology");
        Check(game.Research(Cross, db.SaveResearch), "Research first technology through SQLite");
        Reject(() => db.Create("СЕВЕР", "test"), "Case-insensitive unique Cyrillic names");
        int stock = game.Stock[Copper];
        Check(!game.Research(Overflow, _ => false) && game.Stock[Copper] == stock && !game.Known(Overflow),
            "Failed write preserves resources and research state");
        Check(game.Research(Overflow, db.SaveResearch), "Store new technology");
        db.Finish(game);
        Check(db.Progress!.Attempts == 0, "No result for an unfinished battle");
        game.Kills = 8;
        game.WaveIndex = 2;
        game.Core!.Hp = 0;
        db.Finish(game);
        var won = Start();
        won.Kills = 12;
        won.WaveIndex = won.Waves.Length;
        db.Finish(won);
        Check(db.Progress is { Completed:true, Best:12, Attempts:2 }, "Immediate result update");

        var easy = Start(mode: Difficulty.Easy);
        var hard = Start(mode: Difficulty.Hard);
        static int Total(Session s) => s.Waves.Sum(w => w.Crawlers + w.Swarm);
        Check(Total(easy) == 365 && Total(won) == 456 && Total(hard) == 547, "Difficulty scales sector totals");
        Check(easy.Waves.Select(w => w.Delay).SequenceEqual(won.Waves.Select(w => w.Delay)) &&
              hard.Waves.Select(w => w.Delay).SequenceEqual(won.Waves.Select(w => w.Delay)) &&
              easy.Stock.SequenceEqual(hard.Stock), "Difficulty preserves wave timing and starting resources");
        db.ChooseDifficulty(Difficulty.Hard);
        Check(db.Progress is { Completed:true, Attempts:0, Leader:"" }, "Shared victory with separate difficulty records");
        hard.Kills = 19;
        hard.Core!.Hp = 0;
        db.Finish(hard);
        db.ChooseDifficulty(Difficulty.Easy);
        Check(db.Progress is { Attempts:0, Record:0 }, "Easy leaderboard excludes other modes");
        db.ChooseDifficulty(Difficulty.Hard);
        Check(db.Progress is { Attempts:1, Best:19, Leader:"Север", Record:19 }, "Veteran result survives switching");

        db = new Profiles(path);
        Reject(() => db.Authenticate(id, "wrong"), "Wrong password rejected after restart");
        Check(db.Active == null, "No automatic sign-in");
        db.Authenticate(id, "test");
        var restored = Start(fresh: true);
        db.LoadResearch(restored);
        Check(restored.Known(Overflow) && restored.Known(Cross) &&
            db.Progress is { Completed:true, Best:12, Attempts:2 }, "Research, victory and history survive restart");
        db.ChooseDifficulty(Difficulty.Hard);
        db.Create("O'Brien", "pass");
        Check(db.Mode == Difficulty.Normal, "New profile starts on normal");
        var other = Start(fresh: true);
        db.LoadResearch(other);
        Check(!other.Known(Cross) && !other.Known(Overflow) &&
            db.Progress is { Completed:false, Attempts:0, Best:0, Leader:"Север" }, "Independent player progress");
        Reject(() => db.Authenticate(id, "wrong", true), "Deletion requires correct password");
        db.Authenticate(id, "test", true);
        Check(db.List().Count == 1 && db.Active?.Name == "O'Brien" && db.Progress!.Leader == "", "Delete only selected profile");
        using (var sql = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
        {
            sql.Open();
            using var query = sql.CreateCommand();
            query.CommandText = "SELECT (SELECT count(*) FROM attempts)+(SELECT count(*) FROM technologies)";
            Check((long)query.ExecuteScalar()! == 0, "Cascade removal of all player data");
            query.CommandText = "CREATE TRIGGER reject_attempt BEFORE INSERT ON attempts BEGIN SELECT RAISE(ABORT,'test'); END";
            query.ExecuteNonQuery();
            Reject(() => db.Finish(won), "Write failure reported");
            Check(db.Progress!.Attempts == 0, "Failed write leaves progress unchanged");
            query.CommandText = "DROP TRIGGER reject_attempt";
            query.ExecuteNonQuery();
            db.Finish(won);
            Check(db.Progress.Attempts == 1, "Retry records one result");
        }
        db.Authenticate(db.Active!.Id, "pass", true);
        Check(db.Active == null && db.Progress == null && db.List().Count == 0,
            "Deleting active account locks play");
        File.WriteAllText(path, "invalid SQLite data");
        Reject(() => new Profiles(path).List(), "Corrupt database reported without replacement");
        Check(File.ReadAllText(path) == "invalid SQLite data", "Damaged database preserved");
    }
}

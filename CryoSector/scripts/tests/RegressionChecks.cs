using CryoSector.Data;
using CryoSector.Logic;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

internal static partial class Checks
{
    static void WallConstruction()
    {
        var s = Start();
        Cell copper = new(48, 85), iron = new(47, 85);
        s.Stock[Copper] = 9;
        s.Order(CopperWall, copper);
        RunFor(s, 2);
        Check(s.Plans.Single().Progress == 0, "Wall waits for ten copper");
        s.Stock[Copper] = 10;
        s.Stock[Iron] = 10;
        s.Order(IronWall, iron);
        for (int i = 1; i < 2 * Session.Rate; i++) s.Step();
        Check(s.At(copper) == null && s.Stock[Copper] == 10, "No premature wall or payment");
        s.Step();
        Check(s.At(copper)?.Kind == CopperWall && s.Stock[Copper] == 0, "Copper wall takes two seconds");
        for (int i = 1; i < 4 * Session.Rate; i++) s.Step();
        Check(s.At(iron) == null && s.Stock[Iron] == 10, "Queued walls do not share a tick");
        s.Step();
        Check(s.At(iron)?.Kind == IronWall && s.Stock[Iron] == 0, "Iron wall takes four seconds");
        s.Stock[Iron] = 10;
        Cell cancel = new(46, 85);
        s.Order(IronWall, cancel);
        RunFor(s, 2);
        s.Dismantle(new(cancel, cancel));
        RunFor(s, 3);
        Check(s.At(cancel) == null && s.Stock[Iron] == 10 && s.Plans.Count == 0, "Cancelled wall costs nothing");
    }

    static void BeltRoutes()
    {
        foreach (bool quick in new[] { false, true })
        {
            Enemy Attacker() => quick ? new Swarm(new(46, 85)) : new Crawler(new(46, 85));
            var s = Start();
            var belt = new Cell(47, 85);
            s.Order(Belt, belt);
            s.Step();
            var enemy = Attacker();
            for (int i = 0; i < Session.Rate * 5; i++) enemy.Move(s);
            Check(s.At(belt)?.Hp == 40 && s.Core!.Hp < s.Core.Info.Life, "Short detour keeps belt intact");

            s = Start();
            for (int y = 81; y <= 89; y++)
                if (y != 85) s.Map[y] = s.Map[y].Remove(47, 1).Insert(47, "#");
            s.Order(Belt, belt);
            s.Step();
            enemy = Attacker();
            for (int i = 0; i < Session.Rate; i++) enemy.Move(s);
            Check(s.At(belt)?.Hp == (quick ? 40 : 22), "Only the slower attacker breaches a medium detour");
            if (!quick)
            {
                var damaged = s.At(belt)!;
                damaged.Hp = damaged.Info.Life;
                s.BeltHealthChanged(22, damaged.Hp);
                for (int i = 0; i < Session.Rate * 14; i++) enemy.Move(s);
                Check(damaged.Hp == 40 && s.Core!.Hp < s.Core.Info.Life,
                    "A fully repaired belt makes the attacker take the open detour");
            }

            s = Start();
            var alternate = new Cell(47, 83);
            for (int y = 0; y < Session.Size; y++)
                if (y != 85 && y != 83) s.Map[y] = s.Map[y].Remove(47, 1).Insert(47, "#");
            s.Order(Belt, belt);
            s.Order(Belt, alternate);
            RunFor(s, 1);
            var first = (Conveyor)s.At(belt)!;
            Check(s.At(alternate) is Conveyor, "Second conveyor passage built");
            enemy = Attacker();
            for (int i = 0; i < Session.Rate * 12; i++)
            {
                enemy.Move(s);
                if (first.Hp < first.Info.Life)
                {
                    s.BeltHealthChanged(first.Hp, first.Info.Life);
                    first.Hp = first.Info.Life;
                }
            }
            Check(s.At(alternate) == null && s.Core!.Hp < s.Core.Info.Life,
                "Enemy breaches the other conveyor when the first is repaired");
            RunFor(s, 9);
            Check(first.RepairMemory > 0, "Remember the repaired passage for nearby attackers");
            RunFor(s, 1);
            Check(first.RepairMemory == 0, "Reconsider the passage after ten seconds");

            s = Start();
            // A vertical cliff with one gap. Force a long but possible detour around the ends.
            for (int y = 73; y <= 97; y++)
                if (y != 85) s.Map[y] = s.Map[y].Remove(47, 1).Insert(47, "#");
            s.Order(Belt, belt);
            s.Step();
            enemy = Attacker();
            for (int i = 0; i < Session.Rate; i++) enemy.Move(s);
            Check(s.At(belt)?.Hp == (quick ? 28 : 22), "Enemy attacks a belt blocking a shortcut");
            for (int i = 0; i < Session.Rate * 6; i++) enemy.Move(s);
            Check(s.At(belt) == null && s.Core!.Hp < s.Core.Info.Life, "Enemy breaches conveyor and reaches core");
        }
    }

    static void CombatAndPower()
    {
        var s = Start();
        s.Map[11] = s.Map[11].Remove(5, 1).Insert(5, "#");
        Check(!s.Visible(new(7.5f, 10.5f), new(4.5f, 13.3333f)), "Turret ray clips a narrow corner of rock");
        Check(s.Visible(s.Robot, s.Robot) && s.Visible(s.Robot, s.Robot + System.Numerics.Vector2.UnitY),
            "Stationary and vertical sight lines");
        s.Lesson = -1;
        var mortar = new MortarGun(new(49, 80));
        s.Buildings.Add(mortar);
        mortar.Load(Iron);
        mortar.Load(Iron);
        mortar.Load(Coal);
        s.Enemies.Add(new Crawler(new(50, 78)));
        s.Step();
        RunFor(s, 3);
        Check(s.Kills == 1 && mortar.Ammo.Count == 1, "Idle mortar reloads without spending ammo");
        s.Enemies.Add(new Crawler(new(50, 78)));
        s.Step();
        Check(s.Kills == 2, "Mortar fires immediately after a quiet period");

        foreach (bool reverse in new[] { false, true })
        {
            var weak = new Building(Burner, new(1, 1)) { Energy = .5 };
            var strong = new Building(Burner, new(2, 1)) { Energy = 100 };
            var grid = new Grid { Nodes = [weak, strong, new BeamGun(new(3, 1)), new BeamGun(new(4, 1))] };
            if (reverse) grid.Nodes.Reverse();
            grid.Update(0, [0, 1, 2]);
            Check(grid.Output == 60 && weak.Energy == 0 && strong.Energy == 98,
                "Burners share residual load regardless of order");
        }
    }

    static void FileRecovery()
    {
        var dir = Directory.CreateTempSubdirectory("cryosector-");
        try
        {
            var s = Start(fresh: true);
            CheckProfiles(dir.FullName, s);

            void Reject(string name, string? content)
            {
                var bad = Path.Combine(dir.FullName, name);
                if (content != null) File.WriteAllText(bad, content);
                try { _ = new Session(f => f == name ? bad : TestPath(f)); }
                catch (InvalidMapException) { Check(true, $"Rejected invalid sector data in {name}"); return; }
                throw new InvalidOperationException($"Invalid {name} accepted");
            }
            Reject("level1.txt", null);
            Reject("level1_floor.txt", ".");
            Reject("waves.json", "[null]");
            Reject("balance.json", "{}");
            Reject("waves.json", "{");
            Reject("balance.json", System.Text.Json.JsonSerializer.Serialize(s.Rules with { Preparation = 100_000_000 }));
            Reject("balance.json", System.Text.Json.JsonSerializer.Serialize(s.Rules with { Weather = [[0, 0], [100_000_000, 1]] }));
            var isolated = new Session(TestPath);
            string row = isolated.Map[80];
            isolated.Map[80] = new string('#', Session.Size);
            Check(!isolated.Land(new(49, 84)) && isolated.Core == null && isolated.Buildings.Count == 0,
                "Disconnected landing leaves no core");
            isolated.Map[80] = row;
            Check(isolated.Land(new(49, 84)) && isolated.NoticeUntil == 0, "Can land after a rejected site");
        }
        finally { dir.Delete(recursive: true); }
    }
}

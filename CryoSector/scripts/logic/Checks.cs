using System.Numerics;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

internal static class Checks
{
    static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidOperationException(message);
        Console.WriteLine("OK   " + message);
    }
    static Session Start()
    {
        var s = new Session();
        if (!s.Land(new(49, 84)))
            throw new InvalidOperationException("landing");
        return s;
    }
    static void RunFor(Session s, int seconds)
    {
        for (int i = 0; i < seconds * Session.Rate && !s.Lost && !s.Won; i++)
            s.Step();
    }
    static void Gun(Session s, int x, int y, int dir)
    {
        var p = new Cell(x, y);
        s.Order(Unloader, p, dir);
        s.Order(Belt, p.Next(dir), dir);
        s.Order(Cannon, p.Next(dir).Next(dir));
    }
    public static void Run()
    {
        var s = Start();
        Check(s.FirstOutput(new(52, 85), 0) == 2, "New belt finds a storage input");
        Check(!s.Valid(Hub, new(45, 82)) && !s.Valid(Belt, s.Spawn), "Forbidden cells");
        for (int i = 0; i < 18; i++)
            s.Step(Vector2.UnitX);
        s.Returned = true;
        s.Order(Drill1, new(46, 83));
        s.Order(Belt, new(48, 84));
        RunFor(s, 10);
        Check(s.Lesson == 3 && s.Delivered && s.Clock == 0, "Training, production and delivery");
        Gun(s, 50, 83, 3);
        Gun(s, 51, 83, 3);
        RunFor(s, 7);
        Check(s.Lesson == -1 && s.Clock > 0, "Two supplied towers start preparation");
        s.Order(Drill2, new(46, 83));
        RunFor(s, 65);
        Gun(s, 49, 83, 3);
        Gun(s, 52, 85, 0);
        Gun(s, 52, 86, 0);
        RunFor(s, 50);
        Check(s.Buildings.OfType<Turret>().Count() == 5 && s.WaveIndex == 1, "Five towers from real production");
        RunFor(s, 1200);
        Check(s.Won && s.Kills == 456, $"Victory: kills={s.Kills} wave={s.WaveIndex} hp={s.Core!.Hp} time={s.Clock / 24} ore={s.Stock[0]}");
        s = Start();
        s.Lesson = -1;
        RunFor(s, 1200);
        Check(s.Lost && !s.Won, "Undefended core lost");
        s = Start();
        s.Order(Fast, new(47, 85));
        s.Step();
        s.Stock[Aluminum] = 1;
        s.Step();
        Check(s.At(new(47, 85)) == null, "Unfunded plan waits");
        s.Resume();
        s.Step();
        Check(s.At(new(47, 85)) is Conveyor, "B resumes construction");
        s.Order(Belt, new(48, 85));
        s.Step();
        s.Stock[0] = 150;
        var belt = (Conveyor)s.At(new(48, 85))!;
        belt.Item = 0;
        RunFor(s, 1);
        Check(belt.Item == 0, "Full storage backs up");
        s.Stock[0]--;
        s.Step();
        Check(belt.Item == -1 && s.Stock[0] == 150, "Delivery resumes");
        s.Core!.Hp -= 50;
        s.Repair([s.Core]);
        RunFor(s, 1);
        Check(s.Core.Hp > 1999.9 && s.Stock[0] == 149, "Paid repair");
        s = Start();
        s.Order(Pole, new(44, 85));
        s.Order(Drill1, new(43, 82));
        s.Step();
        s.Connect(s.Core!, s.At(new(44, 85))!);
        RunFor(s, 2);
        Check(s.Buildings.OfType<Drill>().Single().Streams.Length == 2, "Mixed deposit");
        s.Remove(s.At(new(44, 85))!, true);
        s.Step();
        Check(s.Buildings.OfType<Drill>().Single().Efficiency == 0, "Disconnected drill");
        Systems();
        foreach (var k in Enum.GetValues<Kind>().Where(k => Catalog.All[k].Range > 0))
        {
            var gun = Turret.Create(k, new(50, 80));
            gun.Load(gun.Accepts[0]);
            if (gun.FuelLimit > 0)
                gun.Load(Sulfur);
            var enemy = new Crawler(new(50, 79));
            s.Enemies.Clear();
            s.Enemies.Add(enemy);
            gun.Fire(s);
            Check(enemy.Hp < 40, k + " damage");
        }
    }

    // Изолированные проверки узлов. Полный бой выше использует обычный старт.
    static void Systems()
    {
        var s = Start();
        Array.Fill(s.Stock, 30);
        s.Stock[Copper] = 150;
        s.Order(Pole, new(47, 84));
        s.Order(Drill1, new(44, 82));
        s.Order(Furnace, new(52, 82));
        s.Order(Belt, new(55, 83));
        RunFor(s, 1);
        var pole = s.At(new(47, 84))!;
        var drill = s.At(new(44, 82))!;
        var furnace = s.At(new(52, 82))!;
        s.Connect(s.Core!, pole);
        s.Connect(pole, drill);
        s.Order(Drill2, drill.Pos);
        s.Step();
        Check(s.Manual.Any(w => w.Has(s.At(drill.Pos)!)), "Wire survives upgrade");
        Check(s.Send(furnace.Pos, 0, Copper) && s.Send(furnace.Pos, 0, Tin), "Smelter input");
        RunFor(s, 2);
        Check(s.At(new(55, 83)) is Conveyor { Item: Bronze }, "Bronze after 2 seconds");
        s = Start();
        s.Order(Split, new(48, 84));
        s.Order(Belt, new(48, 85), 1);
        s.Step();
        Check(s.Send(new(48, 84), 0, Iron) && s.Send(new(48, 84), 0, Copper) && s.Stock[Copper] == 117, "Even split");
        s.Order(Filter, new(47, 83));
        s.Order(Belt, new(48, 83));
        s.Step();
        var filter = s.At(new(47, 83))!;
        filter.Routes[Copper] = 0;
        Check(!s.Send(filter.Pos, 0, Iron) && s.Send(filter.Pos, 0, Copper) && !s.Send(filter.Pos, 0, Copper), "Strict filter and backpressure");
        s = Start();
        s.Order(Cross, new(48, 84));
        s.Order(Belt, new(48, 85), 1);
        s.Step();
        Check(s.Send(new(48, 84), 1, Iron) && s.Send(new(48, 84), 0, Copper), "Independent crossing");
        s = Start();
        s.Order(Kind.Buffer, new(47, 83));
        s.Step();
        var buffer = s.At(new(47, 83))!;
        Check(s.Send(buffer.Pos, 0, Iron) && !s.Send(buffer.Pos, 0, Copper), "Single-resource buffer");
        buffer.Select = Copper;
        Check(!s.Send(buffer.Pos, 0, Iron) && !s.Send(buffer.Pos, 0, Copper), "Buffer drains before switching");
        s = Start();
        s.Stock[Crystal] = 10;
        s.Stock[Aluminum] = 30;
        s.Order(Laser, new(52, 84));
        s.Order(Drill1, new(46, 83));
        s.Step();
        var laser = s.At(new(52, 84))!;
        drill = s.At(new(46, 83))!;
        Check(laser.Efficiency == 1 && drill.Efficiency == 0, "Defence priority");
        s.Priority = [1, 0, 2];
        s.Step();
        Check(drill.Efficiency == 1 && Math.Abs(laser.Efficiency - 25d / 30) < .001, "Shared grid deficit");
        s = Start();
        s.Order(Battery, new(52, 84));
        RunFor(s, 2);
        var battery = s.At(new(52, 84))!;
        Check(Math.Abs(battery.Energy - 60) < .01, "Battery charge");
        s.Stock[Crystal] = 10;
        s.Stock[Aluminum] = 30;
        s.Order(Laser, new(50, 82));
        s.Order(Drill1, new(46, 83));
        RunFor(s, 2);
        Check(Math.Abs(battery.Energy - 50) < .01, "Battery discharge");
        s = Start();
        s.Order(Burner, new(52, 84));
        s.Order(Battery, new(50, 82));
        s.Step();
        var burner = s.At(new(52, 84))!;
        s.Send(burner.Pos, 0, Coal);
        RunFor(s, 1);
        Check(Math.Abs(burner.Energy - 80) < .01, "Coal covers only residual demand");
        s = Start();
        s.Order(Belt, new(48, 84), 0, true);
        s.Step();
        var old = (Conveyor)s.At(new(48, 84))!;
        old.Item = Tin;
        s.Stock[Aluminum] = 1;
        s.Order(Fast, old.Pos, 1);
        s.Step();
        Check(s.At(old.Pos) is Conveyor { Kind: Fast, Item: Tin, Dir: 0 } && s.Stock[Iron] == 30, "Upgrade preserves cargo and refunds iron");
        s = Start();
        s.Order(Belt, new(48, 84));
        s.Step();
        s.Order(Belt, new(48, 84), 1);
        s.Step();
        Check(s.At(new(48, 84))?.Kind == Cross, "Automatic crossing");
        s = Start();
        s.Lesson = -1;
        s.Clock = 220 * 24 - 1;
        s.Step();
        Check(s.Sky == 2, "Weather transition");
        s = Start();
        for (int i = 0; i < 10; i++)
            s.Order(Pole, new(46 + i, 81));
        RunFor(s, 1);
        var poles = s.Buildings.Where(b => b.Kind == Pole).ToArray();
        for (int i = 1; i <= 8; i++)
            s.Connect(poles[0], poles[i]);
        s.Step();
        Check(s.Wires.Count(w => w.Has(poles[0])) == 8 && !s.Connect(poles[0], poles[9]), "Pole limited to eight connections");
        s = Start();
        for (int i = 0; i < 4; i++)
            s.Order(CopperWall, new(48 + i, 82));
        s.Step();
        var walls = s.Buildings.OfType<Wall>().ToArray();
        foreach (var wall in walls)
            wall.Hp = 150;
        Check(Session.RepairPrice(walls)[Copper] == 2 && s.Repair(walls), "Shared repair rounding");
        RunFor(s, 12);
        Check(walls.All(w => w.Hp > 299.99), "Batch repair at 50 HP/s");
        s = Start();
        s.Stock[Tin] = 1;
        s.Order(Sorter, new(48, 84));
        s.Step();
        var sorter = s.At(new(48, 84))!;
        Check(!s.Send(sorter.Pos, 0, Iron) && sorter.Warning != "", "Missing route blocks item");
        sorter.Routes[Iron] = 0;
        Check(s.Send(sorter.Pos, 0, Iron), "Assigned route resumes delivery");
        s = Start();
        s.Order(Router, new(47, 84));
        s.Order(Belt, new(48, 84));
        s.Order(Belt, new(47, 85), 1);
        s.Step();
        Check(s.Send(new(47, 84), 0, Tin) && s.Send(new(47, 84), 0, Iron)
            && s.At(new(48, 84)) is Conveyor { Item: Tin } && s.At(new(47, 85)) is Conveyor { Item: Iron }, "Round-robin router");
        s = Start();
        s.Order(Drill1, new(46, 83));
        s.Step();
        s.Stock[0] = 0;
        s.Order(Belt, new(48, 84));
        s.Step();
        s.Stock[0] = 10;
        RunFor(s, 1);
        Check(s.At(new(48, 84)) == null && s.Plans.Count == 1, "Blueprint does not spend newly mined resources");
        s.Resume();
        s.Step();
        Check(s.At(new(48, 84)) is Conveyor && s.Stock[0] == 9, "Blueprint charges once");
        s = Start();
        s.Order(Drill1, new(46, 83));
        s.Order(Belt, new(48, 84));
        s.Step();
        s.Stock[0] = 150;
        RunFor(s, 20);
        Check(s.Stock[0] == 150 && s.Clock == 0, "Training cap holds indefinitely");
        s.Lesson = -1;
        RunFor(s, 2);
        Check(s.Stock[0] > 150 && s.WaveIndex == 0, "Training cap lifted");
    }
}

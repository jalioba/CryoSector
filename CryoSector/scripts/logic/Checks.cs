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
    // Lift copper from one of the drill's north ports, turn east and feed a row of guns.
    static void SupplyRow(Session s, int port, int y, int firstGun)
    {
        for (int j = 82; j > y; j--) s.Order(Belt, new(port, j), 3);
        for (int x = port; x < firstGun; x++) s.Order(Belt, new(x, y));
        for (int x = firstGun; x <= 51; x++)
        {
            s.Order(x == 51 ? Belt : Split, new(x, y), x == 51 ? 1 : 0);
            s.Order(Cannon, new(x, y + 1));
        }
    }

    static void BeltTiming(Kind kind, int ticks)
    {
        var s = Start();
        s.Stock[Aluminum] = 2;
        s.Order(kind, new(47, 84), 3);
        s.Order(kind, new(47, 83), 0);
        s.Step();
        var a = (Conveyor)s.At(new(47, 84))!;
        var b = (Conveyor)s.At(new(47, 83))!;
        Check(s.Send(a.Pos, 3, Copper), $"{kind} accepts cargo");
        for (int i = 1; i < ticks; i++) s.Step();
        Check(a.Item == Copper && b.Item == -1, $"{kind} no early delivery");
        s.Step();
        Check(a.Item == -1 && b.Item == Copper && b.Input == 3 && b.Progress == 0,
            $"{kind} turns after {ticks} ticks");
        RunFor(s, 2);
        Check(b.Item == Copper && b.Progress == Session.Rate, $"{kind} keeps blocked cargo");
    }

    public static void Run()
    {
        var s = Start();
        Check(s.FirstOutput(new(52, 85), 0) == 2, "New belt finds a storage input");
        Check(s.FirstOutput(new(48, 84), 3, new(48, 85)) == 0, "Stroke end turns into adjacent core");
        Check(!s.Valid(Hub, new(45, 82)) && !s.Valid(Belt, s.Spawn), "Forbidden cells");
        for (int i = 0; i < 18; i++)
            s.Step(Vector2.UnitX);
        s.Returned = true;
        s.Order(Drill1, new(46, 83));
        s.Order(Belt, new(48, 84));
        RunFor(s, 10);
        Check(s.Lesson == 3 && s.Delivered && s.Clock == 0, "Training, production and delivery");
        SupplyRow(s, 47, 81, 50);
        RunFor(s, 55);
        Check(s.Lesson == -1 && s.Clock > 0, "Two supplied towers start preparation");
        s.Order(Drill2, new(46, 83));
        RunFor(s, 65);
        SupplyRow(s, 46, 78, 49);
        RunFor(s, 60);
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
        RepairStations();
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
        s = Start();
        s.Order(Drill1, new(46, 83));
        s.Order(Belt, new(47, 82), 0);
        RunFor(s, 2);
        Check(s.At(new(47, 82)) is Conveyor { Input: 3, Item: Copper }, "Drill feeds adjacent elbow");
        s = Start();
        s.Order(Belt, new(50, 81), 1);
        s.Step();
        Check(s.FirstOutput(new(51, 81), 1, new(51, 80)) == 1, "Parallel belts remain independent");
        BeltTiming(Belt, 6);
        BeltTiming(Fast, 4);
        s = Start();
        s.Lesson = -1;
        Check(s.Limit(Copper) == 480 && s.Limit(Iron) == 300, "Core capacity by resource");
        s.Order(Small, new(46, 84));
        s.Order(Belt, new(48, 84));
        s.Order(Belt, new(52, 84));
        RunFor(s, 2);
        Check(s.Limit(Copper) == 580 && s.Stock[Copper] == 98 && s.Buildings.OfType<Conveyor>().All(c => c.Item < 0),
            "Storage extends stock without feeding adjacent belts");
        Systems();
        foreach (var k in Enum.GetValues<Kind>().Where(k => k is >= Cannon and <= Missile))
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
    static void RepairStations()
    {
        var s = Start();
        s.Order(Mender, new(52, 84));
        s.Step();
        var station = s.Stations.Single();
        var grid = s.Networks.Single();
        Check(s.Stock[Copper] == 100 && s.Stock[Iron] == 20 && grid.Demand == 0,
            "Mender costs 20 copper and 10 iron, idle draw is zero");
        s.Order(CopperWall, new(52, 83));
        s.Order(CopperWall, new(54, 83));
        s.Order(CopperWall, new(46, 84));
        s.Step();
        var first = s.At(new(52, 83))!;
        var second = s.At(new(54, 83))!;
        var distant = s.At(new(46, 84))!;
        first.Hp = second.Hp = distant.Hp = 150;
        station.Hp = 100;
        Array.Clear(s.Stock);
        RunFor(s, 1);
        Check(station.Target == first && Math.Abs(first.Hp - 200) < .01 && second.Hp == 150 &&
            grid.Demand == 15 && s.Stock.Sum() == 0, "Mender repairs one target using power only");
        s.Core!.Hp -= 50;
        RunFor(s, 2);
        Check(first.Hp == 300 && second.Hp == 150, "Finish current repair before switching");
        s.Step();
        Check(station.Target == second && second.Hp > 150, "Next nearest damaged building");
        s.Remove(second, false);
        s.Step();
        Check(station.Target == s.Core, "Removed target releases station immediately");
        RunFor(s, 2);
        Check(s.Core.Hp == 2000 && station.Target == null && grid.Demand == 0 &&
            distant.Hp == 150 && station.Hp == 100, "Repairs core, skips self and distant targets");
        s = Start();
        s.Order(Mender, new(55, 84));
        s.Step();
        station = s.Stations.Single();
        s.Core!.Hp = 1900;
        RunFor(s, 1);
        Check(station.Speed == 0 && s.Core.Hp == 1900, "Disconnected mender cannot heal");
        s.Connect(s.Core, station);
        RunFor(s, 1);
        Check(Math.Abs(s.Core.Hp - 1950) < .01, "Repair resumes with power");
        s.Remove(station, true);
        float hp = s.Core.Hp;
        RunFor(s, 1);
        Check(s.Core.Hp == hp && s.Stations.Count == 0, "Dismantled station stops healing");
        s = Start();
        s.Stock[Aluminum] = 20;
        s.Stock[Crystal] = 5;
        s.Order(Mender, new(52, 84));
        s.Order(Laser, new(48, 82));
        s.Step();
        s.Core!.Hp = 1800;
        RunFor(s, 1);
        Check(s.Networks.Single().Demand == 45 && Math.Abs(s.Core.Hp - (1800 + 50 * 30d / 45)) < .01,
            "Mender shares defence power and scales healing under load");
    }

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
        s.Order(Belt, new(48, 84), steel: true);
        s.Step();
        Check(s.Stock[Iron] == 29, "Iron belt charges iron");
        var old = (Conveyor)s.At(new(48, 84))!;
        old.Item = Tin;
        old.Input = 3;
        s.Stock[Aluminum] = 1;
        s.Order(Fast, old.Pos, 1);
        s.Step();
        Check(s.At(old.Pos) is Conveyor { Kind: Fast, Item: Tin, Dir: 0, Input: 3 } && s.Stock[Aluminum] == 0 && s.Stock[Iron] == 30, "Upgrade preserves cargo and refunds iron");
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
        Array.Clear(s.Stock);
        s.Order(Belt, new(48, 84));
        s.Step();
        Check(s.At(new(48, 84)) == null && !s.Plans.Single().Active, "Empty stock leaves a blueprint");
        s.Stock[Copper] = 1;
        s.Resume();
        s.Step();
        Check(s.At(new(48, 84)) is Conveyor && s.Stock.Sum() == 0, "Construction charges stock once");
        s.Remove(s.At(new(48, 84))!, true);
        Check(s.Stock[Copper] == 1, "Dismantling refunds construction");
        s.Order(Fast, new(48, 84));
        s.Step();
        s.Stock[Aluminum] = 1;
        RunFor(s, 1);
        Check(s.At(new(48, 84)) == null && s.Plans.Count == 1, "Upgrade waits for B");
        s.Resume();
        s.Step();
        Check(s.At(new(48, 84)) is Conveyor && s.Stock[Aluminum] == 0, "Upgrade charges once");
        s = Start();
        Array.Fill(s.Stock, 30);
        foreach (var kind in new[] { Drill1, Drill2, Drill3 })
        {
            s.Order(kind, new(46, 83));
            s.Step();
        }
        Check(s.At(new(46, 83))?.Kind == Drill3 &&
            s.Stock.SequenceEqual(Catalog.All[Drill3].Cost.Select(n => 30 - n)), "Drill upgrades charge only the difference");
        s.Remove(s.At(new(46, 83))!, true);
        Check(s.Stock.All(n => n == 30), "Dismantling returns paid upgrades once");
        s = Start();
        s.Order(Drill1, new(46, 83));
        s.Order(Belt, new(48, 84));
        s.Step();
        s.Stock[0] = 150;
        RunFor(s, 20);
        Check(s.Stock[0] == 150 && s.Clock == 0, "Training cap holds indefinitely");
        s.Lesson = 2;
        s.Step();
        Check(s.Lesson == 3 && s.Stock[0] == 150 && s.At(new(48, 84)) is Conveyor { Item: Copper },
            "Full core accepts the tutorial objective without losing cargo");
        s.Lesson = -1;
        RunFor(s, 2);
        Check(s.Stock[0] > 150 && s.WaveIndex == 0, "Training cap lifted");
    }
}

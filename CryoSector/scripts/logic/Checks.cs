using System.Numerics;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

internal static partial class Checks
{
    static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidOperationException(message);
        Console.WriteLine("OK   " + message);
    }
    internal static string TestPath(string file) => file is "level1.txt" or "level1_floor.txt"
        ? Path.Combine(AppContext.BaseDirectory, "scripts", "tests", "maps", file)
        : Catalog.PathOf(file);

    static Session Start(bool fresh = false, Difficulty mode = Difficulty.Normal)
    {
        var s = new Session(TestPath, mode);
        if (!fresh) s.RestoreResearch(Technology.Tree.Keys);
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
            s.Order(x == 51 ? Belt : Overflow, new(x, y), x == 51 ? 1 : 0);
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
        Check(a.Cargo is [{ Item: Copper }] && b.Cargo.Count == 0, $"{kind} no early delivery");
        s.Step();
        Check(a.Cargo.Count == 0 && b.Cargo is [{ Item: Copper, Input: 3, Progress: 0 }],
            $"{kind} turns after {ticks} ticks");
        RunFor(s, 2);
        Check(b.Cargo is [{ Item: Copper, Progress: Session.Rate }], $"{kind} keeps blocked cargo");
    }

    static void Backpressure(Kind kind)
    {
        var s = Start();
        s.Stock[Aluminum] = 2;
        s.Order(kind, new(47, 84));
        s.Order(kind, new(48, 84));
        s.Step();
        var a = (Conveyor)s.At(new(47, 84))!;
        var b = (Conveyor)s.At(new(48, 84))!;
        s.Stock[Copper] = s.Limit(Copper);
        int[] items = [Copper, Tin, Iron, Copper, Tin, Iron];
        for (int i = 0; i < items.Length; i++)
        {
            var before = (Entry: a.Phase, Exit: b.Phase);
            s.Step();
            Check(before.Entry != a.Phase && (before.Exit != b.Phase) == (i < 3),
                $"{kind} track motion with {i} waiting items");
            if (!s.Send(a.Pos, i % 2, items[i])) throw new InvalidOperationException("Early backpressure");
            RunFor(s, 1);
            Check(b.Cargo.Count == Math.Min(i + 1, 3) && a.Cargo.Count == Math.Max(i - 2, 0)
                && b.Moving == (i < 2) && a.Moving == (i < 5), $"{kind} fills from exit, item {i + 1}");
        }
        Check(!s.Send(a.Pos, 0, Iron) && !a.Moving && !b.Moving &&
            b.Cargo is [{ Progress: 24 }, { Progress: 16 }, { Progress: 8 }] &&
            b.Cargo.Concat(a.Cargo).Select(p => p.Item).SequenceEqual(items), $"{kind} full core queues three per cell");
        var phases = (a.Phase, b.Phase);
        s.Step();
        Check(phases == (a.Phase, b.Phase) && s.Stock[Tin] == 0, $"{kind} stopped track and strict FIFO");
        s.Stock[Copper] -= 2;
        RunFor(s, 2);
        Check(a.Cargo.Count + b.Cargo.Count == 0 && s.Stock[Copper] == s.Limit(Copper) &&
            s.Stock[Tin] == 2 && s.Stock[Iron] == 32, $"{kind} resumes without loss or duplicates");
    }

    static void QueuedUpgrade()
    {
        var s = Start();
        var pos = new Cell(48, 84);
        s.Order(Belt, pos);
        s.Step();
        s.Stock[Copper] = s.Limit(Copper);
        foreach (int item in new[] { Copper, Tin, Iron })
        {
            s.Send(pos, item == Tin ? 1 : 0, item);
            RunFor(s, 1);
        }
        s.Stock[Aluminum] = 1;
        s.Order(Fast, pos);
        s.Step();
        Check(s.At(pos) is Conveyor { Kind: Fast, Cargo: [{ Item: Copper }, { Input: 1, Item: Tin }, { Item: Iron }] },
            "Upgrade retains queued items and their turns");
        s.Order(Cross, pos);
        s.Step();
        RunFor(s, 1);
        Check(s.At(pos) is { Kind: Cross, Trapped.Count: 0 } && s.Stock[Copper] == s.Limit(Copper) - 1 &&
            s.Stock[Tin] == 1 && s.Stock[Iron] == 31, "Crossing drains all inherited cargo");
    }

    static void DemolitionOrders()
    {
        var s = Start();
        s.Order(Drill1, new(46, 83));
        s.Order(Belt, new(48, 84));
        s.Step();
        var drill = s.At(new(46, 83))!;
        drill.Hp /= 2;
        s.Order(Belt, new(48, 85));
        var area = new SelectionArea(new(51, 86), new(47, 84));
        s.Dismantle(area);
        s.Dismantle(area);
        Check(s.Demolition.Count == 2 && s.Plans.Count == 0 && s.Buildings.Count == 3,
            "Reverse selection deduplicates footprints, cancels plans and protects core");
        for (int i = 1; i < Session.DismantleTicks; i++) s.Step();
        Check(s.Buildings.Count == 3, "No instant demolition");
        s.Step();
        Check(s.Buildings.Count == 2 && s.At(new(48, 84)) == null, "Dismantles one building at a time");
        s.Step();
        Check(s.ActiveDemolition == drill, "Second target in working range");
        s.Step(Vector2.UnitX);
        Check(s.ActiveDemolition == null && s.Buildings.Contains(drill), "Manual flight suspends demolition");
        RunFor(s, 1);
        Check(s.Buildings.Count == 1 && s.Buildings[0] == s.Core && s.Stock[Copper] == 115,
            "Dismantling refunds only remaining durability once");
        s.Order(Belt, new(48, 84));
        s.Step();
        s.Dismantle(area);
        s.Remove(s.Demolition.Single(), false);
        s.Order(Belt, new(48, 84));
        RunFor(s, 1);
        Check(s.Demolition.Count == 0 && s.At(new(48, 84)) != null, "Replacement survives destruction of queued target");
    }

    static void Logistics()
    {
        var center = new Cell(47, 82);
        foreach (var kind in new[] { Selector, Overflow, Underflow })
        {
            var s = Start();
            s.Stock[Aluminum] = 3;
            s.Order(kind, center);
            s.Order(Belt, center.Next(0));
            s.Order(Fast, center.Next(1), 1);
            s.Order(Belt, center.Next(3), 3);
            s.Step();
            s.At(center)!.Select = Copper;
            int first = kind == Underflow ? 1 : 0;
            Check(s.Send(center, 0, Copper) && s.At(center.Next(first)) is Conveyor { Cargo.Count: 1 },
                $"{kind} primary path");
            Check(s.Send(center, 0, Iron) && s.Send(center, 0, Tin) && !s.Send(center, 0, Coal)
                && s.Buildings.OfType<Conveyor>().All(b => b.Cargo.Count == 1),
                $"{kind} alternate paths and backpressure");
        }
        var line = Start();
        line.Stock[Aluminum] = 1;
        line.Order(Bridge, new(45, 82));
        line.Order(CopperWall, new(47, 82));
        line.Order(Bridge, new(50, 82));
        line.Order(Fast, new(51, 82));
        RunFor(line, 3);
        Check(line.Send(new(45, 82), 0, Tin) && line.At(new(51, 82)) is Conveyor { Cargo: [{ Item: Tin }] }
            && !line.Send(new(45, 82), 0, Iron), "Bridge crosses buildings and respects blocked exit");
        line.Remove(line.At(new(50, 82))!, false);
        RunFor(line, 1);
        Check(!line.Send(new(45, 82), 0, Copper), "Removed bridge stops transfer");

        var closed = Start();
        closed.Stock[Iron] = 100;
        foreach (var cell in new Cell(46, 77).Area(6))
            closed.Order(Overflow, cell);
        RunFor(closed, 2);
        Check(closed.Buildings.Count == 37 && !closed.Send(new(46, 77), 0, Iron)
            && closed.Buildings.All(b => !b.Routing) && closed.Send(closed.Core!.Pos, 0, Copper),
            "Closed gate grid terminates and releases routing guards");
    }

    static void SpawnRegion()
    {
        var s = Start();
        Check(s.Restricted(s.SpawnCenter + new Vector2(5, 0), false) &&
            !s.Restricted(s.SpawnCenter + new Vector2(5.3f, 0), false) &&
            s.Restricted(s.SpawnCenter + new Vector2(18, 0), true) &&
            !s.Restricted(s.SpawnCenter + new Vector2(19, 0), true), "Reduced exclusion radii");
        s.Lesson = -1;
        s.Clock = s.NextWave * Session.Rate - 1;
        var starts = new HashSet<Cell>();
        for (int i = 0; i <= 10 * Session.Rate; i++)
        {
            int count = s.Enemies.Count;
            s.Step();
            if (s.Enemies.Count == count) continue;
            var cell = Cell.At(s.Enemies[^1].Position);
            if (Vector2.DistanceSquared(cell.Center, s.SpawnCenter) > 9 || s.Tile(cell) == '#')
                throw new InvalidOperationException("Invalid enemy entrance");
            starts.Add(cell);
        }
        Check(starts.Count > 1, "First wave uses multiple entrances in six-cell disk");
    }

    static void EnemyRoutes()
    {
        var s = Start();
        var routes = new HashSet<Cell>();
        for (int lane = 0; lane < 3; lane++)
        {
            var enemy = new Swarm(s.Spawn) { Lane = lane };
            float before = s.Core!.Hp;
            for (int tick = 0; tick < Session.Rate * 100 && s.Core.Hp == before; tick++)
            {
                enemy.Move(s);
                if (tick == 16 * Session.Rate) routes.Add(Cell.At(enemy.Position));
                if (s.Tile(Cell.At(enemy.Position)) == '#' || Math.Abs(enemy.Heading - enemy.PreviousHeading) > .321f)
                    throw new InvalidOperationException("Enemy clipped terrain or snapped its heading");
            }
            Check(s.Core.Hp < before, $"Approach {lane} reaches the core");
        }
        Check(routes.Count > 1, "Enemies from one entrance split across the sector");

        s = Start();
        var walker = new Crawler(new(46, 85));
        walker.Move(s);
        s.Order(CopperWall, new(47, 85));
        RunFor(s, 2);
        var wall = s.At(new(47, 85))!;
        for (int i = 0; i < Session.Rate * 9; i++) walker.Move(s);
        Check(wall.Hp == wall.Info.Life && s.Core!.Hp < 2000, "New wall is bypassed during a step");

        s = Start();
        var trapped = new Crawler(new(46, 85));
        for (int d = 0; d < 4; d++) s.Order(CopperWall, new Cell(46, 85).Next(d));
        RunFor(s, 8);
        for (int i = 0; i < Session.Rate; i++) trapped.Move(s);
        Check(!s.ClearCorner(new(46, 85), new(47, 84)), "Cannot squeeze between two walls");
        Check(s.Buildings.OfType<Wall>().Any(w => w.Hp < w.Info.Life), "Sealed route forces a breach");
        s.Remove(s.At(new(46, 84))!, false);
        for (int i = 0; i < 9 * Session.Rate; i++) trapped.Move(s);
        Check(s.Core!.Hp < 2000, "Enemy abandons breach after a passage opens");

        s = Start();
        s.Order(Belt, new(45, 84));
        s.Step();
        var raider = new Crawler(new(46, 85)) { Raider = true };
        for (int i = 0; i < 14 * Session.Rate; i++) raider.Move(s);
        Check(s.At(new(45, 84)) == null && s.Core!.Hp < 2000, "Raider destroys a side target and resumes the march");

        s = Start();
        s.Order(Belt, new(44, 84));
        s.Step();
        raider = new Crawler(new(46, 85)) { Raider = true };
        raider.Move(s);
        s.Remove(s.At(new(44, 84))!, false);
        for (int i = 0; i < 10 * Session.Rate; i++) raider.Move(s);
        Check(s.Core!.Hp < 2000, "Raider resumes the march if its target disappears");
    }

    static void WireOrders()
    {
        foreach (var kind in new[] { Battery, Bank, Burner, Solar, Wind })
        {
            var s = Start();
            s.Stock[Aluminum] = s.Stock[Bronze] = 10;
            s.Order(kind, new(45, 82));
            s.Step();
            var node = s.At(new(45, 82))!;
            Check(node != null && s.Connect(node, s.Core!) && s.Manual.Count == 1 &&
                s.Connect(node, s.Core!) && s.Manual.Count == 0, $"{kind} starts and removes a wire");
        }
        var game = Start();
        var core = game.Core!;
        var end = new Cell(40, 85);
        Check(!game.CanWire(core, core.Pos) && !game.CanWire(core, end.Next(2)) &&
            game.CanWire(core, end) && game.Order(Pole, end, wire: core.Pos), "Wire range and pole preview");
        RunFor(game, 2);
        Check(game.At(end) is { Kind: Pole } pole && game.Manual.Single().Has(pole) &&
            game.Stock[Copper] == 117, "Wire builds and connects one pole");
    }

    static void RobotShots()
    {
        var s = Start();
        var near = new Crawler(new(53, 85));
        var far = new Crawler(new(57, 85));
        s.Enemies.AddRange([far, near]);
        var aim = s.Robot + Vector2.UnitX;
        s.Step(aim: aim);
        Check(near.Hp == 37 && far.Hp == 40, "Shot hits first enemy along cursor direction");
        s.Enemies.Remove(near);
        for (int i = 1; i < Session.Rate / 2; i++) s.Step(aim: aim);
        Check(far.Hp == 40, "Robot reloads for half a second");
        s.Step(aim: aim);
        Check(far.Hp == 37, "Robot reaches seven cells");
        s = Start();
        var outside = new Crawler(new(58, 85));
        var sounds = new List<string>();
        s.Sound = sounds.Add;
        s.Enemies.Add(outside);
        s.Step(aim: aim);
        Check(outside.Hp == 40 && s.Effects.Single().To == s.Robot + 7 * Vector2.UnitX, "Miss stops at seven cells");
        RunFor(s, 1);
        Check(s.Effects.Count == 0, "Training clears shot effects");
        s.Hit(s.Robot, outside, 40, Cannon);
        s.Hit(s.Robot, outside, 1, Cannon);
        Check(sounds.SequenceEqual(["robot", "boom"]), "Only the lethal hit triggers explosion audio");
        for (int i = 0; i < 7; i++) s.Step();
        Check(s.Effects.Count == 1 && s.Effects[0].Type == Hub, "Smoke outlasts the impact");
        for (int i = 0; i < 15; i++) s.Step();
        Check(s.Effects.Count == 0, "Explosion expires after smoke clears");
        s = Start();
        s.Map[85] = s.Map[85].Remove(52, 1).Insert(52, "#");
        s.Enemies.Add(near);
        s.Step(aim: aim);
        Check(near.Hp == 37 && s.Effects.Single().To.X == 52, "Cliff stops shot");
        s = Start();
        s.Map[85] = s.Map[85].Remove(52, 1).Insert(52, "#");
        s.Map[86] = s.Map[86].Remove(51, 1).Insert(51, "#");
        s.Robot = new(51.5f, 85.5f);
        s.Step(aim: s.Robot + Vector2.One);
        Check(Vector2.Distance(s.Effects.Single().To, new(52, 86)) < .001f, "Diagonal shot stops between cliffs");
        s = Start();
        s.Lesson = -1;
        s.Enemies.Add(near);
        s.Step();
        Check(near.Hp == 37 && s.Effects.Count == 0, "Robot waits for manual fire");
    }

    public static void Run()
    {
        // Validate the shipped map independently of the scripted playthrough.
        _ = new Session();
        Console.WriteLine("GODOT_MAP_OK");
        RobotShots();
        CombatAndPower();
        WallConstruction();
        FileRecovery();
        WireOrders();
        Logistics();
        SpawnRegion();
        EnemyRoutes();
        BeltRoutes();
        var s = Start(fresh: true);
        Check(s.FirstOutput(new(52, 85), 0) == 2, "New belt finds a core input");
        Check(s.FirstOutput(new(48, 84), 3, new(48, 85)) == 0, "Stroke end turns into adjacent core");
        Check(!s.Valid(Hub, new(45, 82)) && !s.Valid(Belt, s.Spawn), "Forbidden cells");
        for (int i = 0; i < 18; i++)
            s.Step(Vector2.UnitX);
        s.Order(Drill1, new(46, 83));
        s.Order(Belt, new(48, 84));
        RunFor(s, 10);
        Check(s.Lesson == 3 && s.Delivered && s.Clock == 0, "Training, production and delivery");
        s.Mining = new Cell(55, 83);
        RunFor(s, 35);
        s.Mining = null;
        Check(s.Research(Overflow, _ => true), "Research the first gate from mined stock");
        SupplyRow(s, 47, 81, 50);
        RunFor(s, 55);
        Check(s.Lesson == -1 && s.Clock > 0, "Two supplied towers start preparation");
        Check(s.Research(Drill2, _ => true), "Research drill II before upgrading");
        s.Order(Drill2, new(46, 83));
        RunFor(s, 65);
        SupplyRow(s, 46, 78, 49);
        RunFor(s, 60);
        Check(s.Buildings.OfType<Turret>().Count() == 5 && s.WaveIndex == 1, "Five towers from real production");
        // Shield the supply lines and leave an approach covered by the two southern guns.
        Check(s.Research(CopperWall, _ => true), "Research walls from production stock");
        for (int x = 45; x <= 52; x++)
        for (int y = 77; y <= 87; y++)
        {
            if (x == 52 && y is 84 or 85) continue;
            if (x is 45 or 52 || y is 77 or 87) s.Order(CopperWall, new(x, y));
        }
        RunFor(s, 200);
        Check(s.Buildings.OfType<Wall>().Count() == 32, $"Copper perimeter protects ammunition supply: {s.Buildings.OfType<Wall>().Count()} walls, {s.Plans.Count} plans, {s.Stock[Copper]} copper, {s.Kills} kills");
        RunFor(s, 1000);
        Check(s.Won && s.Kills == 456, $"Victory: kills={s.Kills} wave={s.WaveIndex} hp={s.Core!.Hp} time={s.Clock / 24} ore={s.Stock[0]}");
        s = Start();
        s.Lesson = -1;
        RunFor(s, 1200);
        Check(s.Lost && !s.Won, "Undefended core lost");
        s = Start();
        s.Order(Fast, new(47, 85));
        s.Step();
        Check(s.At(new(47, 85)) == null, "Unfunded plan waits");
        s.Stock[Aluminum] = 1;
        s.Step();
        Check(s.At(new(47, 85)) is Conveyor, "Construction resumes automatically");
        s.Order(Belt, new(48, 85));
        s.Step();
        s.Stock[0] = 150;
        var belt = (Conveyor)s.At(new(48, 85))!;
        s.Send(belt.Pos, 0, Copper);
        RunFor(s, 1);
        Check(belt.Cargo is [{ Item: Copper }], "Full core backs up");
        s.Stock[0]--;
        s.Step();
        Check(belt.Cargo.Count == 0 && s.Stock[0] == 150, "Delivery resumes");
        Backpressure(Belt);
        Backpressure(Fast);
        QueuedUpgrade();
        DemolitionOrders();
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
        Check(s.At(new(47, 82)) is Conveyor { Cargo: [{ Input: 3, Item: Copper }, ..] }, "Drill feeds adjacent elbow");
        s = Start();
        s.Order(Belt, new(50, 81), 1);
        s.Step();
        Check(s.FirstOutput(new(51, 81), 1, new(51, 80)) == 1, "Parallel belts remain independent");
        BeltTiming(Belt, 6);
        BeltTiming(Fast, 4);
        s = Start();
        s.Lesson = -1;
        Check(s.Limit(Copper) == 480 && s.Limit(Iron) == 300, "Core capacity by resource");
        s.Order(Belt, new(48, 84));
        s.Order(Belt, new(52, 84));
        RunFor(s, 2);
        Check(s.Limit(Copper) == 480 && s.Stock[Copper] == 118 && s.Buildings.OfType<Conveyor>().All(c => c.Cargo.Count == 0),
            "Core never feeds adjacent belts");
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
            var nearby = new Crawler(new(49, 79));
            if (k == Mortar) s.Enemies.Add(nearby);
            s.Effects.Clear();
            gun.Fire(s);
            Check(enemy.Hp < 40, k + " damage");
            var shots = s.Effects.Where(e => e.Type == k).ToArray();
            Check(shots.Length == (k == Scatter ? 6 : 1) && shots.All(e => e.From == gun.Center && e.To == enemy.Position),
                k + " shots originate at the firing turret");
            if (k == Scatter)
                Check(shots.Select(e => e.Pellet).SequenceEqual(Enumerable.Range(0, 6)), "Six separate pellet paths");
            if (k == Mortar)
                Check(nearby.Hp == nearby.Max - 50 && s.Effects.Count(e => e.Type == Hub && e.Start == s.Ticks + 5) == 2, "One shell damages both enemies");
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
        RunFor(s, 6);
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
        Check(s.At(new(55, 83)) is Conveyor { Cargo: [{ Item: Bronze }, ..] }, "Bronze after 2 seconds");
        s = Start();
        s.Order(Cross, new(48, 84));
        s.Order(Belt, new(48, 85), 1);
        s.Step();
        Check(s.Send(new(48, 84), 1, Iron) && s.Send(new(48, 84), 0, Copper), "Independent crossing");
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
        s.Send(old.Pos, 3, Tin);
        s.Stock[Aluminum] = 1;
        s.Order(Fast, old.Pos, 1);
        s.Step();
        Check(s.At(old.Pos) is Conveyor { Kind: Fast, Dir: 0, Cargo: [{ Item: Tin, Input: 3 }] } && s.Stock[Aluminum] == 0 && s.Stock[Iron] == 30, "Upgrade preserves cargo and refunds iron");
        s = Start();
        s.Order(Belt, new(48, 84));
        s.Step();
        s.Order(Belt, new(48, 84), 1);
        s.Step();
        Check(s.At(new(48, 84))?.Kind == Cross, "Automatic crossing");
        s = Start();
        s.Lesson = -1;
        float light = s.Snow;
        RunFor(s, 3);
        float wind = s.Snow;
        Check(light > 0 && wind > 3 * light, "Light snow intensifies in wind");
        s.Clock = 220 * 24 - 1;
        s.Step();
        Check(s.Sky == 2 && s.Snow < wind && s.Snow > light, "Smooth weather transition");
        foreach (var change in s.Rules.Weather.Skip(2).Take(4))
        {
            s.Clock = change[0] * Session.Rate - 1;
            RunFor(s, 3);
            if (s.Sky == 3) Check(s.Snow > wind, "Snowfall is denser than wind");
            if (s.Sky == 4) Check(s.Snow == 1, "Blizzard reaches full density");
        }
        Check(s.Sky == 0 && s.Snow == light, "Light snow persists in calm weather");
        s = Start();
        for (int i = 0; i < 10; i++)
            s.Order(Pole, new(46 + i, 81));
        RunFor(s, 1);
        var poles = s.Buildings.Where(b => b.Kind == Pole).ToArray();
        for (int i = 1; i <= 8; i++)
            s.Connect(poles[0], poles[i]);
        s.Step();
        Check(s.Wires.Count(w => w.Has(poles[0])) == 8 && !s.Connect(poles[0], poles[9]), "Pole limited to eight connections");
        s.Connect(poles[0], poles[1]);
        int copper = s.Stock[Copper];
        s.Order(Pole, new(46, 82), wire: poles[0].Pos);
        s.Order(Pole, new(47, 82), wire: poles[0].Pos);
        RunFor(s, 1);
        Check(s.Stock[Copper] == copper - 3 && s.Manual.Count == 8 && s.Plans.Count == 0,
            "Only one queued pole can use the last port");
        s = Start();
        s.Order(Selector, new(48, 84));
        s.Step();
        var sorter = s.At(new(48, 84))!;
        Check(!s.Send(sorter.Pos, 0, Iron) && sorter.Warning != "", "Unconfigured selector blocks item");
        sorter.Select = Iron;
        Check(s.Send(sorter.Pos, 0, Iron), "Selected resource goes straight");
        s = Start();
        s.Order(Router, new(47, 84));
        s.Order(Belt, new(48, 84));
        s.Order(Belt, new(47, 85), 1);
        s.Step();
        Check(s.Send(new(47, 84), 0, Tin) && s.Send(new(47, 84), 0, Iron)
            && s.At(new(48, 84)) is Conveyor { Cargo: [{ Item: Tin }, ..] } && s.At(new(47, 85)) is Conveyor { Cargo: [{ Item: Iron }, ..] }, "Round-robin router");
        s = Start();
        s.Order(Drill1, new(46, 83));
        s.Step();
        Array.Clear(s.Stock);
        s.Order(Belt, new(48, 84));
        s.Step();
        Check(s.At(new(48, 84)) == null && !s.Funded(s.Plans.Single()), "Empty stock leaves a blueprint");
        s.Stock[Copper] = 1;
        s.Step();
        Check(s.At(new(48, 84)) is Conveyor && s.Stock.Sum() == 0, "Construction charges stock once");
        s.Remove(s.At(new(48, 84))!, true);
        Check(s.Stock[Copper] == 1, "Dismantling refunds construction");
        s.Order(Fast, new(48, 84));
        s.Step();
        Check(s.At(new(48, 84)) == null && s.Plans.Count == 1, "Fast belt waits for aluminum");
        s.Stock[Aluminum] = 1;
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
        Check(s.Lesson == 3 && s.Stock[0] == 150 && s.At(new(48, 84)) is Conveyor { Cargo: [{ Item: Copper }, ..] },
            "Full core accepts the tutorial objective without losing cargo");
        s.Lesson = -1;
        RunFor(s, 2);
        Check(s.Stock[0] > 150 && s.WaveIndex == 0, "Training cap lifted");
    }
}

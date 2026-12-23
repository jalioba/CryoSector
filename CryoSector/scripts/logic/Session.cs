using System.Numerics;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

// Все координаты симуляции в клетках.
public partial class Session
{
    public const int Size = 100, Rate = 24;
    public const float Dt = 1f / Rate;
    public readonly string[] Floor, Map;
    public readonly Balance Rules;
    public readonly Wave[] Waves;
    public const int StartingCopper = 120, StartingIron = 30;
    public float CoreHealth => Core == null ? 0 : Math.Clamp(Core.Hp / Core.Info.Life, 0, 1);
    public readonly Cell Spawn;
    // Even diameter: the centre lies between four cells.
    public Vector2 SpawnCenter => new(Spawn.X + 1, Spawn.Y + 1);
    public bool Restricted(Vector2 point, bool core) =>
        Vector2.Distance(point, SpawnCenter) <= (core ? Rules.CoreRadius : Rules.BuildRadius);
    public readonly List<Building> Buildings = [];
    readonly List<RepairStation> stations = [];
    public IReadOnlyList<RepairStation> Stations => stations;
    readonly Building?[,] grid = new Building[Size, Size];
    public Building? Core
    {
        get; private set;
    }
    public Vector2 Robot;
    Cell? mining;
    public Cell? Mining
    {
        get => mining;
        set
        {
            if (value != mining)
                mined = 0;
            mining = value;
        }
    }
    public int[] Stock = Price(StartingCopper, StartingIron);
    const int CoreCapacity = 480;
    public int Lesson = -1;
    public float Distance;
    public bool Delivered;
    public int Ticks, Clock, Kills, WaveIndex, WeatherIndex;
    const float LightSnow = .16f;
    public float Snow { get; private set; } = LightSnow;
    public int Sky => Rules.Weather[WeatherIndex][1];
    public int NextWave => Rules.Preparation + WaveIndex * Rules.Interval;
    public bool Lost => Core?.Hp <= 0;
    public bool Won => !Lost && WaveIndex == Waves.Length && pending.Count == 0 && Enemies.Count == 0;
    public Action<string>? Sound;
    public string Notice = "";
    public int NoticeUntil;
    public void Tell(string message)
    {
        Notice = message;
        NoticeUntil = Ticks + 72;
    }

    public Difficulty Mode { get; }

    public Session(Difficulty mode = Difficulty.Normal) : this(PathOf, mode) { }

    internal Session(Func<string, string> path, Difficulty mode = Difficulty.Normal)
    {
        Rules = SectorFiles.Balance(path);
        Mode = mode;
        Waves = SectorFiles.Waves(path, Rules, mode);
        Floor = SectorFiles.Lines(path, $"level{SectorNumber}_floor.txt");
        Map = SectorFiles.Lines(path, $"level{SectorNumber}.txt");
        if (Floor.Length != Size || Floor.Any(row => row.Length != Size || row.Any(c => !".ir".Contains(c))))
            throw new InvalidMapException($"Слой поверхности должен иметь размер {Size}×{Size} и содержать только . i r");
        if (Map.Length != Size || Map.Any(s => s.Length != Size || s.Any(c => !".#SMFTC".Contains(c))) ||
           Map.Sum(s => s.Count(c => c == 'S')) != 1)
            throw new InvalidMapException($"Нужна карта {Size}×{Size} с одной точкой S и символами . # M F T C");
        int y = Array.FindIndex(Map, s => s.Contains('S'));
        Spawn = new(Map[y].IndexOf('S'), y);
    }
    public static bool Inside(Cell p) => p.X >= 0 && p.X < Size && p.Y >= 0 && p.Y < Size;
    public char Tile(Cell p) => Inside(p) ? Map[p.Y][p.X] : '#';
    public Building? At(Cell p) => Inside(p) ? grid[p.X, p.Y] : null;
    public int Limit(int r) => Lesson < 0 ? (int)(CoreCapacity / Rules.Values[r]) : r switch { Copper => 150, Iron => 50, _ => 30 };
    public bool Deposit(int r)
    {
        if (Stock[r] >= Limit(r))
            return false;
        Stock[r]++;
        return true;
    }
    public bool Land(Cell pos)
    {
        if (Core != null || !Valid(Hub, pos))
            return false;
        Core = Add(Hub, pos, 0);
        if (!FindEntrances())
        {
            var rejected = Core;
            Core = null;
            Remove(rejected, false);
            Tell("Нет пути до ядра. Выберите другую площадку.");
            return false;
        }
        NoticeUntil = 0;
        Robot = Core.Center;
        Lesson = 0;
        return true;
    }
    Building Add(Kind kind, Cell pos, int dir)
    {
        Building b = kind switch
        {
            >= Drill1 and <= Drill3 => new Drill(kind, pos, this),
            Belt or Fast => new Conveyor(kind, pos),
            Furnace => new Smelter(pos),
            Mender => new RepairStation(pos),
            >= CopperWall and <= BronzeWall => new Wall(kind, pos),
            >= Cannon and <= Missile => Turret.Create(kind, pos),
            _ => new Building(kind, pos)
        };
        b.Dir = dir;
        Buildings.Add(b);
        InvalidateRoutes();
        if (b is RepairStation station) stations.Add(station);
        foreach (var c in pos.Area(b.Info.Size))
            grid[c.X, c.Y] = b;
        if (b.Electric)
            dirty = true;
        return b;
    }
    public void Remove(Building b, bool salvage)
    {
        if (b == Core || !Buildings.Remove(b))
            return;
        InvalidateRoutes();
        foreach (var c in b.Pos.Area(b.Info.Size))
            grid[c.X, c.Y] = null;
        foreach (var station in stations)
            if (station.Target == b) station.ClearTarget();
        if (b is RepairStation removed) stations.Remove(removed);
        ForgetTarget(b);
        Plans.RemoveAll(p => p.Old == b || p.Wire == b.Pos);
        if (b.Electric)
        {
            dirty = true;
            Manual.RemoveAll(w => w.A == b || w.B == b);
        }
        if (salvage)
        {
            for (int i = 0; i < Stock.Length; i++)
                Stock[i] = Math.Min(Limit(i), Stock[i] + (int)(b.Paid[i] * b.Hp / b.Info.Life));
            Sound?.Invoke("remove");
        }
    }

    double mined;
    void Mine()
    {
        if (Mining is Cell p)
        {
            int r = Symbols.IndexOf(Tile(p));
            if (r < 0 || At(p) != null)
                Mining = null;
            else if (Fly(p.Center, 1))
            {
                mined += Dt / Rules.Values[r];
                if (mined >= 1)
                    mined = Deposit(r) ? mined - 1 : 1;
            }
        }
    }

    public void Step(Vector2 move = default, Vector2? aim = null)
    {
        if (Core == null || Lost || Won)
            return;
        Ticks++;
        Effects.RemoveAll(e => Ticks - e.Start > e.Lifetime);
        if (aim is Vector2 point) FireRobot(point);
        if (move != default)
        {
            DismantleProgress = 0;
            Mining = null;
            var start = Robot;
            Robot = Vector2.Clamp(Robot + Vector2.Normalize(move) * 8 * Dt, new(.5f), new(Size - .5f));
            Distance += Vector2.Distance(start, Robot);
        }
        else Work();
        bool training = Lesson >= 0;
        if (!training)
        {
            Clock++;
            if (WeatherIndex + 1 < Rules.Weather.Length && Clock >= Rules.Weather[WeatherIndex + 1][0] * Rate)
                WeatherIndex++;
        }
        float weather = Sky switch
        {
            1 => .56f, // wind
            2 => .32f, // clouds
            3 => .75f, // snowfall
            4 => 1f,   // blizzard
            _ => LightSnow
        };
        Snow += Math.Clamp(weather - Snow, -Dt / 3, Dt / 3);
        foreach (var station in stations) station.Acquire(Buildings);
        Power();
        foreach (var station in stations) station.Restore(this);
        Transport();
        if (training)
        {
            bool done = Lesson switch
            {
                0 => Distance >= 5,
                1 => Buildings.OfType<Drill>().Any(d => d.Streams.Any(stream => stream.Resource == Copper)),
                2 => Delivered,
                3 => Buildings.Any(b => b.Kind == Cannon),
                _ => Buildings.OfType<Turret>().Count(t => t.Kind == Cannon && t.Ammo.Count(a => a == Copper) >= 10) >= Lesson - 3
            };
            if (done && ++Lesson == 6)
                Lesson = -1;
        }
        else Combat();
    }
}

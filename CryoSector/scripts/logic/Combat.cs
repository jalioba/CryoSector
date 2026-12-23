using System.Numerics;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Ore;
using static CryoSector.Logic.Catalog;

namespace CryoSector.Logic;

public class Wall(Kind kind, Cell pos) : Building(kind, pos)
{
    public float Absorb(float damage, bool ranged) => Kind switch
    {
        IronWall when !ranged => damage * .75f,
        BronzeWall when ranged => damage * .625f,
        _ => damage
    };
}

public class Crawler(Cell spawn) : Enemy(spawn, 40, 1.5f, 1)
{
    internal const int Damage = 18;
    protected override int Attack() => Damage;
}
public class Swarm(Cell spawn) : Enemy(spawn, 15, 3.75f, .5f)
{
    internal const int Damage = 6;
    protected override int Attack() => Damage;
}

public record Effect(Vector2 From, Vector2 To, Kind? Type, int Start, int Pellet = 0, float? AimDegrees = null)
{
    public static int FlightTicks(Kind? type) => type switch
    {
        Mortar or Missile => 5, Rapid => 2, Cannon or Scatter or Flame => 3, _ => 0
    };
    public int Lifetime => Type switch { Hub => 18, Mortar or Missile => 9, Rapid => 4, _ => 6 };
}
public abstract class Turret(Kind kind, Cell pos, int[] accepts, int perUnit, int limit, int fuelLimit, double rate, int damage) : Building(kind, pos)
{
    public readonly int[] Accepts = accepts;
    public readonly int FuelLimit = fuelLimit;
    public List<int> Ammo = [], Fuel = [];
    public int FuelPriority = -1;
    int shots, burn, multiplier = 1;
    double ready = 1;
    public bool Empty => shots == 0 && Ammo.Count == 0 || FuelLimit > 0 && burn == 0 && Fuel.Count == 0;
    public float Angle;
    public bool Load(int r)
    {
        if (Accepts.Contains(r))
        {
            if (Ammo.Count >= limit)
                return false;
            Ammo.Add(r);
            return true;
        }
        if (FuelLimit > 0 && r is Coal or Sulfur)
        {
            if (Fuel.Count >= FuelLimit)
                return false;
            Fuel.Add(r);
            return true;
        }
        Warning = Names[r] + " · нужен сортировщик";
        return false;
    }
    static int Pop(List<int> list, int priority)
    {
        int i = Math.Max(0, list.IndexOf(priority));
        int r = list[i];
        list.RemoveAt(i);
        return r;
    }
    public void Fire(Session s)
    {
        if (ready < 1)
            ready += rate * Efficiency / Session.Rate;
        if (Empty || Efficiency <= 0 || ready < .999999)
            return;
        var targets = s.Enemies.Count == 0 ? Array.Empty<Enemy>() : s.Targets(Center, Info.Range);
        if (targets.Length == 0) { ready = 1; return; }
        if (shots == 0)
        {
            Pop(Ammo, Select);
            shots = perUnit;
        }
        if (FuelLimit > 0)
        {
            if (burn == 0)
            {
                bool sulfur = Pop(Fuel, FuelPriority) == Sulfur;
                burn = sulfur ? 2 : 3;
                multiplier = sulfur ? 2 : 1;
            }
            burn--;
        }
        shots--;
        ready -= 1;
        var aim = targets[0].Position - Center;
        Angle = MathF.Atan2(aim.Y, aim.X) * 180 / MathF.PI;
        Shoot(s, targets, damage * multiplier);
        s.Sound?.Invoke(Kind switch
        {
            Rapid => "rapid",
            Laser => "laser",
            Missile or Mortar => "heavy",
            _ => "cannon"
        });
    }
    protected virtual void Shoot(Session s, Enemy[] targets, int damage) => s.Hit(Center, targets[0], damage, Kind);
    protected Enemy[] Cone(Enemy[] targets)
    {
        var dir = Vector2.Normalize(targets[0].Position - Center);
        return targets.Where(e => e == targets[0] || Vector2.Dot(dir, Vector2.Normalize(e.Position - Center)) >= .8660254f).ToArray();
    }
    public static Turret Create(Kind k, Cell p) => k switch
    {
        Cannon => new BasicGun(p),
        Rapid => new MachineGun(p),
        Scatter => new Shotgun(p),
        Flame => new Flamethrower(p),
        Laser => new BeamGun(p),
        Mortar => new MortarGun(p),
        Missile => new Launcher(p),
        _ => throw new ArgumentException()
    };
}
public class BasicGun(Cell p) : Turret(Cannon, p, [Copper, Iron], 4, 10, 0, 2, 5);
public class MachineGun(Cell p) : Turret(Rapid, p, [Copper, Iron], 5, 20, 0, 5, 5);
public class BeamGun(Cell p) : Turret(Laser, p, [Crystal], 10, 4, 0, 2, 20);
public class Launcher(Cell p) : Turret(Missile, p, [Bronze], 1, 10, 5, .5, 60);
public class Shotgun(Cell p) : Turret(Scatter, p, [Iron, Tin], 2, 10, 0, 1, 5)
{
    protected override void Shoot(Session s, Enemy[] targets, int damage)
    {
        var cone = Cone(targets);
        for (int i = 0; i < 6; i++)
            s.Hit(Center, cone[i % cone.Length], damage, Kind, i, Angle);
    }
}
public class Flamethrower(Cell p) : Turret(Flame, p, [Copper], 6, 10, 30, 3, 6)
{
    protected override void Shoot(Session s, Enemy[] targets, int damage)
    {
        foreach (var e in Cone(targets).Take(3))
            s.Hit(Center, e, damage, Kind, aimDegrees: Angle);
    }
}
public class MortarGun(Cell p) : Turret(Mortar, p, [Iron, Bronze], 1, 8, 4, .4, 50)
{
    protected override void Shoot(Session s, Enemy[] targets, int damage)
    {
        var target = targets[0];
        base.Shoot(s, targets, damage);
        foreach (var e in s.Targets(target.Position, 2))
            if (e != target && s.Visible(Center, e.Position))
                s.Damage(e, damage / 2, Kind);
    }
}

public partial class Session
{
    public List<Enemy> Enemies = [];
    public List<Effect> Effects = [];
    readonly Queue<(int Time, bool Quick)> pending = new();
    int robotReady, alarm;
    readonly List<Cell> entrances = [];
    readonly Random spawnRandom = new(42), roleRandom = new(93);
    bool FindEntrances()
    {
        var field = RouteField(1);
        foreach (var p in new Cell(Spawn.X - 2, Spawn.Y - 2).Area(6))
            if (Inside(p) && field[p.X, p.Y] != int.MaxValue && Vector2.DistanceSquared(p.Center, SpawnCenter) <= 9)
                entrances.Add(p);
        return entrances.Count > 0;
    }
    public bool Visible(Vector2 from, Vector2 to)
    {
        var delta = to - from;
        float distance = delta.Length();
        return distance == 0 || Trace(from, delta / distance, distance) >= distance;
    }

    float Trace(Vector2 origin, Vector2 direction, float distance)
    {
        // Trace tile boundaries so a shot cannot cross even the corner of a cliff.
        var cell = Cell.At(origin);
        int dx = Math.Sign(direction.X), dy = Math.Sign(direction.Y);
        float stepX = dx == 0 ? float.PositiveInfinity : Math.Abs(1 / direction.X);
        float stepY = dy == 0 ? float.PositiveInfinity : Math.Abs(1 / direction.Y);
        float x = dx == 0 ? stepX : (cell.X + (dx > 0 ? 1 : 0) - origin.X) / direction.X;
        float y = dy == 0 ? stepY : (cell.Y + (dy > 0 ? 1 : 0) - origin.Y) / direction.Y;
        while (Math.Min(x, y) < distance)
        {
            float edge = Math.Min(x, y);
            if (x == y && Tile(new(cell.X + dx, cell.Y)) == '#' && Tile(new(cell.X, cell.Y + dy)) == '#')
            {
                distance = edge;
                break;
            }
            if (x == edge) { cell = new(cell.X + dx, cell.Y); x += stepX; }
            if (y == edge) { cell = new(cell.X, cell.Y + dy); y += stepY; }
            if (Tile(cell) == '#') { distance = edge; break; }
        }
        return distance;
    }

    public Enemy[] Targets(Vector2 from, int range) => Enemies.Where(e => e.Hp > 0 && Vector2.DistanceSquared(e.Position, from) <= range * range &&
        Visible(from, e.Position)).OrderBy(e => Vector2.DistanceSquared(e.Position, from)).ToArray();
    public void Hit(Vector2 origin, Enemy e, int damage, Kind? type, int pellet = 0, float? aimDegrees = null)
    {
        Effects.Add(new(origin, e.Position, type, Ticks, pellet, aimDegrees));
        Damage(e, damage, type);
    }

    // Splash damage belongs to the original shell and emits no extra shots.
    internal void Damage(Enemy e, int damage, Kind? type)
    {
        e.Hp -= damage;
        if (e.Hp <= 0 && e.Hp + damage > 0)
        {
            Sound?.Invoke("boom");
            Effects.Add(new(e.Position, e.Position, Hub, Ticks + Effect.FlightTicks(type)));
        }
    }
    public const int RobotRange = 7;

    void FireRobot(Vector2 aim)
    {
        var delta = aim - Robot;
        if (Ticks < robotReady || delta.LengthSquared() < .00001f) return;
        robotReady = Ticks + Rate / 2;
        var direction = Vector2.Normalize(delta);
        float distance = Trace(Robot, direction, RobotRange);

        Enemy? target = null;
        foreach (var enemy in Enemies)
        {
            var offset = enemy.Position - Robot;
            float along = Vector2.Dot(offset, direction);
            if (enemy.Hp <= 0 || along < 0 || along > distance || offset.LengthSquared() > RobotRange * RobotRange)
                continue;
            if ((offset - along * direction).LengthSquared() > .45f * .45f) continue;
            distance = along;
            target = enemy;
        }
        if (target != null) Hit(Robot, target, 3, null);
        else Effects.Add(new(Robot, Robot + direction * distance, null, Ticks));
        Sound?.Invoke("robot");
    }

    void Combat()
    {
        if (WaveIndex < Waves.Length && Clock >= NextWave * Rate)
        {
            var wave = Waves[WaveIndex++];
            Sound?.Invoke("wave");
            int count = wave.Crawlers + wave.Swarm;
            for (int i = 0; i < count; i++)
                pending.Enqueue((Clock + (int)Math.Round(i * wave.Delay * Rate),
                (i + 1) * wave.Swarm / count != i * wave.Swarm / count));
        }
        while (pending.TryPeek(out var entry) && entry.Time <= Clock)
        {
            pending.Dequeue();
            var start = entrances[spawnRandom.Next(entrances.Count)];
            Enemy enemy = entry.Quick ? new Swarm(start) : new Crawler(start);
            enemy.Lane = roleRandom.Next(3);
            enemy.Raider = roleRandom.Next(4) == 0;
            Enemies.Add(enemy);
        }
        foreach (var b in Buildings)
            if (b is Turret gun) gun.Fire(this);
        if (Enemies.Count == 0) return;
        Kills += Enemies.RemoveAll(e => e.Hp <= 0);
        float hp = Core!.Hp;
        foreach (var enemy in Enemies)
        {
            enemy.Move(this);
            if (Lost)
                break;
        }
        if (Core.Hp < hp && Ticks >= alarm)
        {
            Sound?.Invoke("alarm");
            alarm = Ticks + Rate;
        }
    }
}

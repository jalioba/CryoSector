using System.Numerics;

namespace CryoSector.Logic;

public partial class Session
{
    const int Breach = 250000; // More expensive than any walkable detour on a 100×100 map.
    internal int RouteRevision { get; private set; }
    readonly Random navigationRandom = new(73);
    readonly int[,] busyUntil = new int[Size, Size];
    readonly int[][,] routes = new int[3][,];
    readonly bool[] current = new bool[3];
    void InvalidateRoutes()
    {
        RouteRevision++;
        Array.Clear(current);
    }

    // Moving diagonally requires clearance on both sides. Attacks are cardinal.
    internal bool ClearCorner(Cell a, Cell b) => a.X == b.X || a.Y == b.Y ||
        (Open(new(a.X, b.Y)) && Open(new(b.X, a.Y)));
    bool Open(Cell p) => Tile(p) != '#' && At(p) == null;

    static Cell Adjacent(Cell p, int i) => i < 4 ? p.Next(i) : p.Next(i).Next(i + 1);

    // Reverse Dijkstra. Flanking groups favour opposite sides of the spawn-core axis.
    int[,] RouteField(int lane)
    {
        if (current[lane]) return routes[lane];
        var cost = routes[lane] ??= new int[Size, Size];
        for (int x = 0; x < Size; x++)
        for (int y = 0; y < Size; y++)
            cost[x, y] = int.MaxValue;
        var queue = new PriorityQueue<Cell, int>();
        foreach (var p in Core!.Pos.Area(Core.Info.Size))
        {
            cost[p.X, p.Y] = 0;
            queue.Enqueue(p, 0);
        }
        var axis = Vector2.Normalize(Core.Center - SpawnCenter);
        var side = new Vector2(-axis.Y, axis.X) * (lane - 1);
        while (queue.TryDequeue(out var p, out int value))
        {
            if (cost[p.X, p.Y] != value) continue;
            float offset = Vector2.Dot(p.Center - SpawnCenter, side);
            int weight = 14 + (int)Math.Clamp(offset * .65f, -6, 6);
            int barrier = At(p) is Building b && b != Core ? Breach : 0;
            for (int i = 0; i < 8; i++)
            {
                var n = Adjacent(p, i);
                if (Tile(n) == '#' || i >= 4 && (At(p) != null || !ClearCorner(n, p))) continue;
                int total = value + barrier + (i < 4 ? weight : weight * 14 / 10);
                if (total >= cost[n.X, n.Y]) continue;
                cost[n.X, n.Y] = total;
                queue.Enqueue(n, total);
            }
        }
        current[lane] = true;
        return cost;
    }

    internal Cell Advance(Cell p, int lane, Vector2 heading)
    {
        var cost = RouteField(lane);
        var best = p;
        float score = float.PositiveInfinity;
        for (int i = 0; i < 8; i++)
        {
            var n = Adjacent(p, i);
            if (Tile(n) == '#' || cost[n.X, n.Y] >= cost[p.X, p.Y]) continue;
            if (i >= 4 && (At(n) != null || !ClearCorner(p, n))) continue;
            // Stay on a strictly descending route even when a neighbour is occupied.
            if (At(n) == Core) return n;
            int penalty = At(n) == null ? 0 : Breach;
            if (cost[p.X, p.Y] - cost[n.X, n.Y] <= penalty) continue;
            var dir = Vector2.Normalize(n.Center - p.Center);
            float rank = cost[n.X, n.Y] + penalty + (i < 4 ? 0 : 6) - 3 * Vector2.Dot(heading, dir)
                + Math.Max(0, busyUntil[n.X, n.Y] - Ticks) + navigationRandom.Next(9);
            if (rank >= score) continue;
            score = rank;
            best = n;
        }
        busyUntil[best.X, best.Y] = Ticks + Rate / 2;
        return best;
    }
}

public abstract class Enemy(Cell spawn, float hp, float speed, float period)
{
    public Vector2 Position = spawn.Center;
    public Vector2 Previous { get; private set; } = spawn.Center;
    public float PreviousHeading { get; private set; }
    public float Hp = hp;
    public readonly float Max = hp;
    public float Heading { get; private set; }
    public float Strike { get; private set; }
    internal int Lane = 1;
    internal bool Raider;
    Cell cell = spawn, next = spawn;
    Building? victim;
    float timer, carry;
    int revision;
    bool facing;
    protected abstract int Attack();

    // A short, reachable diversion, once per raider. Keep the chosen target until
    // destruction or loss of access, rather than switching between nearby buildings.
    readonly Stack<Cell> diversion = new();
    Building? raid;
    void FindTarget(Session s)
    {
        var queue = new Queue<(Cell Point, int Distance)>();
        var parent = new Dictionary<Cell, Cell> { [cell] = cell };
        queue.Enqueue((cell, 0));
        while (queue.TryDequeue(out var step))
        for (int i = 0; i < 4; i++)
        {
            var n = step.Point.Next(i);
            if (s.Tile(n) == '#' || !parent.TryAdd(n, step.Point)) continue;
            if (s.At(n) is Building b)
            {
                if (b == s.Core || b is Wall) continue;
                raid = b;
                Raider = false;
                for (; n != cell; n = parent[n]) diversion.Push(n);
                return;
            }
            if (step.Distance < 3) queue.Enqueue((n, step.Distance + 1));
        }
    }

    Cell ChooseStep(Session s)
    {
        if (Raider) FindTarget(s);
        if (raid != null)
        {
            if (s.At(raid.Pos) == raid && diversion.TryPeek(out var n))
            {
                if (s.At(n) == raid) return n;
                if (s.At(n) == null) return diversion.Pop();
            }
            raid = null;
            diversion.Clear();
        }
        return s.Advance(cell, Lane, facing ? new(MathF.Cos(Heading), MathF.Sin(Heading)) : Vector2.Zero);
    }

    public void Move(Session s)
    {
        Previous = Position;
        PreviousHeading = Heading;
        Strike = Math.Max(0, Strike - Session.Dt * 5);
        if (cell == next || revision != s.RouteRevision && (victim != null || s.At(next) != null || !s.ClearCorner(cell, next)))
        {
            // Construction can cut off an in-progress step. Restart at the occupied cell.
            if (next != cell && Position != cell.Center)
            {
                cell = Cell.At(Position);
                next = cell;
                diversion.Clear();
            }
            if (Position == cell.Center) next = ChooseStep(s);
            revision = s.RouteRevision;
        }
        var delta = next.Center - Position;
        if (delta == Vector2.Zero) return;
        float aim = MathF.Atan2(delta.Y, delta.X);
        float turn = MathF.IEEERemainder(aim - Heading, MathF.Tau);
        Heading = facing ? Heading + Math.Clamp(turn, -.32f, .32f) : aim;
        if (!facing) PreviousHeading = Heading;
        facing = true;
        if (s.At(next) is Building target)
        {
            if (victim != target) timer = 0;
            victim = target;
            timer += Session.Dt;
            if (timer + 1e-6 >= period)
            {
                timer -= period;
                Strike = 1;
                target.Hp -= target is Wall wall ? wall.Absorb(Attack(), false) : Attack();
                if (target.Hp <= 0) s.Remove(target, false);
            }
            return;
        }
        victim = null;
        float step = speed * Session.Dt + carry;
        carry = 0;
        float distance = delta.Length();
        if (distance <= step + .00001f)
        {
            carry = Math.Max(0, step - distance);
            cell = next;
            Position = cell.Center;
        }
        else Position += delta * (step / distance);
    }
}

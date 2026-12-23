using System.Numerics;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

public class Building(Kind kind, Cell pos)
{
    public readonly Kind Kind = kind;
    public readonly Cell Pos = pos;
    public readonly Spec Info = All[kind];
    public Vector2 Center => Pos.Center + new Vector2((Info.Size - 1) * .5f);
    public float Hp = All[kind].Life;
    public int Dir;
    public int[] Paid = All[kind].Cost;
    public virtual int Demand => Info.Watts;
    public int[] Bin = new int[Ore.Names.Length];
    public bool Source => Kind == Hub || Kind is >= Pole and <= Bank;
    public bool Electric => Info.Watts > 0 || Kind == Hub || Kind >= Pole;
    public double Efficiency = 1, Energy, Rotation;
    public bool Routing;
    public int Select = -1;
    public int Input;
    public int Cursor;
    public string Warning = "";
    public Queue<(int Item, int Dir)>? Trapped;
    public virtual void Produce(Session s)
    {
        if (Trapped != null && Trapped.TryPeek(out var t) && s.Send(Pos.Next(t.Dir), t.Dir, t.Item))
            Trapped.Dequeue();
    }
}

public readonly record struct Parcel(int Item, int Input, int PreviousInput, int Progress = 0);

public class Conveyor(Kind kind, Cell pos) : Building(kind, pos)
{
    public const int Capacity = 3, Gap = Session.Rate / Capacity;
    public readonly List<Parcel> Cargo = new(Capacity);
    internal int RepairMemory;
    public int Attempt = -1, Phase, IntakeDelay;
    public int Progress => Cargo.Count == 0 ? 0 : Cargo[0].Progress;
    // The track keeps running under waiting ore until the last slot packs tight.
    public bool Moving => Cargo.Count < Capacity || Cargo[^1].Progress < Gap;

    internal bool Load(int item, int direction, int previousInput)
    {
        // The extra space buffers a jam without tripling sustained throughput.
        if (IntakeDelay > 0 || Cargo.Count == Capacity || Cargo.Count > 0 && Cargo[^1].Progress < Gap)
            return false;
        Cargo.Add(new(item, direction, previousInput));
        IntakeDelay = Session.Rate / Speed;
        return true;
    }

    public void Move()
    {
        if (IntakeDelay > 0) IntakeDelay--;
        if (!Moving) return;
        int limit = Session.Rate;
        for (int i = 0; i < Cargo.Count; i++)
        {
            var parcel = Cargo[i];
            int next = Math.Min(limit, parcel.Progress + Speed);
            Cargo[i] = parcel with { Progress = next };
            limit = next - Gap;
        }
        Phase = (Phase + Speed) % Session.Rate;
    }

    public int Speed => Kind == Kind.Fast ? 6 : 4;
    public bool AcceptsFrom(int direction) => Dir != ((direction + 2) & 3);
}

public class Drill : Building
{
    public readonly (int Resource, double Rate)[] Streams;
    readonly double[] progress = new double[Ore.Names.Length];
    public Drill(Kind kind, Cell p, Session s) : base(kind, p)
    {
        double speed = kind == Drill1 ? 1 : kind == Drill2 ? 2.5 : 5;
        Streams = p.Area(2).Select(c => Symbols.IndexOf(s.Tile(c))).Where(r => r >= 0).GroupBy(r => r)
          .Select(g => (g.Key, speed * g.Count() / 4 / s.Rules.Values[g.Key])).OrderByDescending(x => x.Item2).ToArray();
    }
    public override void Produce(Session s)
    {
        if (Efficiency <= 0)
            return;
        foreach (var (r, rate) in Streams)
        {
            progress[r] = Math.Min(1.5, progress[r] + rate * Efficiency / Session.Rate);
            if (progress[r] + 1e-9 >= 1)
            {
                if (s.Output(this, r, Streams.Length == 1 ? -1 : r == Streams[0].Resource ? 0 : 1))
                    progress[r] -= 1;
                else
                    progress[r] = 1;
            }
        }
    }
}

public class Smelter(Cell pos) : Building(Furnace, pos)
{
    double elapsed;
    public override void Produce(Session s)
    {
        if (Bin[Copper] == 0 || Bin[Tin] == 0)
            return;
        elapsed = Math.Min(2, elapsed + Efficiency / Session.Rate);
        if (elapsed + 1e-9 >= 2 && s.Output(this, Bronze))
        {
            elapsed = 0;
            Bin[Copper]--;
            Bin[Tin]--;
        }
    }
}

public partial class Session
{
    // Лента запоминает выход при установке. Заполненность не влияет на выбор.
    public int FirstOutput(Cell pos, int preferred, Cell? previous = null)
    {
        for (int i = 0; i < 4; i++)
        {
            int d = (preferred + i) % 4;
            var next = pos.Next(d);
            if (next == previous) continue;
            var target = At(next);
            if (target == null) continue;
            if (target is Conveyor belt && belt.AcceptsFrom(d))
            {
                // Do not divert the end of a dragged line into a parallel lane.
                if (previous != null && d != preferred && belt.Dir == preferred) continue;
                return d;
            }
            if (target == Core || target is Turret || target.Kind is Furnace or Burner or Cross or Router or Selector or Overflow or Underflow) return d;
            if (target.Kind == Bridge && target.Dir == d) return d;
        }
        return preferred;
    }

    // Сначала двигаем все предметы. Освобождаем готовые секции начиная с выхода,
    // поэтому один груз не перескочит через несколько лент за один такт.
    void Transport()
    {
        foreach (var b in Buildings)
        {
            b.Warning = "";
            if (b is Drill)
                b.Rotation = (b.Rotation + 5 * b.Efficiency) % 360;
            if (b.Kind == Wind)
                b.Rotation = (b.Rotation + Sky * 1.5) % 360;
            if (b is Conveyor c)
            {
                c.Move();
                if (c.RepairMemory > 0 && --c.RepairMemory == 0) Array.Clear(current, 0, 6);
            }
        }
        int count = Buildings.Count;
        for (int i = 0; i < count; i++)
        {
            var b = Buildings[(Ticks + i) % count];
            if (b is Conveyor c)
                Advance(c, 0);
        }
        foreach (var b in Buildings)
            b.Produce(this);
    }
    void Advance(Conveyor c, int depth)
    {
        if (c.Progress < Rate || c.Attempt == Ticks || depth > 512)
            return;
        c.Attempt = Ticks;
        if (depth == 0) attemptsLeft = MaxAttempts;
        if (Send(c.Pos.Next(c.Dir), c.Dir, c.Cargo[0].Item, depth + 1, c.Cargo[0].Input))
            c.Cargo.RemoveAt(0);
    }
    public bool Output(Building b, int item, int stream = -1)
    {
        Span<(Cell Pos, int Dir)> exits = stackalloc (Cell, int)[16];
        int n = 0;
        for (int d = 0; d < 4; d++)
            foreach (var p in b.Pos.Area(b.Info.Size))
            {
                var next = p.Next(d);
                if (At(next) is Conveyor c && c.AcceptsFrom(d))
                    exits[n++] = (next, d);
            }
        if (n == 0)
            return false;
        for (int pass = 0; pass < (stream < 0 ? 1 : 2); pass++)
            for (int j = 0; j < n; j++)
            {
                int i = (b.Cursor + j) % n;
                if (stream >= 0 && ((i % 2 == stream) != (pass == 0)))
                    continue;
                var e = exits[i];
                if (Send(e.Pos, e.Dir, item))
                {
                    b.Cursor = (i + 1) % n;
                    return true;
                }
            }
        return false;
    }

    public Building? BridgeEnd(Cell start, int direction, bool reverse = false)
    {
        var p = start;
        for (int i = 1; i <= All[Bridge].Range; i++)
        {
            p = p.Next(reverse ? direction + 2 : direction);
            if (i >= 2 && At(p) is { Kind: Bridge } end && end.Dir == direction)
                return end;
        }
        return null;
    }

    bool Route(Building router, int dir, int item, int depth)
    {
        int incoming = (dir + 2) % 4;
        // Give the next ready input priority, regardless of the order of the buildings.
        for (int side = router.Input; side != incoming; side = (side + 1) % 4)
            if (At(router.Pos.Next(side)) is Conveyor input && input.Dir == (side + 2) % 4 &&
                input.Progress >= Rate && input.Attempt != Ticks) return false;

        for (int i = 0; i < 4; i++)
        {
            int side = (router.Cursor + i) % 4;
            var next = router.Pos.Next(side);
            if (side == incoming || At(next) is not Conveyor dest || dest.Dir != side) continue;
            if (!Send(next, side, item, depth + 1)) continue;
            router.Input = (incoming + 1) % 4;
            router.Cursor = (side + 1) % 4;
            return true;
        }
        return false;
    }

    // Bound total work as well as depth: a closed grid of gates has many paths.
    const int MaxAttempts = 512;
    int attemptsLeft;

    // У логических блоков нет внутренних очередей. Отказ получателя
    // оставляет груз на исходной ленте. Ограничение глубины защищает от циклов.
    public bool Send(Cell pos, int dir, int r, int depth = 0, int previousInput = -1)
    {
        if (depth == 0) attemptsLeft = MaxAttempts;
        if (--attemptsLeft < 0) return false;
        var b = At(pos);
        if (b == null || depth > 512)
            return false;
        if (b == Core)
        {
            // A full training stock must not prevent demonstrating a working line.
            if (r == Copper)
                Delivered = true;
            return Deposit(r);
        }
        if (b is Conveyor c)
        {
            if (!c.AcceptsFrom(dir))
                return false;
            Advance(c, depth);
            return c.Load(r, dir, previousInput);
        }
        if (b is Turret t)
            return t.Load(r);
        bool Forward(int d) => Send(pos.Next(d), d & 3, r, depth + 1);
        switch (b.Kind)
        {
            case Furnace:
                if (r != Copper && r != Tin || b.Bin[r] >= 10)
                    return false;
                break;
            case Burner:
                if (r != Coal || b.Bin[r] >= 10)
                    return false;
                break;
            case Cross:
                return !(b.Trapped != null && b.Trapped.TryPeek(out var front) && front.Dir == dir) && Forward(dir);
            case Router:
            case Selector:
            case Overflow:
            case Underflow:
            case Bridge:
                if (b.Routing || depth > 64) return false;
                b.Routing = true;
                try
                {
                    if (b.Kind == Router)
                        return Route(b, dir, r, depth);
                    if (b.Kind == Bridge)
                    {
                        var end = BridgeEnd(pos, b.Dir);
                        if (dir != b.Dir || end == null)
                        {
                            if (end == null) b.Warning = "Нет выхода моста";
                            return false;
                        }
                        return Send(end.Pos.Next(dir), dir, r, depth + 1);
                    }
                    if (b.Kind == Selector)
                    {
                        if (b.Select < 0) { b.Warning = "Выберите ресурс"; return false; }
                        if (r == b.Select) return Forward(dir);
                    }
                    if (b.Kind == Overflow && Forward(dir)) return true;
                    for (int i = 0; i < 2; i++)
                    {
                        int side = (b.Cursor + i) % 2;
                        if (!Forward(dir + (side == 0 ? 1 : 3))) continue;
                        b.Cursor = 1 - side;
                        return true;
                    }
                    return b.Kind == Underflow && Forward(dir);
                }
                finally { b.Routing = false; }
            default:
                return false;
        }
        b.Bin[r]++;
        return true;
    }
}

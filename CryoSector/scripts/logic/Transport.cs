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
    public int[] Bin = new int[8];
    public bool Storage => Kind == Hub || Kind is >= Small and <= Large;
    public bool Source => Kind == Hub || Kind is >= Pole and <= Geo;
    public bool Electric => Info.Watts > 0 || Kind == Hub || Kind >= Pole;
    public double Efficiency = 1, Energy, Rotation;
    public bool Routing;
    public int Select = -1;
    public int Input;
    public int Cursor, Share = 50, Ratio;
    public int[] Routes = Enumerable.Repeat(-1, 8).ToArray();
    public bool Invert;
    public string Warning = "";
    public (int Item, int Dir)? Trapped;
    public virtual void Produce(Session s)
    {
        if (Kind == Kind.Buffer)
        {
            int r = Array.FindIndex(Bin, n => n > 0);
            if (r >= 0 && s.Output(this, r))
                Bin[r]--;
        }
        if (Trapped is { } t && s.Send(Pos.Next(t.Dir), t.Dir, t.Item))
            Trapped = null;
    }
}

public class Conveyor(Kind kind, Cell pos) : Building(kind, pos)
{
    public int Item = -1, Progress, Attempt;
    public int Speed => Kind == Kind.Fast ? 6 : 4;
    public bool AcceptsFrom(int direction) => Dir != ((direction + 2) & 3);
}

public class Drill : Building
{
    public readonly (int Resource, double Rate)[] Streams;
    readonly double[] progress = new double[8];
    public Drill(Kind kind, Cell p, Session s) : base(kind, p)
    {
        double speed = kind == Drill1 ? 1 : kind == Drill2 ? 2.5 : 5;
        Streams = p.Area(2).Select(c => Symbols.IndexOf(s.Tile(c))).Where(r => r >= 0).GroupBy(r => r)
          .Select(g => (g.Key, speed * g.Count() / 4 / Rules.Values[g.Key])).OrderByDescending(x => x.Item2).ToArray();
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
            if (target.Storage || target is Turret || target.Kind is Kind.Buffer or Furnace or Burner or Cross or Router) return d;
            if ((target.Kind is Filter or Split or Sorter) && target.Dir == d) return d;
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
            if (b is Conveyor c && c.Item >= 0)
                c.Progress = Math.Min(Rate, c.Progress + c.Speed);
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
        if (Send(c.Pos.Next(c.Dir), c.Dir, c.Item, depth + 1))
        {
            c.Item = -1;
            c.Progress = 0;
        }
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
        for (int pass = 0; pass < 2; pass++)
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

    // У логических блоков нет внутренних очередей. Отказ получателя
    // оставляет груз на исходной ленте. Ограничение глубины защищает от циклов.
    public bool Send(Cell pos, int dir, int r, int depth = 0)
    {
        var b = At(pos);
        if (b == null || depth > 512)
            return false;
        if (b.Storage)
        {
            // A full training stock must not prevent demonstrating a working line.
            if (b == Core && r == Copper)
                Delivered = true;
            return Deposit(r);
        }
        if (b is Conveyor c)
        {
            if (!c.AcceptsFrom(dir))
                return false;
            Advance(c, depth);
            if (c.Item >= 0)
                return false;
            c.Item = r;
            c.Input = dir;
            return true;
        }
        if (b is Turret t)
            return t.Load(r);
        bool Forward(int d) => Send(pos.Next(d), d & 3, r, depth + 1);
        switch (b.Kind)
        {
            case Kind.Buffer:
                if (b.Select >= 0 && b.Select != r || b.Bin.Sum() != b.Bin[r] || b.Bin[r] >= (int)(200 / Rules.Values[r]))
                    return false;
                break;
            case Furnace:
                if (r != Copper && r != Tin || b.Bin[r] >= 10)
                    return false;
                break;
            case Burner:
                if (r != Coal || b.Bin[r] >= 10)
                    return false;
                break;
            case Cross:
                return Forward(dir);
            case Filter:
                return dir == b.Dir && Forward(b.Dir + ((b.Routes[r] >= 0) != b.Invert ? 0 : 1));
            case Sorter:
                int route = b.Routes[r] < 0 ? b.Select : b.Routes[r];
                if (route < 0)
                {
                    b.Warning = Names[r] + " · назначьте выход";
                    return false;
                }
                return dir == b.Dir && Forward(b.Dir + route);
            case Split:
                if (dir != b.Dir || b.Routing)
                    return false;
                int ratio = b.Ratio + b.Share;
                int first = ratio >= 100 ? 0 : 1;
                b.Routing = true;
                bool sent = Forward(dir + first) || Forward(dir + 1 - first);
                b.Routing = false;
                if (!sent)
                    return false;
                b.Ratio = ratio % 100;
                return true;
            case Router:
                if (depth > 64)
                    return false;
                // Сначала обслуживаем следующий готовый вход по кругу.
                for (int i = 0; i < 4; i++)
                {
                    int incoming = (b.Input + i) % 4;
                    if (incoming == dir)
                        break;
                    if (At(pos.Next(incoming + 2)) is Conveyor input && input.Dir == incoming &&
                       input.Progress >= Rate && input.Attempt != Ticks)
                        return false;
                }
                for (int i = 0; i < 4; i++)
                {
                    int d = (b.Cursor + i) % 4;
                    if (d == (dir + 2) % 4 || At(pos.Next(d)) is not Conveyor dest || dest.Dir != d)
                        continue;
                    if (Forward(d))
                    {
                        b.Input = (dir + 1) % 4;
                        b.Cursor = (d + 1) % 4;
                        return true;
                    }
                }
                return false;
            default:
                return false;
        }
        b.Bin[r]++;
        return true;
    }
}

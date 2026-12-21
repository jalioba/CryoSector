using System.Numerics;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

public record Plan(Kind Kind, Cell Pos, int Dir, Building? Old, Cell? Wire, bool Steel = false)
{
    public bool Active = true;
    public int[] Cost { get; } = Old is Drill
        ? All[Kind].Cost.Select((n, i) => n - Old.Info.Cost[i]).ToArray()
        : All[Kind].Cost;
    public Vector2 Center => Pos.Center + new Vector2((All[Kind].Size - 1) * .5f);
    public bool Covers(Cell p) => p.X >= Pos.X && p.Y >= Pos.Y && p.X < Pos.X + All[Kind].Size && p.Y < Pos.Y + All[Kind].Size;
}
public readonly record struct SelectionArea(Cell Start, Cell End)
{
    public int Left => Math.Min(Start.X, End.X);
    public int Top => Math.Min(Start.Y, End.Y);
    public int Right => Math.Max(Start.X, End.X);
    public int Bottom => Math.Max(Start.Y, End.Y);
    public bool Intersects(Cell pos, int size) =>
        pos.X <= Right && pos.X + size > Left && pos.Y <= Bottom && pos.Y + size > Top;
}

public partial class Session
{
    public const int DismantleTicks = Rate / 3;
    readonly List<Building> demolition = [];
    public bool DemolitionPaused { get; private set; }
    public Building? ActiveDemolition => !DemolitionPaused && DismantleProgress > 0 && demolition.Count > 0
        && Vector2.DistanceSquared(Robot, demolition[0].Center) <= 36 ? demolition[0] : null;
    public IReadOnlyList<Building> Demolition => demolition;
    public int DismantleProgress { get; private set; }

    public void Dismantle(SelectionArea area)
    {
        Plans.RemoveAll(p => area.Intersects(p.Pos, All[p.Kind].Size));
        var targets = Buildings.Where(b => b != Core && area.Intersects(b.Pos, b.Info.Size))
                               .OrderBy(b => Vector2.DistanceSquared(Robot, b.Center)).ToArray();
        if (targets.Length == 0) return;
        demolition.AddRange(targets.Except(demolition));
        Mining = null;
        DemolitionPaused = false;
    }

    void ForgetTarget(Building b)
    {
        if (demolition.Count == 0) return;
        if (demolition[0] == b) DismantleProgress = 0;
        demolition.Remove(b);
    }

    public List<Plan> Plans = [];
    public bool Valid(Kind k, Cell pos)
    {
        var old = At(pos);
        bool upgrade = old != null && !demolition.Contains(old) && old.Pos == pos && ((old is Conveyor && (k == Cross || k == Fast && old.Kind == Belt)) ||
            old is Drill && k > old.Kind && k <= Drill3);
        bool ore = false;
        foreach (var p in pos.Area(All[k].Size))
        {
            char t = Tile(p);
            if (t == '#' || Restricted(p.Center, k == Hub)
                || k == Hub && t != '.' || k == Geo && t != 'R' || At(p) != null && !upgrade || Plans.Any(a => a.Covers(p)))
                return false;
            ore |= Symbols.Contains(t);
        }
        return k is not (>= Drill1 and <= Drill3) || ore;
    }
    public bool Order(Kind k, Cell pos, int dir = 0, Cell? wire = null, bool steel = false)
    {
        if (Core == null || k == Hub || wire is Cell start && (k != Pole || !CanExtend(start, pos)))
            return false;
        var old = At(pos);
        if (old is Conveyor && (k == Belt || k == Fast && old.Kind == Fast) && (old.Dir & 1) != (dir & 1))
            k = Cross;
        if (!Valid(k, pos))
            return false;
        Plans.Add(new(k, pos, dir, old, wire, steel));
        Mining = null;
        return true;
    }
    public void UpgradeLine(Building start)
    {
        var todo = new Queue<Building>();
        todo.Enqueue(start);
        while (todo.TryDequeue(out var b))
        {
            if (b.Kind != Belt || !Order(Fast, b.Pos, b.Dir))
                continue;
            for (int d = 0; d < 4; d++)
                if (At(b.Pos.Next(d)) is Conveyor next && (b.Dir == d || next.Dir == (d + 2) % 4))
                    todo.Enqueue(next);
        }
    }
    public void Resume()
    {
        DemolitionPaused = false;
        Mining = null;
        foreach (var p in Plans)
            p.Active = true;
    }
    public void StopOrders()
    {
        DemolitionPaused = true;
        foreach (var p in Plans)
            p.Active = false;
    }
    bool CanPay(int[] cost)
    {
        for (int i = 0; i < 8; i++)
        if (cost[i] > Stock[i])
            return false;
        return true;
    }
    void Pay(int[] cost)
    {
        for (int i = 0; i < 8; i++)
            Stock[i] -= cost[i];
    }
    bool Fly(Vector2 target, float range)
    {
        if (Vector2.Distance(target, Robot) <= range)
            return true;
        Robot += Vector2.Normalize(target - Robot) * 8 * Dt;
        return false;
    }

    static readonly int[] IronBelt = Price(iron: 1);
    int[] Cost(Plan p) => p.Kind == Belt && p.Steel && Stock[Iron] > 0 ? IronBelt : p.Cost;

    void Work()
    {
        if (!DemolitionPaused && demolition.Count > 0)
        {
            var b = demolition[0];
            if (Fly(b.Center, 6) && ++DismantleProgress >= DismantleTicks)
                Remove(b, true);
            return;
        }
        while (Plans.Count > 0)
        {
            Plan? target = null;
            float best = float.MaxValue;
            foreach (var p in Plans)
            {
                if (!p.Active)
                    continue;
                if (!CanPay(Cost(p)))
                {
                    p.Active = false;
                    continue;
                }
                float distance = Vector2.DistanceSquared(p.Center, Robot);
                if (distance >= best || Enemies.Any(e => p.Covers(Cell.At(e.Position))))
                    continue;
                target = p;
                best = distance;
            }
            if (target == null || !Fly(target.Center, 6))
                return;
            if (target.Wire is Cell start && !CanExtend(start, target.Pos))
            {
                Plans.Remove(target);
                Tell("Нет свободного разъёма для опоры");
                continue;
            }
            var cost = Cost(target);
            Pay(cost);
            Plans.Remove(target);
            var links = target.Old is Drill drill ? Manual.Where(w => w.Has(drill)).ToArray() : [];
            if (target.Old is Building old)
                Remove(old, false);
            var built = Add(target.Kind, target.Pos, target.Dir);
            if (built.Kind == Belt) built.Paid = cost;
            foreach (var w in links)
                Manual.Add(new(w.A == target.Old ? built : w.A, w.B == target.Old ? built : w.B));
            if (target.Old is Conveyor belt)
            {
                if (built is Conveyor upgraded)
                {
                    for (int i = 0; i < Stock.Length; i++)
                        Stock[i] = Math.Min(Limit(i), Stock[i] + belt.Paid[i]);
                    upgraded.Dir = belt.Dir;
                    upgraded.Cargo.AddRange(belt.Cargo);
                    upgraded.Phase = belt.Phase;
                    upgraded.IntakeDelay = Math.Min(belt.IntakeDelay, Rate / upgraded.Speed);
                }
                else if (belt.Cargo.Count > 0)
                    built.Trapped = new(belt.Cargo.Select(parcel => (parcel.Item, belt.Dir)));
            }
            if (target.Wire is Cell pos && At(pos) is Building source)
                Connect(source, built);
            Sound?.Invoke("build");
        }
    }
}

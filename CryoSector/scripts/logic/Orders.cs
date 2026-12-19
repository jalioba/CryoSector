using System.Numerics;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

public record Plan(Kind Kind, Cell Pos, int Dir, bool Steel, Building? Old, Cell? Wire)
{
    public bool Active = true;
    public Vector2 Center => Pos.Center + new Vector2((All[Kind].Size - 1) * .5f);
    public bool Covers(Cell p) => p.X >= Pos.X && p.Y >= Pos.Y && p.X < Pos.X + All[Kind].Size && p.Y < Pos.Y + All[Kind].Size;
}
public partial class Session
{
    public List<Plan> Plans = [];
    public bool Valid(Kind k, Cell pos)
    {
        var old = At(pos);
        bool upgrade = old != null && old.Pos == pos && ((old is Conveyor && (k == Cross || k == Fast && old.Kind == Belt)) ||
            old is Drill && k > old.Kind && k <= Drill3);
        bool ore = false;
        foreach (var p in pos.Area(All[k].Size))
        {
            char t = Tile(p);
            if (t == '#' || Vector2.Distance(Spawn.Center, p.Center) <= (k == Hub ? Rules.CoreRadius : Rules.BuildRadius)
                || k == Hub && t != '.' || k == Geo && t != 'R' || At(p) != null && !upgrade || Plans.Any(a => a.Covers(p)))
                return false;
            ore |= Symbols.Contains(t);
        }
        return k is not (>= Drill1 and <= Drill3) || ore;
    }
    public bool Order(Kind k, Cell pos, int dir = 0, bool steel = false, Cell? wire = null)
    {
        if (Core == null || k == Hub)
            return false;
        var old = At(pos);
        if (old is Conveyor && (k == Belt || k == Fast && old.Kind == Fast) && (old.Dir & 1) != (dir & 1))
            k = Cross;
        if (!Valid(k, pos))
            return false;
        Plans.Add(new(k, pos, dir, steel, old, wire));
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
        Mining = null;
        foreach (var p in Plans)
            p.Active = true;
    }
    public void StopOrders()
    {
        foreach (var p in Plans)
            p.Active = false;
    }
    public bool CanPay(int[] cost)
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
    public int[] Cost(Plan p)
    {
        if (p.Kind == Belt && p.Steel && Stock[Iron] > 0)
            return Price(0, 1);
        var cost = All[p.Kind].Cost;
        if (p.Old is not Drill b)
            return cost;
        var repair = RepairPrice([b]);
        return cost.Select((n, i) => n - b.Paid[i] + repair[i]).ToArray();
    }
    bool Fly(Vector2 target, float range)
    {
        if (Vector2.Distance(target, Robot) <= range)
            return true;
        Robot += Vector2.Normalize(target - Robot) * 8 * Dt;
        return false;
    }

    readonly Dictionary<Building, float> repairs = [];
    public bool RepairBusy => repairs.Count > 0;
    int[] payment = Price();
    float total;
    public static int[] RepairPrice(IEnumerable<Building> batch)
    {
        double[] sums = new double[8];
        foreach (var b in batch)
        {
            double damage = b.Info.Life - b.Hp;
            if (b.Kind == Hub)
                sums[Copper] += damage / 50;
            else
            for (int i = 0; i < 8; i++)
                sums[i] += b.Paid[i] * damage / b.Info.Life * (b.Kind == CopperWall ? .25 : .5);
        }
        return sums.Select(x => (int)Math.Ceiling(x)).ToArray();
    }
    public bool Repair(IEnumerable<Building> batch)
    {
        var list = batch.Distinct().Where(b => Buildings.Contains(b) && b.Hp < b.Info.Life).ToArray();
        if (repairs.Count > 0 || list.Length == 0 || !CanPay(RepairPrice(list)))
            return false;
        payment = RepairPrice(list);
        Pay(payment);
        total = 0;
        foreach (var b in list)
        {
            repairs[b] = b.Info.Life - b.Hp;
            total += repairs[b];
        }
        Mining = null;
        return true;
    }
    void RefundRepair(Building? b = null)
    {
        if (repairs.Count == 0 || b != null && !repairs.ContainsKey(b))
            return;
        float left = b == null ? repairs.Values.Sum() : repairs[b];
        for (int i = 0; i < 8; i++)
            Stock[i] = Math.Min(Limit(i), Stock[i] + (int)(payment[i] * left / total));
        if (b == null)
            repairs.Clear();
        else
            repairs.Remove(b);
    }
    void Work(bool manual)
    {
        if (repairs.Count > 0)
        {
            var b = repairs.Keys.OrderBy(b => Vector2.DistanceSquared(b.Center, Robot)).ThenBy(b => b.Hp / b.Info.Life).First();
            if (manual && Vector2.Distance(b.Center, Robot) > 6)
            {
                RefundRepair();
                return;
            }
            if (Fly(b.Center, 6))
            {
                float amount = Math.Min(repairs[b], 50 * Dt);
                b.Hp = Math.Min(b.Info.Life, b.Hp + amount);
                repairs[b] -= amount;
                if (repairs[b] < .001f)
                {
                    if (b.Info.Life - b.Hp < .005f)
                        b.Hp = b.Info.Life;
                    repairs.Remove(b);
                }
            }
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
            var cost = Cost(target);
            Pay(cost);
            Plans.Remove(target);
            var links = target.Old is Drill drill ? Manual.Where(w => w.Has(drill)).ToArray() : [];
            if (target.Old is Building old)
            {
                if (target.Kind == Fast)
                for (int i = 0; i < 8; i++)
                    Stock[i] = Math.Min(Limit(i), Stock[i] + old.Paid[i]);
                Remove(old, false);
            }
            var built = Add(target.Kind, target.Pos, target.Dir, target.Kind == Belt ? cost : All[target.Kind].Cost);
            foreach (var w in links)
                Manual.Add(new(w.A == target.Old ? built : w.A, w.B == target.Old ? built : w.B));
            if (target.Old is Conveyor belt)
            {
                if (built is Conveyor upgraded)
                {
                    upgraded.Dir = belt.Dir;
                    upgraded.Item = belt.Item;
                    upgraded.Progress = belt.Progress;
                }
                else if (belt.Item >= 0)
                    built.Trapped = (belt.Item, belt.Dir);
            }
            if (target.Wire is Cell pos && At(pos) is Building source)
                Connect(source, built);
            Sound?.Invoke("build");
        }
    }
}

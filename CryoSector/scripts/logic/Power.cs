using System.Numerics;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

public record Wire(Building A, Building B)
{
    public bool Has(Building b) => A == b || B == b;
}

public class Grid
{
    public List<Building> Nodes = [];
    public double Demand, Output, Charge, Max, Change;
    public double[] Fractions = new double[3];
    static int Group(Building b) => b.Kind is Laser or Mender ? 0 : b is Drill ? 1 : 2;
    static int Capacity(Building b) => b.Kind == Bank ? 20000 : b.Kind == Battery ? 5000 : 0;
    public void Update(int sky, int[] priority)
    {
        Demand = Nodes.Sum(b => b.Demand);
        Output = Nodes.Sum(b => b.Kind switch
        {
            Hub => 30,
            Geo => 180,
            Solar => sky switch { 2 => 12, 3 => 7, 4 => 2, _ => 20 },
            Wind => sky switch { 0 => 0, 1 => 16, 2 => 32, 3 => 52, _ => 80 },
            _ => 0
        });
        double room = 0;
        Max = 0;
        Charge = 0;
        var burners = new List<Building>();
        foreach (var b in Nodes)
        {
            if (b.Kind == Burner && (b.Bin[Coal] > 0 || b.Energy > 0))
                burners.Add(b);
            int cap = Capacity(b);
            if (cap == 0)
                continue;
            Max += cap;
            Charge += b.Energy;
            room += Math.Min(cap / 100, (cap - b.Energy) * Session.Rate);
        }
        double need = Math.Max(0, Demand + room - Output);
        // Allocate limited fuel first so the remaining generators can share the deficit.
        static double Available(Building b) => b.Bin[Coal] > 0 ? 100 : Math.Min(100, b.Energy * Session.Rate);
        burners.Sort((a, b) => Available(a).CompareTo(Available(b)));
        for (int i = 0; i < burners.Count && need > 0; i++)
        {
            var b = burners[i];
            double load = Math.Min(Available(b), need / (burners.Count - i));
            if (b.Energy * Session.Rate < load && b.Bin[Coal] > 0)
            {
                b.Bin[Coal]--;
                b.Energy += 100;
            }
            need -= load;
            b.Energy = Math.Max(0, b.Energy - load / Session.Rate);
            Output += load;
        }
        Change = 0;
        foreach (var b in Nodes)
        {
            int cap = Capacity(b);
            if (cap == 0)
                continue;
            double power = Math.Clamp(Output - Demand - Change, -Math.Min(cap / 50, b.Energy * Session.Rate), Math.Min(cap / 100, (cap - b.Energy) * Session.Rate));
            Change += power;
            b.Energy += power / Session.Rate;
        }
        Charge += Change / Session.Rate;
        double available = Output - Change;
        foreach (int group in priority)
        {
            double watts = Nodes.Where(b => Group(b) == group).Sum(b => b.Demand);
            Fractions[group] = watts == 0 ? 1 : Math.Clamp(available / watts, 0, 1);
            available -= watts * Fractions[group];
        }
        foreach (var b in Nodes)
        if (b.Info.Watts > 0)
            b.Efficiency = b.Demand == 0 ? 1 : Fractions[Group(b)];
    }
}
public partial class Session
{
    bool dirty = true;
    public List<Wire> Manual = [], Wires = [];
    public List<Grid> Networks = [];
    public int[] Priority = [0, 1, 2];
    public const int WireRange = 10;
    bool FreePort(Building node) => node.Kind is not (Pole or Hub) || Manual.Count(w => w.Has(node)) < 8;

    bool CanExtend(Cell start, Cell end) =>
        At(start) is { Source: true } node && FreePort(node) &&
        Vector2.Distance(node.Center, end.Center) <= WireRange;

    public bool CanWire(Building from, Cell cell)
    {
        if (!from.Source || At(from.Pos) != from || !Inside(cell)) return false;
        var to = At(cell);
        if (Vector2.Distance(from.Center, to?.Center ?? cell.Center) > WireRange) return false;
        if (to == null) return FreePort(from) && Valid(Pole, cell);
        return to != from && to.Electric && (Manual.Any(w => w.Has(from) && w.Has(to)) ||
            FreePort(from) && FreePort(to));
    }

    public bool Connect(Building a, Building b)
    {
        if (At(b.Pos) != b || !CanWire(a, b.Pos)) return false;
        if (Manual.RemoveAll(w => w.Has(a) && w.Has(b)) == 0)
            Manual.Add(new(a, b));
        dirty = true;
        return true;
    }
    void Power()
    {
        if (dirty)
        {
            dirty = false;
            Wires = [.. Manual];
            Networks.Clear();
            var nodes = Buildings.Where(b => b.Electric).ToList();
            // Ядро служит стартовой опорой для первых буров.
            var poles = nodes.Where(b => b.Kind is Pole or Hub).ToArray();
            foreach (var b in nodes.Except(poles))
            {
                if (Manual.Any(w => w.Has(b)))
                    continue;
                var pole = poles.Where(p => Vector2.Distance(p.Center, b.Center) <= 4 && Wires.Count(w => w.Has(p)) < 8)
                    .MinBy(p => Vector2.DistanceSquared(p.Center, b.Center));
                if (pole != null)
                    Wires.Add(new(pole, b));
            }
            while (nodes.Count != 0)
            {
                var grid = new Grid();
                Networks.Add(grid);
                grid.Nodes.Add(nodes[0]);
                nodes.RemoveAt(0);
                for (int i = 0; i < grid.Nodes.Count; i++)
                {
                    var n = grid.Nodes[i];
                    foreach (var w in Wires.Where(w => w.Has(n)))
                    {
                        var other = w.A == n ? w.B : w.A;
                        if (nodes.Remove(other))
                            grid.Nodes.Add(other);
                    }
                }
            }
        }
        foreach (var grid in Networks)
            grid.Update(Sky, Priority);
    }
}

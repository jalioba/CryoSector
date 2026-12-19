using Godot;
using CryoSector.Logic;
using static CryoSector.Logic.Kind;
using V = System.Numerics.Vector2;

public partial class Sector
{
    // Atlas rows are bit masks of the west, north and south entries in a local
    // coordinate system where the exit always faces east.
    static int Entry(int input, int output) => ((input - output) & 3) switch
    {
        0 => 1, 1 => 2, 3 => 4, _ => 0
    };

    readonly Dictionary<Cell, int> plannedBelts = [];

    int Connections(Cell pos, int output, bool preview = false)
    {
        int mask = 0;
        for (int d = 0; d < 4; d++)
        {
            int bit = Entry(d, output);
            if (bit == 0) continue;
            Cell neighbor = pos.Next(d + 2);
            if (preview && plannedBelts.TryGetValue(neighbor, out int dir))
            {
                if (dir == d) mask |= bit;
                continue;
            }
            if (game.At(neighbor) is not Building b) continue;
            bool feeds = b.Kind switch
            {
                Belt or Fast => b.Dir == d,
                Cross => true,
                Split or Filter => d == b.Dir || d == (b.Dir + 1) % 4,
                Sorter => d != (b.Dir + 2) % 4,
                Drill1 or Drill2 or Drill3 or Furnace or Kind.Buffer => true,
                Router => d == output,
                _ => false
            };
            if (feeds) mask |= bit;
        }
        return mask;
    }

    void DrawBelt(Conveyor belt, V p, float z, float fraction)
    {
        int mask = Connections(belt.Pos, belt.Dir);
        if (belt.Item >= 0) mask |= Entry(belt.Input, belt.Dir);
        float phase = ((game.Ticks % Session.Rate) + fraction) * belt.Speed / Session.Rate;
        Track(belt.Kind, p, z, belt.Dir, mask, phase);
    }

    // Use the actual ingress of each item, even when two branches merge.
    internal static V CargoPosition(Conveyor belt, float fraction)
    {
        float t = Math.Clamp((belt.Progress + fraction * belt.Speed) / Session.Rate, 0, 1);
        V p = belt.Center;
        V exit = belt.Pos.Next(belt.Dir).Center - p;
        V entry = belt.Pos.Next(belt.Input).Center - p;
        if ((belt.Input & 1) == (belt.Dir & 1))
            return p + (t - .5f) * exit;
        var (sin, cos) = MathF.SinCos(t * MathF.PI / 2);
        return p + .5f * ((1 - cos) * exit - (1 - sin) * entry);
    }

    void DrawCargo(float z, float fraction)
    {
        // Separate pass so that the next tile never covers a parcel at the seam.
        foreach (var b in game.Buildings)
        {
            if (b is not Conveyor { Item: >= 0 } belt) continue;
            V p = ScreenAt(CargoPosition(belt, fraction));
            Disc(p + new V(0, z * .035f), z * .196f, Rgb(8, 16, 30, 180));
            Sprite("ore" + belt.Item, p, z * .46f);
        }
    }

    void CheckConveyors()
    {
        foreach (var kind in new[] { Belt, Fast })
        {
            var atlas = Texture(kind + "Track");
            if (atlas.GetWidth() != 48 * 24 || atlas.GetHeight() != 48 * 7)
                throw new InvalidOperationException("Incorrect conveyor atlas dimensions");
        }
        for (int output = 0; output < 4; output++)
            for (int input = 0; input < 4; input++)
            {
                if (Entry(input, output) == 0) continue;
                var belt = new Conveyor(Belt, new Cell(10, 10)) { Dir = output, Input = input };
                V start = V.Lerp(belt.Center, belt.Pos.Next(input + 2).Center, .5f);
                V end = V.Lerp(belt.Center, belt.Pos.Next(output).Center, .5f);
                if (V.Distance(CargoPosition(belt, 0), start) > .001f)
                    throw new InvalidOperationException("Belt entry discontinuity");
                belt.Progress = Session.Rate;
                if (V.Distance(CargoPosition(belt, 0), end) > .001f)
                    throw new InvalidOperationException("Belt exit discontinuity");
            }
        GD.Print("GODOT_CONVEYORS_OK");
    }
}

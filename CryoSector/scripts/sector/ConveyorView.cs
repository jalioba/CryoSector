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
                Drill1 or Drill2 or Drill3 or Furnace => true,
                Router => d == output,
                Selector or Overflow or Underflow => true,
                Bridge => b.Dir == d,
                _ => false
            };
            if (feeds) mask |= bit;
        }
        return mask;
    }

    void DrawBelt(Conveyor belt, V p, float z, float fraction)
    {
        int mask = Connections(belt.Pos, belt.Dir);
        foreach (var parcel in belt.Cargo) mask |= Entry(parcel.Input, belt.Dir);
        float phase = (belt.Phase + (belt.Moving ? fraction * belt.Speed : 0)) / Session.Rate;
        Track(belt.Kind, p, z, belt.Dir, mask, phase);
    }

    // Use the actual ingress of each item, even when two branches merge.
    static V OnTrack(Cell pos, int output, int input, float t)
    {
        V p = pos.Center;
        V exit = pos.Next(output).Center - p;
        V entry = pos.Next(input).Center - p;
        if ((input & 1) == (output & 1))
            return p + (t - .5f) * exit;
        var (sin, cos) = MathF.SinCos(t * MathF.PI / 2);
        return p + .5f * ((1 - cos) * exit - (1 - sin) * entry);
    }

    static V CargoPosition(Conveyor belt, Parcel parcel, float progress)
    {
        // The centre trails the leading edge, including the last part of the previous turn.
        float t = (progress - Conveyor.Gap * .5f) / Session.Rate;
        if (t < 0 && parcel.PreviousInput >= 0)
            return OnTrack(belt.Pos.Next(parcel.Input + 2), parcel.Input, parcel.PreviousInput, 1 + t);
        return OnTrack(belt.Pos, belt.Dir, parcel.Input, Math.Max(0, t));
    }

    void DrawCargo(float z, float fraction)
    {
        // Separate pass so that the next tile never covers a parcel at the seam.
        foreach (var b in game.Buildings)
        {
            if (b is not Conveyor belt) continue;
            float limit = Session.Rate;
            foreach (var parcel in belt.Cargo)
            {
                float progress = Math.Min(limit, parcel.Progress + fraction * belt.Speed);
                limit = progress - Conveyor.Gap;
                V p = ScreenAt(CargoPosition(belt, parcel, progress));
                Disc(p + new V(0, z * .025f), z * .146f, Rgb(8, 16, 30, 180));
                Sprite("ore" + parcel.Item, p, z * .335f);
            }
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
                var belt = new Conveyor(Belt, new Cell(10, 10)) { Dir = output };
                V start = V.Lerp(belt.Center, belt.Pos.Next(input + 2).Center, .5f);
                V end = V.Lerp(belt.Center, belt.Pos.Next(output).Center, .5f);
                if (V.Distance(OnTrack(belt.Pos, output, input, 0), start) > .001f)
                    throw new InvalidOperationException("Belt entry discontinuity");
                if (V.Distance(OnTrack(belt.Pos, output, input, 1), end) > .001f)
                    throw new InvalidOperationException("Belt exit discontinuity");
                var next = new Conveyor(Belt, belt.Pos.Next(output)) { Dir = (output + 1) % 4 };
                var before = CargoPosition(belt, new(0, input, -1), Session.Rate);
                var after = CargoPosition(next, new(0, output, input), 0);
                if (V.Distance(before, after) > .001f)
                    throw new InvalidOperationException("Cargo jumps across a bend");
            }
        GD.Print("GODOT_CONVEYORS_OK");
    }
}

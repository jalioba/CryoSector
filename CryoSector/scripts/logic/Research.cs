using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Ore;

namespace CryoSector.Logic;

// The five starting buildings form the roots. Tier sets the row, not the price.
public record Technology(Kind Parent, int Tier, int[] Cost, int FirstSector = 1)
{
    public static readonly Dictionary<Kind, Technology> Tree = new()
    {
        [Cross] = new(Belt, 1, Price(30)),
        [Overflow] = new(Belt, 1, Price(30)),
        [Bridge] = new(Cross, 2, Price(80, 40)),
        [Underflow] = new(Overflow, 2, Price(60, 50)),
        [Router] = new(Belt, 2, Price(100, 50)),
        [Selector] = new(Belt, 3, Price(120, 60, tin: 30)),
        [Fast] = new(Cross, 3, Price(120, aluminum: 45)),

        [CopperWall] = new(Cannon, 1, Price(50)),
        [IronWall] = new(CopperWall, 2, Price(40, 60)),
        [BronzeWall] = new(IronWall, 3, Price(100, bronze: 40)),
        [Scatter] = new(Cannon, 1, Price(60, 20)),
        [Rapid] = new(Scatter, 2, Price(100, 50)),
        [Flame] = new(Rapid, 3, Price(150, 50, 25)),
        [Mortar] = new(Rapid, 3, Price(150, 80, 30)),
        [Laser] = new(Rapid, 4, Price(200, aluminum: 60, crystal: 30)),
        [Missile] = new(Mortar, 4, Price(200, 100, 50, 40)),

        [Drill2] = new(Drill1, 1, Price(80, 20)),
        [Furnace] = new(Drill1, 2, Price(100, 60, tin: 20)),
        [Drill3] = new(Drill2, 4, Price(200, 100, 50, 40)),

        [Burner] = new(Pole, 1, Price(60, 30)),
        [Solar] = new(Burner, 2, Price(80, aluminum: 30)),
        [Battery] = new(Burner, 2, Price(90, 50)),
        [Mender] = new(Pole, 2, Price(100, 45)),
        [Wind] = new(Solar, 3, Price(150, 80, aluminum: 30)),
        [Geo] = new(Burner, 3, Price(180, 100, 30), FirstSector: 6),
        [Bank] = new(Battery, 4, Price(200, 100, 40, 40))
    };
}

public partial class Session
{
    readonly HashSet<Kind> known = [Hub, Belt, Cannon, Drill1, Pole];
    public bool Known(Kind kind) => known.Contains(kind);
    public int KnownCount => known.Count;

    public void RestoreResearch(IEnumerable<Kind> saved)
    {
        var unlocked = saved.ToHashSet();
        foreach (var (kind, tech) in Technology.Tree.OrderBy(pair => pair.Value.Tier))
            if (unlocked.Contains(kind) && Known(tech.Parent) && tech.FirstSector <= SectorNumber)
                known.Add(kind);
    }

    public const int SectorNumber = 1;
    public bool CanResearch(Kind kind) => Core != null && !Lost && !Known(kind) &&
        Technology.Tree.TryGetValue(kind, out var tech) && tech.FirstSector <= SectorNumber &&
        Known(tech.Parent) && CanPay(tech.Cost);

    public bool Research(Kind kind, Func<IEnumerable<Kind>, bool> save)
    {
        if (!CanResearch(kind) || !save(known.Append(kind))) return false;
        Pay(Technology.Tree[kind].Cost);
        known.Add(kind);
        return true;
    }
}

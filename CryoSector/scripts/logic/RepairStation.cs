using System.Numerics;

namespace CryoSector.Logic;

public sealed class RepairStation(Cell pos) : Building(Kind.Mender, pos)
{
    public const int Rate = 50;
    public Building? Target { get; private set; }
    public override int Demand => Target == null ? 0 : Info.Watts;
    public double Speed => Target == null ? 0 : Rate * Efficiency;

    internal void ClearTarget() => Target = null;

    // Keep a target until it is restored or removed. Resolve ties by remaining HP fraction.
    internal void Acquire(List<Building> buildings)
    {
        if (Target != null && Target.Hp < Target.Info.Life) return;
        Target = null;
        float best = Info.Range * Info.Range;
        foreach (var b in buildings)
        {
            if (b == this || b.Hp <= 0 || b.Hp >= b.Info.Life) continue;
            float distance = Vector2.DistanceSquared(Center, b.Center);
            if (distance > best) continue;
            if (distance == best && Target != null && b.Hp / b.Info.Life >= Target.Hp / Target.Info.Life)
                continue;
            Target = b;
            best = distance;
        }
    }

    internal void Restore(Session session)
    {
        if (Target is not { } b || Efficiency <= 0) return;
        float before = b.Hp;
        b.Hp += (float)(Speed / Session.Rate);
        if (b.Info.Life - b.Hp < .005f)
        {
            b.Hp = b.Info.Life;
            Target = null;
        }
        if (b is Conveyor) session.BeltHealthChanged(before, b.Hp);
    }
}

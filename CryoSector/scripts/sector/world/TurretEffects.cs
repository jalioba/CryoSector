using Godot;
using CryoSector.Logic;
using Vector2 = System.Numerics.Vector2;
using static CryoSector.Logic.Kind;

public partial class Sector
{
    void TurretShot(Effect fx, Vector2 center, Vector2 target, float z, float age)
    {
        if (age >= 1 || fx.Type is not Kind kind) return;
        var delta = target - center;
        float angle = fx.AimDegrees ?? Mathf.RadToDeg(MathF.Atan2(delta.Y, delta.X));
        float radians = Mathf.DegToRad(angle);
        var forward = new Vector2(MathF.Cos(radians), MathF.Sin(radians));
        var side = new Vector2(-forward.Y, forward.X);
        float size = Catalog.All[kind].Size * z;
        var muzzle = center + forward * Math.Min(size * .47f, delta.Length() * .7f);
        if (kind == Scatter) muzzle += side * ((fx.Pellet < 3 ? -.15f : .15f) * size);
        float fade = 1 - age;
        float distance = Vector2.Distance(muzzle, target);
        if (kind == Laser)
        {
            Line(muzzle, target, z * .27f * fade, WithAlpha(Teal, .32f * fade));
            Line(muzzle, target, z * .12f * fade, WithAlpha(Teal, fade));
            Line(muzzle, target, z * .045f * fade, WithAlpha(White, fade));
            Sprite("fx/bolt15", muzzle, z * 1.25f, angle, WithAlpha(White, fade), true);
            Disc(target, z * .28f * fade, WithAlpha(Teal, .6f));
            Disc(target, z * .13f * fade, White);
            return;
        }
        if (kind == Flame)
        {
            // Overlapping tongues widen as the jet travels down the cone.
            for (int i = 0; i < 5; i++)
            {
                float u = age * 1.7f - i * .16f;
                if (u < 0 || u >= 1) continue;
                var point = Vector2.Lerp(muzzle, target, u);
                point += side * (.14f * z * u * MathF.Sin(fx.Start + i * 4 + age * 9));
                Sprite(i % 2 == 0 ? "fx/muzzle2" : "fx/muzzle6", point, z * (.85f + u),
                    angle, WithAlpha(White, (1 - u * u) * fade));
            }
            return;
        }

        bool heavy = kind is Mortar or Missile;
        if (age < .4f && fx.Pellet is 0 or 3)
        {
            string flash = kind switch
            {
                Rapid => "fx/muzzle9", Scatter => "fx/muzzle14",
                Mortar => "fx/muzzle5", Missile => "fx/muzzle11", _ => "fx/muzzle1"
            };
            float width = z * (heavy ? 1.35f : .85f) * (1 - age);
            Sprite(flash, muzzle + forward * (.4f * width), width, angle, WithAlpha(White, 1 - age / .4f));
        }

        float travel = (float)Effect.FlightTicks(kind) / fx.Lifetime;
        float progress = Math.Min(1, age / travel);
        if (kind == Scatter) progress += (fx.Pellet - 2.5f) * .1f * progress * (1 - progress);
        float arc = kind == Mortar ? Math.Min(distance * .32f, 1.8f * z) : 0;
        var bend = new Vector2(0, -arc);
        if (kind == Scatter)
            bend = side * ((fx.Pellet - 2.5f) * Math.Min(.19f * z, distance * .07f));
        Vector2 PathAt(float u) => Vector2.Lerp(muzzle, target, u) + bend * (4 * u * (1 - u));

        if (heavy)
        {
            for (int i = 1; i <= 7; i++)
            {
                float u = age / travel - i * .07f;
                if (u < 0 || u >= 1) continue;
                Sprite("fx/blackSmoke04", PathAt(u), z * (.18f + .055f * i), i * 71,
                    WithAlpha(White, (.65f - .075f * i) * fade));
            }
        }
        if (progress < 1)
        {
            var point = PathAt(progress);
            var tangent = target - muzzle + bend * (4 - 8 * progress);
            var (sprite, width) = kind switch
            {
                Rapid => ("fx/bolt20", .84f), Scatter => ("fx/bolt19", .49f),
                Mortar => ("fx/bolt14", .93f), Missile => ("fx/bolt65", 1.48f),
                _ => ("fx/bolt19", 1.12f)
            };
            Sprite(sprite, point, width * z, Mathf.RadToDeg(MathF.Atan2(tangent.Y, tangent.X)), White, true);
            return;
        }
        float impact = fade / (1 - travel);
        if (heavy)
        {
            Ring(target, z * (kind == Mortar ? 2 : 1) * (1 - impact), WithAlpha(Amber, impact));
            Sprite("fx/explosion03", target, z * (1.9f - impact), angle, WithAlpha(White, impact));
        }
        else
        {
            float radius = z * (kind == Scatter ? .11f : .21f) * impact;
            Disc(target, radius, WithAlpha(Amber, .7f));
            Disc(target, radius * .5f, White);
        }
    }
}

using Godot;
using CryoSector.Logic;
using Vector2 = System.Numerics.Vector2;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;

public partial class Sector
{
    void Bar(Vector2 p, float width, double part, Color color)
    {
        Fill(p, new(width, 6), Panel);
        Fill(p, new(width * (float)Math.Clamp(part, 0, 1), 6), color);
    }
    // Godot retains this CanvasItem between frames. The 10,000 landing
    // tiles only need a new draw list if the view changes.
    readonly Node2D terrain = new() { ShowBehindParent = true };
    (Vector2 Camera, Vector2 Center, float Scale, bool Grid) lastView;
    void RefreshTerrain()
    {
        var view = (ViewCenter, projectionCenter, pixelsPerCell, !Landing && (tool != null || source != null));
        if (view == lastView) return;
        lastView = view;
        terrain.QueueRedraw();
    }

    ImageTexture? ground;
    ImageTexture Ground()
    {
        if (ground != null) return ground;
        // Three uniform 7×7 patches in the original 2400 px texture.
        using var source = Texture("surface").GetImage();
        const int size = 24;
        using var result = Image.CreateEmpty(Session.Size * size, Session.Size * size, false, source.GetFormat());
        for (int y = 0; y < Session.Size; y++)
            for (int x = 0; x < Session.Size; x++)
            {
                var (u, v) = game.Floor[y][x] switch
                {
                    'i' => (58, 48),
                    'r' => (16, 18),
                    _ => (8, 36)
                };
                var patch = new Rect2I((u + x % 7) * size, (v + y % 7) * size, size, size);
                result.BlitRect(source, patch, new Vector2I(x * size, y * size));
            }
        return ground = ImageTexture.CreateFromImage(result);
    }

    void DrawTerrain()
    {
        if (pixelsPerCell <= 0) return;
        terrain.DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(12, 26, 41));
        float z = pixelsPerCell;
        var map = new Rect2(G(ScreenAt(Vector2.Zero)), Godot.Vector2.One * (Session.Size * z));
        terrain.DrawTextureRect(Ground(), map, false);
        var cliffs = Texture("cliffs");
        var start = Cell.At(ViewCenter - projectionCenter / z);
        var end = Cell.At(ViewCenter + projectionCenter / z);
        for (int y = Math.Max(0, start.Y); y <= Math.Min(99, end.Y); y++)
            for (int x = Math.Max(0, start.X); x <= Math.Min(99, end.X); x++)
            {
                var cell = new Cell(x, y);
                var p = G(ScreenAt(cell.Center));
                char tile = game.Tile(cell);
                var bounds = new Rect2(p - Godot.Vector2.One * z / 2, Godot.Vector2.One * z);
                if (tile == '#')
                {
                    int mask = 0;
                    for (int d = 0; d < 4; d++)
                        if (game.Tile(cell.Next(d)) != '#') mask |= 1 << d;
                    int row = ((x * 37) ^ (y * 53) ^ (x * y >> 2)) & 3;
                    terrain.DrawTextureRectRegion(cliffs, bounds.Grow(.25f), new Rect2(mask * 48, row * 48, 48, 48));
                    continue;
                }
                int ore = Ore.Symbols.IndexOf(tile);
                if (ore >= 0)
                {
                    int variant = ((x * 37) ^ (y * 53) ^ (x * y >> 2)) & 3;
                    string id = "vein" + ore + (variant == 0 ? "" : "_" + variant);
                    terrain.DrawTextureRect(Texture(id), bounds, false);
                }
                if (tile == 'R') terrain.DrawTextureRect(Texture("rift"), bounds, false);
                if (lastView.Grid) terrain.DrawRect(bounds.Grow(-.5f), Rgb(12, 42, 61, 38), false, 1);
            }
    }
    void World()
    {
        float z = pixelsPerCell;
        if (z <= 0) return;
        var origin = Landing ? new Cell(cursor.X - 1, cursor.Y - 1) : cursor;
        bool overZone = !blocked && Session.Inside(cursor) && (Landing || tool != null) &&
            origin.Area(All[Landing ? Hub : tool!.Value].Size).Any(p => game.Restricted(p.Center, Landing));
        if (overZone || !Landing && game.Restricted(game.Robot, false))
        {
            var center = G(ScreenAt(game.SpawnCenter));
            float radius = (Landing ? Rules.CoreRadius : Rules.BuildRadius) * z;
            float step = Mathf.Tau / Math.Max(16, Mathf.RoundToInt(radius * Mathf.Tau / 32));
            for (float a = 0; a < Mathf.Tau - .001f; a += step)
                DrawArc(center, radius, zoneAngle + a, zoneAngle + a + step * .62f, 5, Rgb(255, 45, 49), 4, true);
        }
        if (Landing)
        {
            foreach (var site in Sites)
                Ring(ScreenAt(site.Center), 26, Teal);
            if (!blocked && Session.Inside(cursor))
                Ghost(Hub, new(cursor.X - 1, cursor.Y - 1));
            return;
        }
        foreach (var w in game.Wires)
        {
            var a = ScreenAt(w.A.Center);
            var b = ScreenAt(w.B.Center);
            Line(a, b, 5, Panel);
            Line(a, b, 2, Amber);
        }
        float fraction = elapsed / Session.Dt;
        foreach (var b in game.Buildings)
        {
            var p = ScreenAt(b.Center);
            float size = z * b.Info.Size;
            if (b is Conveyor belt)
                DrawBelt(belt, p, z, fraction);
            else if (b is Drill or Turret || b.Kind == Wind)
            {
                Sprite(b is Turret ? "mount" : "drillBase", p, size);
                float angle = b is Turret t ? t.Angle : (float)b.Rotation;
                Sprite(b.Kind + "Top", p, size, angle, b.Efficiency <= 0 ? Colors.Gray : Colors.White);
            }
            else
                Sprite(b.Kind.ToString(), p, size, b.Dir * 90);
            var top = p - new Vector2(size / 2);
            if (b.Hp < b.Info.Life)
                Bar(top, size, b.Hp / b.Info.Life, Danger);
            string mark = b.Warning != "" ? "!" : b is Turret gun && gun.Empty ? "0" : b.Kind == Burner && b.Bin[2] == 0 && b.Energy == 0 ? "C" :
                b.Efficiency < 1 ? game.Wires.Any(w => w.Has(b)) ? $"{b.Efficiency:P0}" : "×" : "";
            if (mark != "")
            {
                Fill(top, new(Measure(mark, 22).X + 6, 21), Panel);
                Text(mark, top.X + 2, top.Y, 22, b.Efficiency == 0 ? Danger : Amber);
            }
            if (b == selected)
            {
                Outline(new(top.X, top.Y, size, size), 3, Teal);
                if (b.Kind != Bridge && b.Info.Range > 0)
                    Ring(p, b.Info.Range * z, Teal);
            }
        }
        DrawCargo(z, fraction);
        foreach (var b in game.Buildings)
        {
            if (b.Kind == Bridge && game.BridgeEnd(b.Pos, b.Dir) is Building end)
                BridgeSpan(b.Center, end.Center, z, b == selected || end == selected ? Teal : Amber);
            if (b.Kind == Selector && b.Select >= 0)
                Sprite("ore" + b.Select, ScreenAt(b.Center), z * .65f);
        }
        foreach (var station in game.Stations)
        {
            if (station.Target is not { } target || station.Efficiency <= 0) continue;
            var a = ScreenAt(station.Center);
            var b = ScreenAt(target.Center);
            float phase = ((game.Ticks % Session.Rate) + fraction) / Session.Rate;
            Line(a, b, z * .11f, WithAlpha(Teal, .32f));
            Line(a, b, z * .035f, Teal);
            Disc(Vector2.Lerp(a, b, phase), z * .075f, White);
            Ring(b, z * (.22f + phase * .35f), WithAlpha(Teal, 1 - phase));
        }
        plannedBelts.Clear();
        foreach (var q in game.Plans)
            if (q.Kind is Belt or Fast) plannedBelts[q.Pos] = q.Old?.Dir ?? q.Dir;
        foreach (var q in game.Plans)
        {
            var tint = WithAlpha(game.Funded(q) ? Colors.White : Amber, .54f);
            if (plannedBelts.TryGetValue(q.Pos, out int direction))
                Track(q.Kind, ScreenAt(q.Center), z, direction, Connections(q.Pos, direction, true), 0, tint);
            else
                Sprite(q.Kind.ToString(), ScreenAt(q.Center), z * All[q.Kind].Size, q.Dir * 90, tint);
        }
        if (selectionStart == null && !blocked && tool is Kind kind)
            Ghost(kind, cursor);
        if (source != null)
        {
            var target = game.At(cursor);
            var end = ScreenAt(target?.Center ?? cursor.Center);
            Ring(ScreenAt(source.Center), Session.WireRange * z, Amber);
            if (target != source)
            {
                var color = !blocked && game.CanWire(source, cursor) ? Teal : Danger;
                if (target == null && !blocked)
                    Sprite("Pole", end, z, 0, WithAlpha(color, .75f));
                Line(ScreenAt(source.Center), end, 5, Panel);
                Line(ScreenAt(source.Center), end, 2, color);
                Ring(end, z * (target?.Info.Size ?? 1) * .5f, color);
            }
        }
        if (game.Mining is Cell mine)
            Line(ScreenAt(game.Robot), ScreenAt(mine.Center), 3, Teal);
        foreach (var e in game.Enemies)
        {
            var p = ScreenAt(Vector2.Lerp(e.Previous, e.Position, fraction));
            float heading = Mathf.Lerp(e.PreviousHeading, e.Heading, fraction);
            var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
            bool scout = e is Swarm;
            float beat = (game.Ticks + fraction) * (scout ? .29f : .18f) + e.Position.X + e.Position.Y;
            float lift = .12f + .035f * MathF.Sin(beat);
            string hull = scout ? "swarm" : "crawler";
            float width = z * (scout ? .88f : 1.14f);
            float angle = Mathf.RadToDeg(heading);
            Sprite(hull, p + new Vector2(.055f, lift) * z, width, angle, Rgb(13, 16, 36, 102));
            p += forward * (e.Strike * .19f * z);
            p.Y -= (lift - .12f) * z;
            Sprite(hull, p, width, angle);
            if (e.Strike > 0)
                Disc(p + forward * (.46f * width), z * .13f * e.Strike, Amber);
            if (e.Hp < e.Max)
                Bar(p - new Vector2(z / 2, z * .65f), z, e.Hp / e.Max, Danger);
        }
        DrawDemolition(z);
        DrawShuttle(z, fraction);
        if (selectionStart == null && tool != null)
            Ring(ScreenAt(game.Robot), 6 * z, WithAlpha(Teal, .65f));
        foreach (var fx in game.Effects)
        {
            if (game.Ticks < fx.Start) continue;
            float t = (game.Ticks - fx.Start) / (float)fx.Lifetime;
            float phase = Math.Min(1, t + fraction / fx.Lifetime);
            var a = ScreenAt(fx.From);
            var b = ScreenAt(fx.To);
            if (fx.Type == null)
            {
                var tip = Vector2.Lerp(a, b, Math.Min(1, phase * 1.6f));
                var tail = Vector2.Lerp(a, b, Math.Max(0, phase * 1.6f - .6f));
                Line(tail, tip, z * .12f, WithAlpha(Amber, .55f));
                Line(tail, tip, z * .045f, White);
                Disc(tip, z * .09f, Amber);
            }
            else if (fx.Type == Hub)
            {
                Explosion(b, z, phase, fx.Start);
                continue;
            }
            else
            {
                TurretShot(fx, a, b, z, phase);
                continue;
            }
            if (t >= .5f)
                Disc(b, z * (1 - t) * .6f, WithAlpha(Amber, 1 - t));
        }
        if (game.Snow > 0)
        {
            DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(24, 45, 77, (int)(game.Snow * 65)));
            Snow(game.Snow, (game.Ticks + fraction) * Session.Dt);
        }
    }
    void Explosion(Vector2 center, float z, float age, int seed)
    {
        float spread = age * (2 - age);
        for (int i = 0; i < 3; i++)
        {
            float angle = seed * .73f + i * MathF.Tau / 3;
            var drift = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (.68f * spread);
            drift.Y -= .65f * age;
            Sprite(i == 1 ? "fx/blackSmoke11" : "fx/blackSmoke04", center + z * drift,
                z * (.45f + spread), Mathf.RadToDeg(angle + age), WithAlpha(White, .65f * (1 - age)));
        }
        if (age < .75f)
            Sprite($"fx/explosion{(int)(age * 12):00}", center, z * (1 + spread * 1.4f),
                Mathf.RadToDeg(seed * .73f), WithAlpha(White, Math.Min(1, (.75f - age) * 5)));
    }

    void DrawShuttle(float z, float fraction)
    {
        var p = ScreenAt(game.Robot);
        float size = z * 1.18f;
        float angle = Mathf.RadToDeg(heading);
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var side = new Vector2(-forward.Y, forward.X);
        Sprite("robot", p + new Vector2(.08f, .14f) * z, size, angle, Rgb(5, 13, 28, 110));
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var nozzle = p + size * (-.425f * forward + sign * .15625f * side);
            float pulse = .5f + .5f * MathF.Sin(((game.Ticks % 24) + fraction) * MathF.PI * .5f + sign);
            float length = size * (.085f + .04f * pulse + thrust * (.29f + pulse * .15f));
            Disc(nozzle, size * (.1f + thrust * .08f), Rgb(255, 140, 44, 58));
            var tail = nozzle - forward * length;
            var edge = side * size * .064f;
            DrawColoredPolygon([G(nozzle - edge), G(tail), G(nozzle + edge)], Rgb(255, 116, 37));
            DrawColoredPolygon([G(nozzle - edge * .65f), G(Vector2.Lerp(nozzle, tail, .68f)),
                G(nozzle + edge * .65f)], Rgb(255, 240, 160));
        }
        Sprite("robot", p, size, angle);
    }

    void DrawDemolition(float z)
    {
        if (selectionStart != null)
        {
            var area = SelectionBox;
            var corner = ScreenAt(new(area.Left, area.Top));
            var rect = new Rect2(G(corner), new((area.Right - area.Left + 1) * z, (area.Bottom - area.Top + 1) * z));
            DrawRect(rect, WithAlpha(Danger, .2f));
            Outline(rect, 2, Danger);
            foreach (var b in game.Buildings)
                if (b != game.Core && area.Intersects(b.Pos, b.Info.Size))
                    Outline(new Rect2(G(ScreenAt(b.Pos.Center - new Vector2(.5f))), Godot.Vector2.One * b.Info.Size * z), 2, Amber);
        }
        foreach (var b in game.Demolition)
        {
            var p = ScreenAt(b.Center);
            float radius = z * b.Info.Size * .34f;
            var slash = new Vector2(radius, -radius);
            Line(p - slash, p + slash, 3, Danger);
            Line(p - new Vector2(radius), p + new Vector2(radius), 3, Danger);
        }
        if (game.ActiveDemolition is Building target)
        {
            var p = ScreenAt(target.Center);
            Line(ScreenAt(game.Robot), p, 2, Amber);
            Bar(p - new Vector2(z * .5f, z * .52f), z, (float)game.DismantleProgress / Session.DismantleTicks, Amber);
        }
    }

    void BridgeSpan(Vector2 from, Vector2 to, float z, Color color)
    {
        var direction = Vector2.Normalize(to - from);
        var start = ScreenAt(from + direction * .38f);
        var end = ScreenAt(to - direction * .38f);
        Line(start, end, z * .21f, WithAlpha(Panel, .78f));
        Line(start, end, z * .055f, color);
        var normal = new Vector2(-direction.Y, direction.X);
        for (int i = 1; i < Vector2.Distance(from, to); i++)
        {
            var tip = ScreenAt(from + direction * i);
            Line(tip, tip + (normal - direction) * z * .11f, 2, color);
            Line(tip, tip - (normal + direction) * z * .11f, 2, color);
        }
    }

    void Ghost(Kind k, Cell p)
    {
        int size = All[k].Size;
        var center = ScreenAt(p.Center + new Vector2((size - 1) * .5f));
        bool cross = game.At(p) is Conveyor c && (k == Belt || k == Fast && c.Kind == Fast) && c.Dir % 2 != dir % 2;
        var color = game.Valid(cross ? Cross : k, p) ? Teal : Danger;
        int facing = Facing(p);
        if (!cross && k is Belt or Fast)
            Track(k, center, CellScale, facing, Connections(p, facing, true), 0, WithAlpha(color, .8f));
        else
            Sprite((cross ? Cross : k).ToString(), center, size * CellScale, facing * 90, WithAlpha(color, .8f));
        Outline(new(center.X - size * CellScale / 2, center.Y - size * CellScale / 2, size * CellScale, size * CellScale), 2, color);
        if (k == Bridge)
        {
            if (game.BridgeEnd(p, facing, true) is Building start)
                BridgeSpan(start.Center, p.Center, CellScale, color);
            if (game.BridgeEnd(p, facing) is Building end)
                BridgeSpan(p.Center, end.Center, CellScale, color);
            else
                Line(center, ScreenAt(p.Center + (p.Next(facing).Center - p.Center) * All[k].Range), 2, color);
        }
        else if (All[k].Range > 0)
            Ring(center, All[k].Range * CellScale, color);
        if (k == Pole)
            Ring(center, 4 * CellScale, color);
    }
}

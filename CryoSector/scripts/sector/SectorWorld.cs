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
        var view = (camera, projectionCenter, pixelsPerCell, !Landing && (tool != null || source != null));
        if (view == lastView) return;
        lastView = view;
        terrain.QueueRedraw();
    }

    void DrawTerrain()
    {
        if (pixelsPerCell <= 0) return;
        terrain.DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(12, 26, 41));
        float z = pixelsPerCell;
        var start = Cell.At(camera - projectionCenter / z);
        var end = Cell.At(camera + projectionCenter / z);
        for (int y = Math.Max(0, start.Y); y <= Math.Min(99, end.Y); y++)
            for (int x = Math.Max(0, start.X); x <= Math.Min(99, end.X); x++)
            {
                var cell = new Cell(x, y);
                var p = G(ScreenAt(cell.Center));
                char tile = game.Tile(cell);
                int v = ((x * 283 + y * 157) ^ (x * y * 31)) % 6;
                var bounds = new Rect2(p - Godot.Vector2.One * z / 2, Godot.Vector2.One * z);
                terrain.DrawTextureRect(Texture((tile == '#' ? "rock" : "ice") + v), bounds.Grow(.225f), false);
                int ore = Ore.Symbols.IndexOf(tile);
                if (ore >= 0) terrain.DrawTextureRect(Texture("vein" + ore), bounds, false);
                if (tile == 'R') terrain.DrawTextureRect(Texture("rift"), bounds, false);
                if (lastView.Grid) terrain.DrawRect(bounds.Grow(-.5f), Rgb(12, 42, 61, 38), false, 1);
            }
    }
    void World()
    {
        float z = pixelsPerCell;
        if (z <= 0) return;
        var spawn = ScreenAt(game.Spawn.Center);
        if (Landing || tool != null)
        {
            float radius = (Landing ? Rules.CoreRadius : Rules.BuildRadius) * z;
            Disc(spawn, radius, Rgb(255, 53, 66, 54));
            Ring(spawn, radius, Danger);
        }
        Sprite("spawn", spawn, Landing ? 32 : z * 1.6f);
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
        foreach (var b in game.Buildings)
        {
            var p = ScreenAt(b.Center);
            float size = z * b.Info.Size;
            if (b is Drill or Turret || b.Kind == Wind)
            {
                Sprite(b is Turret ? "mount" : "drillBase", p, size);
                float angle = b is Turret t ? t.Angle : (float)b.Rotation;
                Sprite(b.Kind + "Top", p, size, angle, b.Efficiency <= 0 ? Colors.Gray : Colors.White);
            }
            else
                Sprite(b.Kind.ToString(), p, size, b.Dir * 90);
            if (b is Conveyor c && c.Item >= 0)
                Sprite("ore" + c.Item, p + (c.Pos.Next(c.Dir).Center - c.Pos.Center) * z * (c.Progress / 24f - .5f), z * .65f);
            if (b.Kind == Kind.Buffer && Array.FindIndex(b.Bin, n => n > 0) is int r && r >= 0)
            {
                Sprite("ore" + r, p, z);
                Bar(p + new Vector2(-z, z - 9), size, b.Bin[r] * Rules.Values[r] / 200, Teal);
            }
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
            if (b == selected || repair.Contains(b))
            {
                Outline(new(top.X, top.Y, size, size), 3, Teal);
                if (b.Info.Range > 0)
                    Ring(p, b.Info.Range * z, Teal);
            }
        }
        foreach (var q in game.Plans)
            Sprite(q.Kind.ToString(), ScreenAt(q.Center), z * All[q.Kind].Size, q.Dir * 90, WithAlpha(q.Active ? Colors.White : Amber, .54f));
        if (!blocked && tool is Kind kind)
            Ghost(kind, cursor);
        if (source != null)
        {
            Line(ScreenAt(source.Center), mouse, 3, Amber);
            Ring(ScreenAt(source.Center), 10 * z, Amber);
        }
        if (game.Mining is Cell mine)
            Line(ScreenAt(game.Robot), ScreenAt(mine.Center), 3, Teal);
        foreach (var e in game.Enemies)
        {
            var p = ScreenAt(e.Position);
            Sprite(e is Swarm ? "swarm" : "crawler", p, e is Swarm ? z * .85f : z * 1.22f);
            if (e.Hp < e.Max)
                Bar(p - new Vector2(z / 2, z * .65f), z, e.Hp / e.Max, Danger);
        }
        Sprite("robot", ScreenAt(game.Robot), z * 1.1f);
        if (tool != null)
            Ring(ScreenAt(game.Robot), 6 * z, WithAlpha(Teal, .65f));
        foreach (var fx in game.Effects)
        {
            float t = (game.Ticks - fx.Start) / 6f;
            var a = ScreenAt(fx.From);
            var b = ScreenAt(fx.To);
            if (fx.Type == Hub)
                Ring(b, z * (t + .3f), Amber);
            else if (fx.Type == Laser)
                Line(a, b, 5, Teal);
            else
                Disc(Vector2.Lerp(a, b, Math.Min(1, t * 2)), 5, Amber);
            if (t >= .5f)
                Disc(b, z * (1 - t) * .6f, WithAlpha(Amber, 1 - t));
        }
        if (game.Snow > 0)
        {
            DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(24, 45, 77, (int)(game.Snow * 65)));
            Snow(game.Snow, game.Ticks * Session.Dt);
        }
    }
    void Ghost(Kind k, Cell p)
    {
        int size = All[k].Size;
        var center = ScreenAt(p.Center + new Vector2((size - 1) * .5f));
        bool cross = game.At(p) is Conveyor c && (k == Belt || k == Fast && c.Kind == Fast) && c.Dir % 2 != dir % 2;
        var color = game.Valid(cross ? Cross : k, p) ? Teal : Danger;
        Sprite((cross ? Cross : k).ToString(), center, size * CellScale, Facing(p) * 90, WithAlpha(color, .8f));
        Outline(new(center.X - size * CellScale / 2, center.Y - size * CellScale / 2, size * CellScale, size * CellScale), 2, color);
        if (All[k].Range > 0)
            Ring(center, All[k].Range * CellScale, color);
        if (k == Pole)
            Ring(center, 4 * CellScale, color);
    }
}

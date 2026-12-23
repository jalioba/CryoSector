using Godot;
using CryoSector.Logic;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Ore;

public partial class Sector
{
    void Meter(System.Numerics.Vector2 p, float width, double fraction, Color color)
    {
        int count = Math.Max(1, (int)(width / 13));
        float pitch = width / count;
        Fill(p - new System.Numerics.Vector2(2, 2), new(width + 4, 15), Rgb(6, 12, 24));
        for (int i = 0; i < count; i++)
        {
            var cell = p + new System.Numerics.Vector2(i * pitch, 0);
            Fill(cell, new(pitch - 2, 11), Rgb(43, 54, 78));
            float filled = (pitch - 2) * (float)Math.Clamp(fraction * count - i, 0, 1);
            if (filled <= 0) continue;
            Fill(cell, new(filled, 11), color.Darkened(.22f));
            Fill(cell, new(filled, 6), color);
            Fill(cell, new(filled, 2), color.Lightened(.45f));
        }
    }

    void Status()
    {
        Origin(Godot.Vector2.Zero);
        if (LayoutButton("Research", 0, 0)) OpenResearch();
        AtPanel("Status", 0, 0);
        int seconds = game.Clock / Session.Rate;
        float hp = game.CoreHealth;
        Sprite("Hub", new(34, 32), 46);
        Text($"Волна {game.WaveIndex}/{game.Waves.Length}", 68, 11, 26, Amber);
        Text(game.WaveIndex == game.Waves.Length ? $"Целей {game.Enemies.Count}" :
            $"Через {Time(Math.Max(0, game.NextWave - seconds))}", 68, 35, 22);
        Meter(new(12, 61), 146, hp, hp > .3f ? Teal : Danger);
        Text($"{hp:P0}", 168, 56, 21);
        int next = game.WeatherIndex + 1;
        string forecast = next < game.Rules.Weather.Length
            ? $" → {Skies[game.Rules.Weather[next][1]]} {Time(game.Rules.Weather[next][0] - seconds)}" : "";
        Text(Skies[game.Sky] + forecast, 12, 81, 20, Muted);
        if (Button(paused ? "Пуск" : "Пауза", PauseKey.Position.X, PauseKey.Position.Y, PauseKey.Size.X, PauseKey.Size.Y, paused)) paused = !paused;
        if (LayoutButton("Status/Menu", 0, 0)) pausePanel.Show();
    }

    void Resources()
    {
        AtPanel("Header", 0, 0);
        for (int i = 0; i < game.Stock.Length; i++)
        {
            int x = 8 + i % 4 * 96, y = 6 + i / 4 * 33;
            Sprite("ore" + i, new(x + 14, y + 15), 29);
            var amount = game.Stock[i];
            Text(amount >= 10000 ? $"{amount / 1000f:0.#}k" : amount.ToString(),
                x + 33, y + 6, 23, amount > 0 ? White : Muted);
            if (interactive && Over(x, y, 96, 33))
            {
                Box(x, 80, 224, 36);
                Text($"{Names[i]}  {amount}/{game.Limit(i)}", x + 10, 90, 21);
            }
        }
        Line(new(396, 10), new(396, 66), 1, Muted);
        var grids = game.Networks;
        double max = grids.Sum(n => n.Max);
        Text($"{grids.Sum(n => n.Demand):0} / {grids.Sum(n => n.Output):0} Вт", 412, 12, 23,
            grids.Any(n => n.Fractions.Min() < .999) ? Danger : Teal);
        Text(max > 0 ? $"Заряд {grids.Sum(n => n.Charge) / max:P0}" : "Нет аккумуляторов", 412, 44, 20, Muted);
    }

    Rect2 ItemRect(int group, int index)
    {
        int columns = group == 0 ? 4 : 5;
        float pitch = (Area("Palette").Size.X - 16) / columns;
        return new(8 + index % columns * pitch, 54 + index / columns * 73, pitch - 3, 70);
    }

    Rect2 PaletteBounds()
    {
        var rect = Area("Palette");
        return category < 0 ? rect.GrowSide(Side.Top, -194) : rect;
    }

    void Palette()
    {
        var rect = PaletteBounds();
        Origin(Godot.Vector2.Zero);
        Box(rect);
        Origin(Area("Palette").Position);
        string? label = null;
        for (int i = 0; i < Groups.Length; i++)
        {
            var button = GetNode<Button>("BattleLayout/Palette/Category" + (i + 1));
            var r = button.GetRect();
            if (Button("", r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, category == i))
                Choose(i);
            Explain((i + 1).ToString(), r.Position.X + 11, r.Position.Y + 9, 29, category == i ? Teal : White);
            Sprite(Groups[i][0].ToString(), N(r.GetCenter()) + new System.Numerics.Vector2(13, 0), 42);
            if (interactive && Over(r)) label = button.Text;
        }
        if (category < 0)
        {
            if (label != null) { Box(0, 140, rect.Size.X, 48); Explain(label, 17, 149, 22, Teal); }
            return;
        }
        var group = Groups[category];
        for (int i = 0; i < group.Length; i++)
        {
            var slot = ItemRect(category, i);
            float x = slot.Position.X, y = slot.Position.Y;
            var k = group[i];
            bool known = game.Known(k);
            if (Button("", x, y, slot.Size.X, slot.Size.Y, tool == k))
            {
                if (!known) { OpenResearch(k); return; }
                tool = k;
                manualDirection = false;
                selected = null;
                source = null;
            }
            Sprite(k.ToString(), N(slot.GetCenter()), 52, tint: known ? White : LockedTint);
            if (!known) DrawLock(slot.End.X - 15, slot.End.Y - 15);
            if (interactive && Over(slot)) paletteHint = k;
        }
        var current = GetNode<Button>("BattleLayout/Palette/Category" + (category + 1));
        Explain(label ?? current.Text, 16, 11, 23, Teal);
        if (tool == Belt && label == null && GuideButton(steel ? "Железо → медь" : "Медь", 158, 7, 210, 43))
            steel = !steel;
        if (paletteHint is Kind hovered) Description(hovered);
    }
}

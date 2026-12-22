using Godot;
using CryoSector.Logic;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Ore;

public partial class Sector
{
    void Status()
    {
        Origin(Godot.Vector2.Zero);
        if (LayoutButton("Research", 0, 0)) OpenResearch();
        AtPanel("Status", 0, 0);
        int seconds = game.Clock / Session.Rate;
        float hp = Math.Clamp(game.Core!.Hp / 2000, 0, 1);
        Sprite("Hub", new(34, 32), 46);
        Text($"Волна {game.WaveIndex}/10", 68, 11, 26, Amber);
        Text(game.WaveIndex == 10 ? $"Целей {game.Enemies.Count}" :
            $"Через {Time(Math.Max(0, game.NextWave - seconds))}", 68, 35, 22);
        Bar(new(12, 61), 146, hp, hp > .3f ? Teal : Danger);
        Text($"{hp:P0}", 168, 56, 21);
        int next = game.WeatherIndex + 1;
        string forecast = next < Rules.Weather.Length
            ? $" → {Skies[Rules.Weather[next][1]]} {Time(Rules.Weather[next][0] - seconds)}" : "";
        Text(Skies[game.Sky] + forecast, 12, 81, 20, Muted);
        if (Button(paused ? "Пуск" : "Пауза", 232, 10, 82, 40, paused)) paused = !paused;
        if (LayoutButton("Status/Menu", 0, 0)) menu = true;
    }

    void Resources()
    {
        AtPanel("Header", 0, 0);
        for (int i = 0; i < 8; i++)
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

    void Training()
    {
        AtPanel("Training", 0, 0);
        string hint = game.Lesson switch
        {
            0 => $"Пройдено {Math.Min(5, game.Distance):0.0} / 5   ·   Стрелки тоже двигают робота",
            1 => "Дальше 4 клеток от ядра подведите провод через ЛЭП.",
            2 => "Начните у края бура. Колесо поворачивает стрелки.",
            3 => "Поставьте турель через клетку от медного бура.",
            _ => "Бур → лента → турель. Для второй используйте ещё один выход."
        };
        Text($"{game.Lesson + 1}/6", 14, 12, 23, Teal);
        Text(Tasks[game.Lesson], 62, 12, 23);
        if (interactive && Over(0, 0, 504, 42))
        {
            Box(0, -44, 638, 40);
            Text(hint, 14, -32, 21, Muted);
        }
        if (LayoutButton("Training/Skip", 0, 0)) game.Lesson = -1;
    }

    Rect2 PaletteBounds()
    {
        var rect = Area("Palette");
        return category < 0 ? rect.GrowSide(Side.Top, -156) : rect;
    }

    void Palette()
    {
        var rect = PaletteBounds();
        Origin(Godot.Vector2.Zero);
        Box(rect, Panel);
        Origin(Area("Palette").Position);
        string? label = null;
        for (int i = 0; i < Groups.Length; i++)
        {
            var button = GetNode<Button>("BattleLayout/Palette/Category" + (i + 1));
            var r = button.GetRect();
            if (Button("", r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, category == i))
                Choose(i);
            Sprite(Groups[i][0].ToString(), N(r.GetCenter()) + new System.Numerics.Vector2(6, 0), 33);
            Text((i + 1).ToString(), r.Position.X + 4, r.Position.Y + 5, 18, category == i ? Teal : Muted);
            if (interactive && Over(r)) label = button.Text;
        }
        if (category < 0)
        {
            if (label != null) { Box(0, 115, 302, 38); Text(label, 12, 125, 22, Teal); }
            return;
        }
        var group = Groups[category];
        int columns = category == 0 ? 4 : 5;
        int pitch = 290 / columns;
        for (int i = 0; i < group.Length; i++)
        {
            int x = 6 + i % columns * pitch, y = 44 + i / columns * 58;
            var k = group[i];
            bool known = game.Known(k);
            if (Button("", x, y, pitch - 2, 56, tool == k))
            {
                if (!known) { OpenResearch(k); return; }
                tool = k;
                manualDirection = false;
                selected = null;
                source = null;
            }
            Sprite(k.ToString(), new(x + pitch / 2 - 1, y + 28), 43, tint: known ? White : LockedTint);
            if (!known) DrawLock(x + pitch - 14, y + 43);
            if (interactive && Over(x, y, pitch - 2, 56)) paletteHint = k;
        }
        var current = GetNode<Button>("BattleLayout/Palette/Category" + (category + 1));
        Text(label ?? current.Text, 12, 14, 21, Teal);
        if (tool == Belt && Button(steel ? "Железо → медь" : "Медная лента", 134, 5, 162, 34))
            steel = !steel;
        if (paletteHint is Kind hovered) Description(hovered);
    }
}

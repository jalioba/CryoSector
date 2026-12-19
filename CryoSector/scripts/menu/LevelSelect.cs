using Godot;
using CryoSector.Data;

public partial class LevelSelect : MenuView
{
    int selected;
    float alpha;
    public override void _Ready()
    {
        base._Ready();
        selected = Selection;
        GetNode<Control>("Layout").Hide();
    }

    protected override void Frame(float dt)
    {
        step = dt;
        alpha = Math.Min(1, alpha + dt / .25f);
        DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(70, 74, 80));
        Caption("Layout/Title", 60);
        Caption("Layout/Moon", 27, Gray);
        if (ActionButton("Layout/Back", true, 33) || Hit(Key.Escape)) Go("Main");
        var map = Layout("Layout/Map");
        Box(map, Rgb(0, 0, 0, 110));
        Vector2 Point(int i) => map.Position + Layout("Layout/Map/Site" + (i + 1)).GetCenter();
        for (int i = 0; i < 3; i++) DrawLine(Point(i), Point(i + 1), Rgb(255, 255, 255, 70), 4);
        for (int i = 0; i < Level.All.Length; i++)
        {
            var level = Level.All[i];
            var center = Point(i);
            bool over = !Busy && G(mouse).DistanceTo(center) < 45;
            var color = level.State switch
            {
                LevelState.Completed => Rgb(80, 210, 110),
                LevelState.Available => Rgb(245, 200, 60),
                _ => Rgb(130, 130, 130)
            };
            if (i == selected) DrawCircle(center, 51, Teal, false, 1);
            DrawCircle(center, over ? 42 : 36, color);
            var num = level.Number.ToString();
            var size = Measure(num, 39);
            Text(num, center.X - size.X / 2, center.Y - size.Y / 2, 39, Rgb(20, 20, 20));
            if (over && Released && level.State != LevelState.Locked) { selected = i; alpha = 0; }
        }
        var card = Layout("Layout/Card");
        Box(card, Rgb(0, 0, 0, 160));
        float x = card.Position.X + 42, y = card.Position.Y + 42;
        if (selected < 0)
        {
            Text("Выберите точку высадки", x, y, 33, Gray);
            Text("Серые точки закрыты до", x, y + 63, 24, Gray);
            Text("победы на предыдущем уровне", x, y + 96, 24, Gray);
            return;
        }
        var l = Level.All[selected];
        Text($"Уровень {l.Number}", x, y, 51, WithAlpha(White, alpha));
        Text(l.Name, x, y + 66, 30, WithAlpha(Teal, alpha));
        string[] titles = ["Карта", "Волн", "Выходы врагов", "Старт", "Враги"];
        string[] values = [$"{l.MapSize}×{l.MapSize}", l.Waves.ToString(), l.Exits, $"{l.Copper} меди, {l.Iron} железа", l.Enemies];
        for (int i = 0; i < titles.Length; i++)
        {
            Text(titles[i], x, y + 150 + i * 81, 22, WithAlpha(Gray, alpha));
            Text(values[i], x, y + 180 + i * 81, 30, WithAlpha(White, alpha));
        }
        Text("Поставьте ядро и защитите его от 10 волн.", x, card.End.Y - 190, 22, WithAlpha(Gray, alpha));
        if (ActionButton("Layout/Card/Land", true, 38, card.Position)) Go("Sector");
    }
}

using Godot;
using CryoSector.Data;
using CryoSector.Logic;

public partial class LevelSelect : MenuView
{
    static readonly Difficulty[] Modes = Enum.GetValues<Difficulty>();
    bool selectionFailed;
    int selected;
    string waveCount = "—";
    float alpha;
    public override void _Ready()
    {
        base._Ready();
        if (!RequirePlayer()) return;
        selected = Selection;
        try { waveCount = SectorFiles.Waves(Catalog.PathOf, SectorFiles.Balance(Catalog.PathOf)).Length.ToString(); }
        catch (InvalidMapException e) { GD.PushWarning(e.Message); }
        GetNode<Control>("Layout").Hide();
    }

    protected override void Frame(float dt)
    {
        step = dt;
        alpha = Math.Min(1, alpha + dt / .25f);
        DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(9, 16, 31));
        Caption("Layout/Title", 60);
        Caption("Layout/Moon", 27, Gray);
        if (ActionButton("Layout/Back", true, 33) || Hit(Key.Escape)) Go("Main");
        var map = Layout("Layout/Map");
        Box(map);
        var hub = map.GetCenter();
        for (int i = 1; i <= 4; i++)
            DrawCircle(hub, i * 91, Rgb(39, 65, 86), false, 2);
        DrawLine(new(map.Position.X + 20, hub.Y), new(map.End.X - 20, hub.Y), Rgb(39, 65, 86), 2);
        DrawLine(new(hub.X, map.Position.Y + 20), new(hub.X, map.End.Y - 20), Rgb(39, 65, 86), 2);
        float angle = Godot.Time.GetTicksMsec() % 12000 / 12000f * Mathf.Tau;
        DrawLine(hub, hub + Vector2.FromAngle(angle) * 364, Rgb(57, 186, 195, 98), 3);
        Vector2 Point(int i) => map.Position + Layout("Layout/Map/Site" + (i + 1)).GetCenter();
        for (int i = 0; i < Level.All.Length - 1; i++) DrawDashedLine(Point(i), Point(i + 1), Rgb(107, 143, 164), 3, 12);
        for (int i = 0; i < Level.All.Length; i++)
        {
            var level = Level.All[i];
            var center = Point(i);
            var site = new Rect2(center - new Vector2(45, 45), new Vector2(90, 90));
            bool unlocked = level.State != LevelState.Locked;
            bool over = unlocked && !Busy && Over(site);
            Keycap(site, unlocked, over || i == selected);
            var num = level.Number.ToString();
            var size = Measure(num, 39);
            Text(num, center.X - size.X / 2, center.Y - size.Y / 2, 39, unlocked ? Amber : Muted);
            if (unlocked && ReleaseOver(site)) { selected = i; alpha = 0; }
        }
        var card = Layout("Layout/Card");
        Box(card);
        float x = card.Position.X + 42, y = card.Position.Y + 42;
        if (selected < 0)
        {
            Text("Выберите точку высадки", x, y, 33, Gray);
            Text("В этой версии доступен", x, y + 63, 24, Gray);
            Text("первый сектор", x, y + 96, 24, Gray);
            return;
        }
        var l = Level.All[selected];
        Text($"Уровень {l.Number}", x, y, 51, WithAlpha(White, alpha));
        Text(l.Name, x, y + 66, 30, WithAlpha(Teal, alpha));
        string[] titles = ["Карта", "Волн", "Выходы врагов", "Старт", "Враги"];
        string[] values = [$"{l.MapSize}×{l.MapSize}", waveCount, l.Exits, $"{l.Copper} меди, {l.Iron} железа", l.Enemies];
        for (int i = 0; i < titles.Length; i++)
        {
            Text(titles[i], x, y + 114 + i * 59, 22, WithAlpha(Gray, alpha));
            Text(values[i], x, y + 136 + i * 59, 30, WithAlpha(White, alpha));
        }
        Rect2 ModeButton(int i) => new(x + i * 186, y + 463, 174, 86);
        Text("Сложность · число врагов", x, y + 422, 29, White);
        for (int i = 0; i < Modes.Length; i++)
        {
            var mode = Modes[i];
            var button = ModeButton(i);
            if (ReleaseOver(button))
            {
                Play("click");
                try
                {
                    Profiles.Local.ChooseDifficulty(mode);
                    selectionFailed = false;
                }
                catch (ProfileException e)
                {
                    GD.PushWarning(e.Message);
                    selectionFailed = true;
                }
            }
        }
        for (int i = 0; i < Modes.Length; i++)
        {
            var mode = Modes[i];
            var button = ModeButton(i);
            bool active = Profiles.Local.Mode == mode;
            Keycap(button, active, !Busy && Over(button));
            string title = mode.Title(), percent = $"{(int)mode}%";
            float center = button.GetCenter().X;
            Text(title, center - Measure(title, 24).X / 2, button.Position.Y + 16, 24, White);
            Text(percent, center - Measure(percent, 31).X / 2, button.Position.Y + 46, 31, active ? Teal : Gray);
        }
        if (selectionFailed)
            Text("Ошибка чтения рекордов. Выберите сложность ещё раз.", x, card.End.Y - 204, 20, Danger);
        else if (Profiles.Local.Progress is { } stats)
        {
            Text($"{(stats.Completed ? "Сектор пройден" : "Сектор доступен")} · Рекорд {stats.Best}", x, card.End.Y - 204, 24, Teal);
            if (stats.Leader.Length > 0)
                Text($"Лучший · {stats.Leader} · {stats.Record}", x, card.End.Y - 168, 20, Gray);
        }
        if (ActionButton("Layout/Card/Land", !selectionFailed, 38, card.Position)) Go("Sector");
    }
}

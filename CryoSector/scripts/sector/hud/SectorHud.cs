using Godot;
using CryoSector.Logic;
using Vector2 = System.Numerics.Vector2;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;

public partial class Sector
{
    static readonly Kind[][] Groups = [
        [Belt,Fast,Cross,Router,Selector,Overflow,Underflow,Bridge],
        [Cannon,Scatter,Rapid,Flame,Laser,Mortar,Missile,CopperWall,IronWall,BronzeWall],
        [Drill1,Drill2,Drill3,Furnace],
        [Pole,Solar,Burner,Wind,Battery,Bank,Mender]];
    static readonly string[] Arrows = ["→", "↓", "←", "↑"];
    bool interactive;
    static string Time(int s) => $"{s / 60:00}:{s % 60:00}";
    bool Button(string label, float x, float y, float w, float h = 44, bool active = false)
    {
        bool over = interactive && Over(x, y, w, h);
        Keycap(new(x, y, w, h), active || over, over);
        float size = Math.Min(26, 26 * (w - 14) / Math.Max(1, Measure(label, 26).X));
        Text(label, x + (w - Measure(label, size).X) / 2, y + (h - size * .75f) / 2, size, active ? Teal : White);
        if (!over || !Click)
            return false;
        Play("click");
        return true;
    }
    void PanelTitle(string name, float x, float y, float size)
    {
        var title = GetNode<Label>("LandingLayout/" + name + "/Title");
        Text(title.Text, x + title.Position.X, y + title.Position.Y, size, Teal);
    }
    void Hud(bool enable)
    {
        interactive = enable;
        if (Landing)
        {
            AtPanel("Header", 0, 0);
            PanelTitle("Header", 0, 0, 36);
            Text("ЛКМ  Установить ядро     ·     Пунктир отмечает запрет     ·     Esc  Меню", 740, 23, 26);
            AtPanel("Brief", 44, 130);
            PanelTitle("Brief", 44, 130, 34);
            Text($"{game.Mode.Title()} · Волн {game.Waves.Length}", 74, 215);
            Text("Бирюзовые кольца отмечают", 74, 266, 25, Muted);
            Text("три площадки рядом с рудой.", 74, 297, 25, Muted);
            Text("Выберите свободные 3×3", 74, 352);
            Text("рядом с медью.", 74, 384);
            Sprite("Hub", new(130, 498), 104);
            Sprite("vein0", new(288, 498), 86);
            Text("Ядро", 102, 558);
            Text("Медь", 260, 558);
            AtPanel("Legend", 1485, 130);
            PanelTitle("Legend", 1485, 130, 29);
            int line = 0;
            foreach (int r in new[] { Copper, Tin, Iron, Coal })
            {
                Sprite("vein" + r, new(1542, 234 + line * 60), 46);
                Text(Names[r], 1590, 223 + line++ * 60);
            }
            Origin(Godot.Vector2.Zero);
            if (game.Ticks < game.NoticeUntil) Caption(game.Notice, 102, Amber);
            return;
        }
        Status();
        Resources();
        Minimap();
        if (selected != null) Inspector(selected);
        Palette();
        Origin(Godot.Vector2.Zero);
        if (selectionStart != null)
            Caption(blocked || !Session.Inside(cursor) ? "Вне поля · Снос отменится" : "Отпустите R для сноса   ·   Esc отменяет выбор", 102, Danger);
        else if (!blocked && !Overlay) Hover();
        if (selectionStart == null && game.Ticks < game.NoticeUntil)
            Caption(game.Notice, 102, Amber);
        if (paused) Caption("ПАУЗА   ·   Можно ставить чертежи", 146, Amber);
    }

    void Caption(string line, int y, Color color)
    {
        float width = Measure(line, 22).X + 32;
        Box(960 - width / 2, y, width, 38);
        Text(line, 976 - width / 2, y + 11, 22, color);
    }

    static string Purpose(Kind k)
    {
        var info = All[k];
        return k switch
        {
            Hub => "Хранит ресурсы и питает базу",
            Drill1 or Drill2 or Drill3 => "Добывает руду под корпусом",
            Belt or Fast => k == Fast ? "6 клеток/с · Shift вся линия" : "4 клетки/с · колесо поворачивает",
            Cross => "Два независимых прямых потока",
            Router => "4 порта · по очереди на выходы",
            Selector => "Выбранное прямо, прочее вбок",
            Overflow => "Вбок, если прямо занято",
            Underflow => "Прямо, если бока заняты",
            Bridge => "Два конца → → через 2–6 клеток",
            >= Cannon and <= Missile => $"Огонь до {info.Range} кл. · нужны припасы",
            CopperWall or IronWall => $"Задерживает врагов · постройка {info.BuildSeconds} с",
            BronzeWall => "Задерживает противников",
            Furnace => "Медь + олово → бронза",
            Mender => $"Радиус {info.Range} кл. · {RepairStation.Rate} HP/с · по одной цели",
            Pole => "Связь 10 кл. · авто 4 кл. · 8 мест",
            Geo => "180 Вт · только на разломе",
            Solar => "До 20 Вт · зависит от погоды",
            Wind => "До 80 Вт · зависит от ветра",
            Burner => "До 100 Вт · подайте уголь",
            _ => "Запасает избыток энергии"
        };
    }

    static readonly Dictionary<Kind, string> Requirements = All.Keys.ToDictionary(k => k, WorkNeeds);

    static string WorkNeeds(Kind kind)
    {
        var spec = All[kind];
        string needs;
        if (kind is >= Cannon and <= Missile)
        {
            var gun = Turret.Create(kind, default);
            needs = string.Join(" или ", gun.Accepts.Select(r => Names[r]));
            if (gun.FuelLimit > 0) needs += " + (уголь или сера)";
        }
        else needs = kind switch
        {
            Hub => "Принимает груз с лент, выдаёт 30 Вт",
            Drill1 or Drill2 or Drill3 => "Руда под буром и выход на ленту",
            Furnace => "Медь + олово, выход для бронзы",
            Mender => $"Ремонт цели в радиусе {spec.Range} кл.",
            Burner => "Подача угля и связь с сетью",
            Solar => "Свет и связь с сетью",
            Wind => "Ветер и связь с сетью",
            Geo => "Разлом и связь с сетью",
            Pole => "Провод к источнику энергии",
            Battery or Bank => "Сеть с избытком мощности для зарядки",
            Belt or Fast => "Вход с грузом и свободный выход",
            Cross => "Прямые ленты по обе стороны",
            Router => "Вход и свободные выходящие ленты",
            Selector => "Выбор руды, прямой и боковой выходы",
            Overflow or Underflow => "Прямой и боковые выходы",
            Bridge => "Второй конец через 2–6 кл. по стрелке",
            _ => "Без питания и расходников"
        };
        return spec.Watts > 0 ? $"{needs} · {spec.Watts} Вт" : needs;
    }

    void Description(Kind k)
    {
        var info = All[k];
        bool known = game.Known(k);
        var costs = known ? k == Belt && steel && game.Stock[Iron] > 0 ? Price(iron: 1) : info.Cost
                          : Technology.Tree[k].Cost;
        Origin(Godot.Vector2.Zero);
        int height = 218 + 35 * costs.Count(c => c > 0);
        int top = 1056 - height;
        Box(860, top, 572, height);
        Explain(info.Name, 882, top + 14, 24, Teal);
        Explain(Purpose(k), 882, top + 52, 19, White);
        Explain("Для работы", 882, top + 85, 18, Amber);
        Explain(Requirements[k], 882, top + 111, 20, White);
        Explain(known ? $"Постройка   {info.Size}×{info.Size}   {info.Life} HP" :
            $"T · Исследовать после «{All[Technology.Tree[k].Parent].Name}»", 882, top + 153, 19, Muted);
        Prices(costs, 882, top + 193);
    }
    void Prices(int[] costs, int x, int y)
    {
        for (int r = 0; r < Names.Length; r++)
            if (costs[r] > 0)
            {
                Sprite("ore" + r, new(x + 15, y + 12), 29);
                Text($"{Names[r]}   {game.Stock[r]} / {costs[r]}", x + 44, y, 25, game.Stock[r] < costs[r] ? Danger : White);
                y += 35;
            }
    }
    void Hover()
    {
        var b = game.At(cursor);
        int ore = Symbols.IndexOf(game.Tile(cursor));
        string line = source != null ? "Отпустите ПКМ на узле или свободной клетке для опоры (3 меди)" :
            tool != null ? $"{All[tool.Value].Name}   {Arrows[Facing(cursor)]}   Колесо · поворот     Ctrl + колесо · выбор" :
            b != null ? $"{b.Info.Name}   {b.Hp:0}/{b.Info.Life} HP   ЛКМ · управление" :
            ore >= 0 ? $"{Names[ore]}   ЛКМ · добыча   Shift + ЛКМ · огонь" : "ЛКМ · огонь    1–4 · категории";
        if (source == null && tool == null && b is { Source: true }) line += "    ПКМ · провод";
        if (source == null && tool == null && b != null && b != game.Core)
            line += "    R · снос";
        if (b is Turret t)
            line += $"    Сырьё {t.Ammo.Count}   Топливо {t.Fuel.Count}";
        int y = NotesVisible ? 862 : game.Lesson >= 0 || showing ? 972 : 1028;
        if (tool != null || source != null || b != null || ore >= 0) Caption(line, y, White);
        if (b == null) return;
        string needs = "Для работы · " + Requirements[b.Kind];
        float width = LineWidth(needs, 20) + 38;
        Box(960 - width / 2, y - 43, width, 39);
        Explain(needs, 979 - width / 2, y - 37, 20, Amber);
        if (b.Warning != "") Caption(b.Warning, y - 86, Danger);
    }
    void Inspector(Building b)
    {
        AtPanel("Inspector", 1440, 82);
        Text(b.Info.Name, 1462, 103, 30, Teal);
        if (Button("×", 1834, 94, 50))
        {
            selected = null;
            return;
        }
        Text($"{b.Hp:0} / {b.Info.Life} HP     {b.Demand * b.Efficiency:0.#} Вт", 1462, 150, 24, Muted);
        if (b is RepairStation station)
        {
            Text($"Радиус {b.Info.Range} кл.   ·   До {b.Info.Watts} Вт", 1462, 204);
            Text($"Скорость   {station.Speed:0.#} / {RepairStation.Rate} HP/с", 1462, 248);
            if (station.Target is { } target)
            {
                Text(station.Efficiency > 0 ? "Ремонт" : "Нет питания", 1462, 318, 26,
                    station.Efficiency > 0 ? Teal : Danger);
                Text(target.Info.Name, 1462, 366);
                Text($"{target.Hp:0} / {target.Info.Life} HP", 1462, 410, 24, Muted);
                Meter(new(1462, 454), 420, target.Hp / target.Info.Life, Teal);
            }
            else Text("Нет повреждений в радиусе", 1462, 318, 24, Muted);
            return;
        }
        if (b.Source)
            Text("Удерживайте ПКМ · провод до 10 клеток", 1462, 198, 20, Teal);
        if (b.Kind == Pole || b.Kind == Hub)
        {
            var grid = game.Networks.FirstOrDefault(g => g.Nodes.Contains(b));
            if (grid == null)
                return;
            Text($"Линии {game.Wires.Count(w => w.Has(b))}/8   {grid.Demand:0} / {grid.Output:0} Вт", 1462, 254);
            Text($"Заряд  {grid.Charge:0} / {grid.Max:0} Дж", 1462, 294);
            if (Math.Abs(grid.Change) > .001)
                Text($"До предела {Math.Abs((grid.Change > 0 ? grid.Max - grid.Charge : grid.Charge) / grid.Change):0} с", 1462, 329, 24);
            Text("Нажмите, чтобы поднять приоритет", 1462, 376, 23, Muted);
            string[] groups = ["Оборона и ремонт", "Добыча", "Плавка"];
            for (int i = 0; i < 3; i++)
            {
                int g = game.Priority[i];
                if (Button($"{i + 1}   {groups[g]}    {grid.Fractions[g]:P0}", 1462, 419 + i * 60, 420))
                    game.Priority = [g, .. game.Priority.Where(x => x != g)];
            }
        }
        else if (b is Turret t)
        {
            Text("Сырьё   " + string.Join(", ", t.Accepts.Select(r => Names[r])), 1462, 257, 24);
            Text($"В запасе  {t.Ammo.Count}    Топливо  {t.Fuel.Count}", 1462, 297, 24);
            if (Button("Приоритет · " + (b.Select < 0 ? "по очереди" : Names[b.Select]), 1462, 352, 420))
            {
                int i = Array.IndexOf(t.Accepts, b.Select) + 1;
                b.Select = i == t.Accepts.Length ? -1 : t.Accepts[i];
            }
            if (t.FuelLimit > 0 && Button("Топливо · " + (t.FuelPriority < 0 ? "по очереди" : Names[t.FuelPriority]), 1462, 412, 420))
                t.FuelPriority = t.FuelPriority switch
                {
                    -1 => Coal,
                    Coal => Sulfur,
                    _ => -1
                };
        }
        else if (b.Kind == Selector)
        {
            for (int i = 0; i < Names.Length; i++)
                if (Button(Names[i], 1458 + 214 * (i % 2), 205 + 68 * (i / 2), 207, 58, b.Select == i))
                    b.Select = i;
            Text("Выбранный ресурс идёт прямо,", 1462, 502, 23);
            Text("остальные — по бокам по очереди.", 1462, 538, 22);
        }
        else if (b.Kind == Bridge)
        {
            Text("Два конца с одинаковой стрелкой", 1462, 220, 22);
            Text("на одной линии в 2–6 клетках.", 1462, 258, 23);
            Text("Ленты под пролётом независимы.", 1462, 296, 22);
            for (int i = 0; i < 4; i++)
                if (Button(Arrows[i], 1462 + 103 * i, 350, 92, 64, b.Dir == i))
                    b.Dir = i;
        }
        else if (b is Conveyor)
        {
            for (int i = 0; i < 4; i++)
                if (Button(Arrows[i], 1462 + 103 * i, 235, 92, 64, b.Dir == i))
                    b.Dir = i;
        }
        else if (b is Drill d)
        {
            int y = 274;
            foreach (var flow in d.Streams)
            {
                Text($"{Names[flow.Resource]}  {flow.Rate * b.Efficiency * 60:0.#} / мин", 1462, y);
                y += 43;
            }
            if (b.Kind < Drill3)
            {
                var upgrade = new Plan(b.Kind + 1, b.Pos, 0, b, null);
                Prices(upgrade.Cost, 1462, 437);
                bool known = game.Known(upgrade.Kind);
                if (Button(known ? "Улучшить на месте" : "Исследовать " + All[upgrade.Kind].Name, 1462, 374, 420))
                {
                    if (known) game.Order(upgrade.Kind, b.Pos);
                    else OpenResearch(upgrade.Kind);
                }
            }
        }
        else
        {
            int y = 270;
            for (int i = 0; i < b.Bin.Length; i++)
                if (b.Bin[i] > 0)
                {
                    Text($"{Names[i]}  {b.Bin[i]}", 1462, y);
                    y += 38;
                }
        }
    }
    bool LayoutButton(string path, float left, float top, bool active = false)
    {
        var button = GetNode<Button>("BattleLayout/" + path);
        return Button(button.Text, left + button.Position.X, top + button.Position.Y, button.Size.X, button.Size.Y, active);
    }

    void ResultDialog()
    {
        Origin(Godot.Vector2.Zero);
        interactive = true;
        DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(3, 10, 20, 176));
        AtPanel("Dialog", 572, 212);
        string title = game.Lost ? "Ядро разрушено" : "Победа";
        Text(title, 626, 262, 50, game.Lost ? Danger : Teal);
        Text($"Время  {Time(game.Clock / Session.Rate)}     Волна  {game.WaveIndex}/{game.Waves.Length}", 626, 364, 32);
        Text($"Уничтожено  {game.Kills}     Ядро  {game.CoreHealth:P0}", 626, 416, 32);
        if (game.Won && Button("T   Исследования", 626, 462, 668, 54)) OpenResearch();
        if (Button("Начать заново", 626, 532, 668, 72))
            Go("Sector");
        if (Button("К выбору уровня", 626, 626, 668, 72))
            Go("LevelSelect", 0);
        if (Button("В главное меню", 626, 720, 668, 72))
            Go("Main");
    }
}

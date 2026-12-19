using Godot;
using CryoSector.Logic;
using Vector2 = System.Numerics.Vector2;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;

public partial class Sector
{
    static readonly Kind[][] Groups = [
        [Belt,Fast,Cross,Split,Router,Filter,Sorter,Unloader],
        [Cannon,Scatter,Rapid,Flame,Laser,Mortar,Missile,CopperWall,IronWall,BronzeWall],
        [Kind.Buffer,Small,Medium,Large],[Drill1,Drill2,Drill3,Furnace],
        [Pole,Solar,Burner,Wind,Geo,Battery,Bank]];
    static readonly string[] Tasks = ["Пролетите 5 клеток (WASD) и нажмите Alt","4 · Поставьте бур I на медь рядом с ядром",
        "1 · Проведите конвейер от бура к ядру","2 · Установите базовую турель",
        "Подайте 10 меди на турель по ленте","Заполните ещё одну базовую турель"];
    static readonly string[] Arrows = ["→", "↓", "←", "↑"];
    bool interactive;
    static string Time(int s) => $"{s / 60:00}:{s % 60:00}";
    bool Button(string label, float x, float y, float w, float h = 44, bool active = false)
    {
        bool over = interactive && Over(x, y, w, h);
        Box(new(x, y, w, h), active || over ? Rgb(24, 84, 93, 255) : Rgb(22, 44, 62, 255));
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
            Text("ЛКМ  Установить ядро     ·     Красная зона закрыта     ·     Esc  Меню", 740, 23, 26);
            AtPanel("Brief", 44, 130);
            PanelTitle("Brief", 44, 130, 34);
            Text("Удержите ядро 10 волн.", 74, 215);
            Text("Бирюзовые кольца отмечают", 74, 266, 25, Muted);
            Text("три площадки рядом с рудой.", 74, 297, 25, Muted);
            Text("Выберите свободные 3×3", 74, 352);
            Text("на льду рядом с медью.", 74, 384);
            Sprite("Hub", new(130, 498), 104);
            Sprite("vein0", new(288, 498), 86);
            Text("Ядро", 102, 558);
            Text("Медь", 260, 558);
            AtPanel("Legend", 1485, 130);
            PanelTitle("Legend", 1485, 130, 29);
            for (int r = 0; r < 8; r++)
            {
                Sprite(r == 7 ? "rift" : "vein" + r, new(1542, 234 + r * 60), 46);
                Text(r == 7 ? "Разлом" : Names[r], 1590, 223 + r * 60);
            }
            return;
        }
        Status();
        Resources();
        Minimap();
        if (game.Lesson >= 0) Training();
        AtPanel("Footer", 0, 0);
        if (LayoutButton("Footer/Follow", 0, 0))
        {
            follow = true;
            returnTime = .3f;
            game.Returned = true;
        }
        if (LayoutButton("Footer/Build", 0, 0)) game.Resume();
        if (selected != null) Inspector(selected);
        Palette();
        Origin(Godot.Vector2.Zero);
        if (!blocked && !Overlay) Hover();
        if (game.Ticks < game.NoticeUntil)
            Caption(game.Notice, 102, Amber);
        if (paused) Caption("ПАУЗА   ·   Можно ставить чертежи", 146, Amber);
    }

    void Caption(string line, int y, Color color)
    {
        float width = Measure(line, 22).X + 32;
        Box(960 - width / 2, y, width, 38);
        Text(line, 976 - width / 2, y + 11, 22, color);
    }

    void Description(Kind k)
    {
        var info = All[k];
        Origin(Godot.Vector2.Zero);
        Box(945, 669, 493, 165 + 35 * info.Cost.Count(c => c > 0));
        Text(info.Name, 965, 689, 30, Teal);
        string desc = k switch
        {
            Belt or Fast => k == Fast ? "12 клеток/с · Shift вся линия" : "8 клеток/с · колесо поворачивает",
            Cross => "Два независимых прямых потока",
            Split => "Прямо и направо по долям",
            Router => "По очереди на свободные ленты",
            Filter => "По списку прямо или направо",
            Sorter => "Три выхода по типу груза",
            Unloader => "Со склада на ленту по стрелке",
            >= Cannon and <= Missile => $"Огонь до {info.Range} кл. · нужны припасы",
            >= CopperWall and <= BronzeWall => "Задерживает противников",
            Kind.Buffer => "Один ресурс · автовыгрузка",
            >= Small and <= Large => "Увеличивает запас базы",
            >= Drill1 and <= Drill3 => "Ставится на руду · выход на ленту",
            Furnace => "Медь + олово → бронза",
            Pole => "Связь 10 кл. · авто 4 кл. · 8 мест",
            Geo => "180 Вт · только на разломе",
            Solar => "До 20 Вт · зависит от погоды",
            Wind => "До 80 Вт · зависит от ветра",
            Burner => "До 100 Вт · подайте уголь",
            _ => "Запасает избыток энергии"
        };
        Text(desc, 965, 735, 24);
        Text($"{info.Size}×{info.Size}    {info.Life} HP    {info.Watts} Вт", 965, 773, 23, Muted);
        Prices(k == Belt && steel && game.Stock[Iron] > 0 ? Price(0, 1) : info.Cost, 965, 816);
    }
    void Prices(int[] costs, int x, int y)
    {
        for (int r = 0; r < 8; r++)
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
        string line = source != null ? "ЛЭП · выберите узел или лёд для опоры (3 меди)" :
            tool != null ? $"{All[tool.Value].Name}   {Arrows[Facing(cursor)]}   Колесо · поворот     Ctrl + колесо · выбор" :
            b != null ? $"{b.Info.Name}   {b.Hp:0}/{b.Info.Life} HP   ЛКМ · управление" :
            ore >= 0 ? $"{Names[ore]}   ЛКМ · добывать роботом" : "1-5  строительство    ЛКМ по руде · добывать";
        if (b is Turret t)
            line += $"    Сырьё {t.Ammo.Count}   Топливо {t.Fuel.Count}";
        if (tool != null || source != null || b != null || ore >= 0)
            Caption(line, game.Lesson >= 0 ? 934 : 1028, White);
        if (b != null && b.Warning != "")
            Caption(b.Warning, game.Lesson >= 0 ? 890 : 984, Danger);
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
        Text($"{b.Hp:0} / {b.Info.Life} HP     {b.Info.Watts} Вт", 1462, 150, 24, Muted);
        if (b.Source && Button("Протянуть провод  ·  до 10 клеток", 1462, 190, 420))
        {
            source = b;
            selected = null;
            tool = null;
        }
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
            string[] groups = ["Оборона", "Добыча", "Плавка"];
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
        else if (b.Kind is Filter or Sorter or Kind.Buffer or Unloader)
        {
            bool filter = b.Kind == Filter, sort = b.Kind == Sorter;
            string[] routes = ["прямо", "вправо", "—", "влево"];
            for (int i = 0; i < 8; i++)
            {
                string value = sort ? b.Routes[i] < 0 ? "-" : routes[b.Routes[i]] : "";
                if (Button(Names[i] + " " + value, 1458 + 214 * (i % 2), 205 + 68 * (i / 2), 207, 58, filter ? b.Routes[i] >= 0 : !sort && b.Select == i))
                {
                    if (sort)
                        b.Routes[i] = b.Routes[i] switch
                        {
                            -1 => 0,
                            0 => 1,
                            1 => 3,
                            _ => -1
                        };
                    else if (filter)
                        b.Routes[i] = b.Routes[i] < 0 ? 0 : -1;
                    else
                        b.Select = i;
                }
            }
            if (filter && Button(b.Invert ? "Выбранные направо" : "Выбранные прямо", 1462, 500, 420))
                b.Invert = !b.Invert;
            if (sort && Button("Остальные · " + (b.Select < 0 ? "стоп" : routes[b.Select]), 1462, 500, 420))
                b.Select = b.Select switch
                {
                    -1 => 0,
                    0 => 1,
                    1 => 3,
                    _ => -1
                };
            if (b.Kind == Kind.Buffer && Button("Автовыбор", 1462, 500, 420, 44, b.Select < 0))
                b.Select = -1;
        }
        else if (b.Kind == Split)
        {
            Text($"Прямо {b.Share}%   Вправо {100 - b.Share}%", 1462, 229);
            if (Button("- 5%", 1462, 288, 200))
                b.Share = Math.Max(0, b.Share - 5);
            if (Button("+ 5%", 1675, 288, 200))
                b.Share = Math.Min(100, b.Share + 5);
            if (Button("Поровну", 1462, 354, 420))
                b.Share = 50;
            if (Button("Приоритет прямо", 1462, 412, 420))
                b.Share = 100;
            if (Button("Приоритет вправо", 1462, 470, 420))
                b.Share = 0;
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
                var upgrade = new Plan(b.Kind + 1, b.Pos, 0, false, b, null);
                Prices(game.Cost(upgrade), 1462, 437);
                if (Button("Улучшить на месте", 1462, 374, 420))
                    game.Order(upgrade.Kind, b.Pos);
            }
        }
        else
        {
            int y = 270;
            for (int i = 0; i < 8; i++)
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

    void Dialog()
    {
        Origin(Godot.Vector2.Zero);
        interactive = true;
        DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(3, 10, 20, 176));
        AtPanel("Dialog", 572, 212);
        string title = game.Lost ? "Ядро разрушено" : game.Won ? "Победа" : settings ? "Настройки" : confirm ? "Ремонт" : "Пауза";
        Text(title, 626, 262, 50, game.Lost ? Danger : Teal);
        if (game.Lost || game.Won)
        {
            Text($"Время  {Time(game.Clock / Session.Rate)}     Волна  {game.WaveIndex}/10", 626, 364, 32);
            Text($"Уничтожено  {game.Kills}     Ядро  {Math.Max(0, game.Core!.Hp / 2000):P0}", 626, 416, 32);
            if (Button("Начать заново", 626, 532, 668, 72))
                Go("Sector");
            if (Button("К выбору уровня", 626, 626, 668, 72))
                Go("LevelSelect", 0);
            if (Button("В главное меню", 626, 720, 668, 72))
                Go("Main");
        }
        else if (settings)
        {
            SettingsRows(new(625, 348, 655, 320));
            if (Button("Назад", 625, 732, 660, 68))
            { EndSettings(); settings = false; }
        }
        else if (confirm)
        {
            var cost = Session.RepairPrice(repair);
            Text($"Построек {repair.Count}    Время {repair.Sum(b => b.Info.Life - b.Hp) / 50:0.0} с", 626, 340);
            Prices(cost, 626, 399);
            if (Button("Подтвердить", 626, 730, 310, 68))
            {
                if (game.Repair(repair))
                {
                    repair.Clear();
                    confirm = false;
                }
                else
                    game.Tell("Недостаточно ресурсов или занят робот");
            }
            if (Button("Отмена", 966, 730, 310, 68))
            {
                repair.Clear();
                confirm = false;
            }
            if (!game.CanPay(cost))
                Text("Не хватает материалов", 626, 658, 25, Danger);
            else if (game.RepairBusy)
                Text("Дождитесь конца текущего ремонта", 626, 658, 25, Amber);
        }
        else
        {
            if (LayoutButton("Dialog/Resume", 572, 212))
                menu = false;
            if (LayoutButton("Dialog/Restart", 572, 212))
                Go("Sector");
            if (LayoutButton("Dialog/Settings", 572, 212))
                settings = true;
            if (LayoutButton("Dialog/Exit", 572, 212))
                Go("Main");
        }
    }
}

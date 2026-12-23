using Godot;
using CryoSector.Logic;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;
using V = System.Numerics.Vector2;

public partial class Sector
{
    bool reading;
    Topic? pinned;
    bool showing => pinned != null;
    int chapter, page, lastLesson = -2;
    ulong hintUntil;
    Topic CurrentTopic => Manual[chapter].Pages[page];
    static readonly Rect2 LandingHelp = new(44, 640, 390, 68);
    static readonly int[] Practice = [1, 8, 9, 24, 24, 24];

    void OpenGuide()
    {
        if (pinned != null)
        {
            chapter = Array.FindIndex(Manual, c => c.Pages.Contains(pinned));
            page = Array.IndexOf(Manual[chapter].Pages, pinned);
        }
        else if (game.Lesson >= 0)
        {
            int index = Practice[game.Lesson];
            chapter = index / 4;
            page = index % 4;
        }
        reading = true;
        painting = firing = false;
        source = null;
        selectionStart = null;
        pendingAim = null;
    }

    void Browse(int delta)
    {
        page += delta;
        if (page >= Manual[chapter].Pages.Length)
        {
            chapter = (chapter + 1) % Manual.Length;
            page = 0;
        }
        if (page < 0)
        {
            chapter = (chapter + Manual.Length - 1) % Manual.Length;
            page = Manual[chapter].Pages.Length - 1;
        }
    }

    void GuideInput()
    {
        if (Hit(Key.Escape) || Hit(Key.F1)) reading = false;
        else if (Hit(Key.Left)) Browse(-1);
        else if (Hit(Key.Right) || Hit(Key.Enter)) Browse(1);
        else if (Hit(Key.Up) || Hit(Key.Down))
        {
            chapter = (chapter + Manual.Length + (Hit(Key.Up) ? -1 : 1)) % Manual.Length;
            page = 0;
        }
    }

    void Explain(string line, float x, float y, int size, Color color)
        => DrawLineText(line, x, y + size, size, color);

    static IEnumerable<string> Wrap(string text, int columns)
    {
        while (text.Length > columns)
        {
            int split = text.LastIndexOf(' ', columns);
            if (split <= 0) split = columns;
            yield return text[..split];
            text = text[split..].TrimStart();
        }
        yield return text;
    }

    bool GuideButton(string label, float x, float y, float width, float height, bool active = false)
    {
        bool pressed = Button("", x, y, width, height, active);
        int size = Math.Min(26, (int)((width - 20) / (.61f * label.Length)));
        Explain(label, x + (width - LineWidth(label, size)) / 2,
            y + (height - size) / 2 - 4, size, active ? Teal : White);
        return pressed;
    }

    void GuideWindow()
    {
        interactive = !Busy;
        DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(3, 9, 21, 236));
        // 75% of the 1920 × 1080 canvas. Text and hit boxes share the same coordinates.
        Box(240, 135, 1440, 810);
        Explain("Бортовой справочник", 272, 158, 35, White);
        Explain("Время остановлено", 805, 170, 22, Teal);
        if (GuideButton("Закрыть   Esc", 1396, 158, 250, 54)) { reading = false; return; }
        for (int i = 0; i < Manual.Length; i++)
        {
            int y = 232 + i * 60;
            if (Button("", 272, y, 354, 54, i == chapter)) { chapter = i; page = 0; }
            Explain($"{i + 1:00}  {Manual[i].Title}", 288, y + 10, 22, i == chapter ? Teal : White);
        }
        var section = Manual[chapter];
        for (int i = 0; i < section.Pages.Length; i++)
            if (GuideButton($"Урок {i + 1}", 656 + i * 250, 232, 240, 54, page == i)) page = i;
        Topic lesson = CurrentTopic;
        Explain(lesson.Title, 662, 312, 34, White);
        if (lesson.Target is Kind kind) Sprite(kind.ToString(), new(1590, 332), 70);
        void Block(string label, string text, int y, Color accent)
        {
            Fill(new(662, y), new(5, 116), accent);
            Explain(label, 687, y - 4, 21, accent);
            foreach (string line in Wrap(text, 62))
            {
                Explain(line, 687, y + 22, 24, White);
                y += 30;
            }
        }
        Block("ДЕЙСТВИЕ", lesson.Action, 386, Amber);
        Block("КАК ЭТО РАБОТАЕТ", lesson.Detail, 530, Teal);
        Block("ПРОВЕРКА", lesson.Check, 674, Teal);
        Explain("↑ ↓  Раздел    ← →  Урок", 280, 866, 21, Muted);
        if (GuideButton("Назад", 656, 850, 208, 60)) Browse(-1);
        if (GuideButton("Далее   Enter", 878, 850, 276, 60)) Browse(1);
        if (GuideButton(Landing ? "Вернуться к высадке" : "Показать в игре", 1168, 850, 478, 60, true))
        {
            reading = false;
            pinned = Landing ? null : CurrentTopic;
        }
    }

    // Bright corner brackets leave the icon and its normal selection outline visible.
    void PointAt(Rect2 target)
    {
        float pulse = .5f + .5f * Mathf.Sin(Godot.Time.GetTicksMsec() % 1600 * Mathf.Tau / 1600);
        var box = target.Grow(2 + 3 * pulse);
        var tint = Amber.Lerp(Colors.White, .42f * pulse);
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        {
            var p = box.GetCenter() + box.Size * new Godot.Vector2(x, y) / 2;
            var a = p - new Godot.Vector2(14 * x, 0);
            var b = p - new Godot.Vector2(0, 14 * y);
            DrawLine(a, p, Panel, 9);
            DrawLine(b, p, Panel, 9);
            DrawLine(a, p, tint, 5);
            DrawLine(b, p, tint, 5);
        }
    }

    void PointToButton(Rect2 rect)
    {
        PointAt(rect);
        float offset = 15 + 5 * Mathf.Sin(Godot.Time.GetTicksMsec() % 1600 * Mathf.Tau / 1600);
        var tip = new Godot.Vector2(rect.GetCenter().X, rect.Position.Y - offset);
        var wing = new Godot.Vector2(14, -12);
        var other = new Godot.Vector2(-14, -12);
        DrawPolyline([tip + wing, tip, tip + other], Panel, 12);
        DrawPolyline([tip + wing, tip, tip + other], Amber, 6);
    }

    Plan? CopperOrder() => game.Plans.FirstOrDefault(p => p.Kind is >= Drill1 and <= Drill3 &&
        p.Pos.Area(2).Any(c => game.Tile(c) == Symbols[Copper]));

    Cell? suggestedDrill;
    ulong nextSearch;
    void SuggestDrill()
    {
        if (suggestedDrill is not Cell pos || !game.Valid(Drill1, pos))
        {
            ulong now = Godot.Time.GetTicksMsec();
            if (suggestedDrill == null && now < nextSearch) return;
            nextSearch = now + 500;
            var core = game.Core!;
            suggestedDrill = null;
            float best = float.NegativeInfinity;
            foreach (var cell in new Cell(core.Pos.X - 10, core.Pos.Y - 10).Area(22))
            {
                float distance = V.Distance(core.Center, cell.Center + new V(.5f));
                if (distance > Session.WireRange || !game.Valid(Drill1, cell)) continue;
                int copper = cell.Area(2).Count(p => game.Tile(p) == Symbols[Copper]);
                if (copper == 0 || cell.Area(2).Any(p => game.Tile(p) != '.' && game.Tile(p) != Symbols[Copper])) continue;
                float score = copper * 12 - distance + (distance <= 4 ? 60 : 0);
                if (score > best) { best = score; suggestedDrill = cell; }
            }
        }
        if (suggestedDrill is Cell site)
        {
            var corner = G(ScreenAt(new V(site.X, site.Y)));
            PointAt(new(corner, Godot.Vector2.One * pixelsPerCell * 2));
            var click = corner + Godot.Vector2.One * (pixelsPerCell * .5f);
            DrawCircle(click, 8, Panel);
            DrawCircle(click, 5, Amber);
        }
    }

    void MarkBuilding(Building b)
    {
        var center = G(ScreenAt(b.Center));
        var size = Godot.Vector2.One * b.Info.Size * pixelsPerCell;
        var safe = new Rect2(64, 204, 1490, 650);
        if (!new Rect2(0, 0, 1920, 1080).HasPoint(center))
        {
            var edge = center.Clamp(safe.Position, safe.End);
            var dir = (center - edge).Normalized();
            DrawLine(edge - dir * 44, edge, Amber, 6);
            DrawLine(edge - dir.Rotated(.65f) * 18, edge, Amber, 6);
            DrawLine(edge - dir.Rotated(-.65f) * 18, edge, Amber, 6);
        }
        else PointAt(new(center - size / 2, size));
    }

    string Locate(Kind kind, string placement)
    {
        if (kind == Hub) { MarkBuilding(game.Core!); return placement; }
        if (kind == Drill1 && CopperOrder() is Plan order)
        {
            var corner = G(ScreenAt(new V(order.Pos.X, order.Pos.Y)));
            PointAt(new(corner, Godot.Vector2.One * pixelsPerCell * 2));
            return game.Funded(order) ? "Отпустите WASD · бур заказан" : "Чертёж ждёт материалов";
        }
        if (!game.Known(kind))
        {
            PointToButton(Area("Research"));
            return $"T · Найдите «{All[kind].Name}»";
        }
        int group = Array.FindIndex(Groups, g => g.Contains(kind));
        var panel = Area("Palette");
        if (category != group)
        {
            var button = GetNode<Button>($"BattleLayout/Palette/Category{group + 1}");
            PointToButton(new(panel.Position + button.Position, button.Size));
            return $"{group + 1} · {button.Text} · {All[kind].Name}";
        }
        var slot = ItemRect(group, Array.IndexOf(Groups[group], kind));
        slot.Position += panel.Position;
        if (tool != kind)
        {
            PointToButton(slot);
            return $"ЛКМ · {All[kind].Name}";
        }
        if (kind == Drill1)
        {
            SuggestDrill();
            return suggestedDrill == null ? placement : "ЛКМ · жёлтая точка на меди";
        }
        PointAt(slot);
        return placement;
    }

    string PracticeHint()
    {
        if (paused)
        {
            PointAt(new(Area("Status").Position + PauseKey.Position, PauseKey.Size));
            return "Пробел · продолжить работу";
        }
        if (game.Lesson == 0) return $"WASD · полёт {Math.Min(5, game.Distance):0.0} / 5 клеток";
        var drill = game.Buildings.OfType<Drill>().Where(d => d.Streams.Any(s => s.Resource == Copper))
            .MaxBy(d => d.Efficiency);
        if (drill == null) return Locate(Drill1, "ЛКМ · бур 2×2 на меди");
        if (drill.Efficiency <= 0)
        {
            MarkBuilding(game.Core!);
            MarkBuilding(drill);
            return V.Distance(game.Core!.Center, drill.Center) > Session.WireRange
                ? "ПКМ · через опору каждые 10 кл." : "ПКМ · провод от ядра к буру";
        }
        if (game.Lesson == 2)
        {
            MarkBuilding(drill);
            MarkBuilding(game.Core!);
            return Locate(Belt, "ЛКМ · от бура к ядру");
        }
        int needed = game.Lesson == 5 ? 2 : 1;
        var guns = game.Buildings.OfType<Turret>().Where(t => t.Kind == Cannon).ToArray();
        if (guns.Length < needed)
        {
            MarkBuilding(drill);
            return Locate(Cannon, $"ЛКМ · турель {needed} у бура");
        }
        var gun = guns.OrderBy(t => t.Ammo.Contains(Iron)).ThenByDescending(t => t.Ammo.Count).ElementAt(needed - 1);
        MarkBuilding(drill);
        MarkBuilding(gun);
        if (gun.Ammo.Contains(Iron)) return "Железо! R · замените турель";
        int amount = gun.Ammo.Count;
        if (amount > 0) return $"Турель {needed} · медь {amount}/10";
        return Locate(Belt, $"ЛКМ · от бура к турели {needed}");
    }

    static readonly Rect2 PauseKey = new(232, 10, 82, 40);
    string Demonstrate(Topic lesson)
    {
        var kind = lesson.Target;
        switch (lesson.Help)
        {
            case Hint.Weather: PointAt(Area("Status")); return "Прогноз под волной";
            case Hint.Land: MarkBuilding(game.Core!); return "Ядро · площадка 3×3";
            case Hint.Fly: PointAt(Area("Minimap")); return "WASD · полёт   +/− · масштаб";
            case Hint.Mine:
            case Hint.Inspect:
            case Hint.Fire:
                if (tool != null) return "ПКМ · снимите инструмент";
                if (lesson.Help == Hint.Fire) return "Shift + ЛКМ · огонь";
                if (lesson.Help == Hint.Mine) return "ЛКМ · выберите руду";
                return "ЛКМ · осмотрите здание";
            case Hint.Plan:
                if (tool == null) return Locate(Drill1, "ЛКМ · чертёж на руде");
                return "ЛКМ · тяните ряд чертежей";
            case Hint.Remove: return "Зажмите R · выделите область";
            case Hint.Storage: PointAt(Area("Header")); return "Наведите на запас руды";
            case Hint.Wire: MarkBuilding(game.Core!); return "ПКМ · тяните провод от ядра";
            case Hint.Minimap: PointAt(Area("Minimap")); return "Красные точки · враги";
            case Hint.Waves: PointAt(Area("Status")); return "Отсчёт после обучения";
            case Hint.Pause:
                PointAt(new(Area("Status").Position + PauseKey.Position, PauseKey.Size));
                return "Пробел · пауза и пуск";
            case Hint.Menu:
                var menu = GetNode<Button>("BattleLayout/Status/Menu");
                PointAt(new(Area("Status").Position + menu.Position, menu.Size));
                return "Esc · меню и настройки";
        }
        if (kind is not Kind target) return lesson.Title;
        if (lesson.Help == Hint.Research || !game.Known(target))
        {
            PointToButton(Area("Research"));
            return $"T · {All[target].Name}";
        }
        if (lesson.Help == Hint.Build)
        {
            if (target == Drill1 && game.Buildings.OfType<Drill>().FirstOrDefault(d =>
                d.Streams.Any(s => s.Resource == Copper)) is Drill built)
            {
                MarkBuilding(built);
                return built.Efficiency > 0 ? "Бур работает · Готово" : "ПКМ · подведите питание";
            }
            return Locate(target, $"ЛКМ · {All[target].Name}");
        }
        var inspect = lesson.Help == Hint.Upgrade ? Drill1 : target;
        bool Matches(Building b) => lesson.Help == Hint.Ammo ? b is Turret : b.Kind == inspect;
        if (selected == null || !Matches(selected))
        {
            var building = game.Buildings.FirstOrDefault(Matches);
            if (building == null) return Locate(inspect, "ЛКМ · установите здание");
            MarkBuilding(building);
            return tool != null ? "ПКМ · снимите инструмент" : $"ЛКМ · {building.Info.Name}";
        }
        Rect2 button = lesson.Help switch
        {
            Hint.Priority => new(1462, 479, 420, 104), Hint.Ammo => new(1462, 352, 420, 44),
            Hint.Upgrade => new(1462, 374, 420, 44), Hint.BridgeDirection => new(1462, 350, 401, 64),
            Hint.Turn => new(1462, 235, 401, 64), _ => new(1458, 205, 422, 262)
        };
        button.Position += Area("Inspector").Position - new Godot.Vector2(1440, 82);
        PointAt(button);
        return "ЛКМ · настройте справа";
    }

    void GuideResearch(Kind preview)
    {
        if (pinned?.Target is not Kind target) return;
        while (Technology.Tree.TryGetValue(target, out var parent) && !game.Known(parent.Parent) &&
               focusTech != target) target = parent.Parent;
        var node = G(NodeCenter(target));
        PointAt(new(node - new Godot.Vector2(36, 36), new(72, 72)));
        if (focusTech != target || preview != target) return;
        if (game.CanResearch(target) || !game.Known(target) &&
            Technology.Tree.TryGetValue(target, out var tech) && !game.Known(tech.Parent))
            PointToButton(new(1458, 890, 396, 68));
        else PointAt(new(1668, 43, 201, 50));
    }

    Rect2 GuideBounds()
    {
        var rect = Area("Training");
        if (game.Lesson < 0 && !showing) rect.Size = new(224, rect.Size.Y);
        if (NotesVisible) rect = rect.GrowSide(Side.Top, 110);
        return rect;
    }

    bool NotesVisible => !showing && game.Lesson >= 0 &&
        (Godot.Time.GetTicksMsec() < hintUntil || Area("Training").HasPoint(GetLocalMousePosition()));

    void CheckGuide()
    {
        foreach (var section in Manual)
        {
            if (section.Pages.Length != 4) throw new InvalidOperationException(section.Title);
            foreach (var topic in section.Pages)
            {
                foreach (string text in new[] { topic.Detail, topic.Action, topic.Check })
                    if (Wrap(text, 62).Count() > 3) throw new InvalidOperationException(topic.Title);
                if (topic.Target is Kind k && k != Hub && !Groups.Any(g => g.Contains(k)))
                    throw new InvalidOperationException(k.ToString());
            }
        }
        foreach (var (a, b) in PracticeNotes)
            if (Math.Max(LineWidth(a, 24), LineWidth(b, 24)) > Area("Training").Size.X - 36)
                throw new InvalidOperationException($"Guide text overflow: {a} / {b}");
        var testPlan = new Plan(Drill1, new(46, 83), 0, null, null);
        game.Plans.Add(testPlan);
        if (CopperOrder() != testPlan) throw new InvalidOperationException("Missing pending drill");
        game.Plans.Remove(testPlan);
        OpenGuide();
        int ticks = game.Ticks;
        UpdateGame(1);
        if (!reading || game.Ticks != ticks || CurrentTopic.Help != Hint.Fly)
            throw new InvalidOperationException("Guide must pause simulation");
        reading = false;
        page = 0;
        for (int i = 0; i < Manual.Length * 4; i++) Browse(1);
        if (chapter != 0 || page != 0 || PracticeNotes.Length != Practice.Length)
            throw new InvalidOperationException("Guide navigation");
        GD.Print("GODOT_GUIDE_OK");
    }

    void Training()
    {
        Origin(Godot.Vector2.Zero);
        if (Landing)
        {
            foreach (var site in Sites) PointAt(new(G(ScreenAt(site.Center)) - new Godot.Vector2(30, 30), new(60, 60)));
            if (GuideButton("F1   Обучение", LandingHelp.Position.X, LandingHelp.Position.Y, LandingHelp.Size.X, LandingHelp.Size.Y, true)) OpenGuide();
            return;
        }
        Rect2 panel = Area("Training");
        if (game.Lesson < 0 && !showing)
        {
            if (GuideButton("F1   Обучение", panel.Position.X, panel.Position.Y, 224, panel.Size.Y)) OpenGuide();
            return;
        }
        if (lastLesson != game.Lesson)
        {
            lastLesson = game.Lesson;
            hintUntil = Godot.Time.GetTicksMsec() + 8500;
        }
        string next = pinned is Topic topic ? Demonstrate(topic) : PracticeHint();
        Origin(panel.Position);
        Box(0, 0, panel.Size.X, panel.Size.Y);
        if (GuideButton("F1", 4, 2, 68, 40, true)) OpenGuide();
        string label = showing ? next : $"{game.Lesson + 1}/6  {next}";
        int labelSize = 23;
        while (labelSize > 1 && LineWidth(label, labelSize) > 468) labelSize--;
        Explain(label, 82, 7, labelSize, Amber);
        if (showing)
        {
            if (GuideButton("Готово", 560, 2, 132, 40)) pinned = null;
        }
        else
        {
            var skip = GetNode<Button>("BattleLayout/Training/Skip");
            if (GuideButton(skip.Text, skip.Position.X, skip.Position.Y, skip.Size.X, skip.Size.Y)) game.Lesson = -1;
        }
        if (NotesVisible)
        {
            Box(0, -110, panel.Size.X, 106);
            Explain(PracticeNotes[lastLesson].Item1, 20, -95, 24, White);
            Explain(PracticeNotes[lastLesson].Item2, 20, -53, 24, Teal);
        }
    }

    static readonly (string, string)[] PracticeNotes =
    [
        ("WASD или стрелки двигают шаттл.", "Волны ждут. F1 открывает все уроки."),
        ("Бур I добывает медь с оранжевых жил.", "В 4 клетках от ядра питание автоматическое."),
        ("Тяните ленту между краями бура и ядра.", "Колесо — поворот. ПКМ снимает инструмент."),
        ("Поставьте базовую турель рядом с буром.", "Оставьте клетку между ними для ленты."),
        ("От бура протяните новую ленту к турели.", "Дождитесь 10 меди. Ядро не выдаёт руду."),
        ("Второй турели тоже нужно 10 меди.", "Когда обе полны, начнётся отсчёт до волны.")
    ];
}

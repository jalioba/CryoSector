using Godot;
using CryoSector.Data;
using CryoSector.Logic;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;
using V = System.Numerics.Vector2;

public partial class Sector
{
    bool researching, saveFailed;
    Kind focusTech = Cross;
    Kind? paletteHint;
    static readonly Color LockedTint = Rgb(132, 152, 169);
    static readonly Color Diagram = Rgb(11, 27, 43);
    // Columns are spaced by branch. Rows and links come from the same rules as purchases.
    static readonly Dictionary<Kind, int> Columns = new()
    {
        [Hub] = 740,
        [Belt] = 250, [Cross] = 152, [Overflow] = 353, [Bridge] = 92,
        [Fast] = 163, [Router] = 235, [Underflow] = 353, [Selector] = 353,
        [Cannon] = 660, [CopperWall] = 814, [IronWall] = 814, [BronzeWall] = 814,
        [Scatter] = 596, [Rapid] = 596, [Flame] = 596, [Laser] = 483, [Mortar] = 704, [Missile] = 704,
        [Drill1] = 978, [Drill2] = 928, [Drill3] = 928, [Furnace] = 1029,
        [Pole] = 1252, [Burner] = 1196, [Solar] = 1140, [Wind] = 1140, [Battery] = 1252,
        [Bank] = 1252, [Mender] = 1364, [Geo] = 1364
    };

    static V NodeCenter(Kind kind)
    {
        int tier = Technology.Tree.TryGetValue(kind, out var t) ? t.Tier : kind == Hub ? -1 : 0;
        return new(Columns[kind], 819 - tier * 150);
    }

    void OpenResearch(Kind? focus = null)
    {
        if (focus.HasValue) focusTech = focus.Value;
        researching = true;
        saveFailed = painting = firing = false;
        pendingAim = null;
        selectionStart = null;
        source = null;
        interactive = false;
    }

    void DrawLock(float x, float y)
    {
        Disc(new(x, y), 11, Diagram);
        Outline(new(x - 4, y - 7, 8, 9), 2, Muted);
        Fill(new(x - 6, y - 1), new(12, 8), Muted);
        Fill(new(x - 1, y + 1), new(2, 4), Diagram);
    }

    void CenterLabel(string text, float x, float y, float size, Color color)
        => Text(text, x - Measure(text, size).X / 2, y, size, color);

    static string ShortName(Kind k) => k switch
    {
        Overflow => "Затвор", Underflow => "Шлюз", Bridge => "Мост", Router => "Маршрутизатор",
        Cannon => "Турель", CopperWall => "Медная", IronWall => "Железная", BronzeWall => "Бронзовая",
        Pole => "ЛЭП", Burner => "Угольный", Wind => "Ветряк", Solar => "Солнечная",
        Bank => "Батарея II", Battery => "Батарея I", Geo => "Геотерм.",
        _ => All[k].Name
    };

    void DrawResearch()
    {
        Origin(Godot.Vector2.Zero);
        interactive = !Busy;
        Fill(V.Zero, new(1920, 1080), Rgb(1, 8, 17, 229));
        Box(new(36, 30, 1848, 76), Diagram);
        Text("Исследования", 64, 50, 44, White);
        Text($"{game.KnownCount} / {All.Count} открыто", 336, 60, 24, Teal);
        Disc(new(684, 69), 6, Teal);
        Text("Открыто", 701, 60, 22, White);
        Disc(new(867, 69), 6, Amber);
        Text("Можно изучить", 884, 60, 22, White);
        DrawLock(1114, 69);
        Text("Закрыто", 1133, 60, 22, Muted);
        Text(game.Won ? "Сектор защищён" : "Пауза", 1470, 59, 23, Muted);
        if (Button("Закрыть   Esc", 1668, 43, 201, 50)) { researching = false; return; }

        Box(new(36, 118, 1380, 930), Diagram);
        for (int x = 56; x < 1416; x += 30)
            for (int y = 185; y < 1048; y += 30)
                Fill(new(x, y), new(2, 2), Rgb(23, 47, 63));
        void Branch(string title, int left, int right)
        {
            Fill(new(left, 119), new(right - left, 46), Rgb(18, 44, 61));
            CenterLabel(title, (left + right) / 2, 134, 23, Muted);
            if (left > 37) Line(new(left, 119), new(left, 884), 1, Rgb(41, 65, 80));
        }
        Branch("ЛОГИСТИКА", 37, 425);
        Branch("ОБОРОНА", 425, 870);
        Branch("ДОБЫЧА", 870, 1085);
        Branch("ЭНЕРГИЯ", 1085, 1415);

        Kind? hovered = null;
        foreach (var k in Columns.Keys)
        {
            var p = NodeCenter(k);
            if (Over(p.X - 46, p.Y - 42, 92, 106)) hovered = k;
        }
        if (Click && hovered is Kind pick)
        {
            focusTech = pick;
            saveFailed = false;
            Play("click");
        }
        Kind preview = hovered ?? focusTech;
        foreach (var k in Columns.Keys)
            if (k != Hub && k != preview) Link(k, false);
        if (preview != Hub) Link(preview, true);
        foreach (var k in Columns.Keys) DrawNode(k, k == preview);
        ResearchDetails(preview);
    }

    void Link(Kind child, bool highlight)
    {
        Kind parent = Technology.Tree.TryGetValue(child, out var tech) ? tech.Parent : Hub;
        var a = NodeCenter(parent);
        var b = NodeCenter(child);
        Color color = highlight ? Amber : game.Known(child) ? Teal : Rgb(58, 86, 103);
        float width = highlight ? 4 : 2;
        float turn = a.Y - 62;
        float channel = child switch { Geo => 1308, Selector => 411, _ => b.X };
        var elbow = new V(channel, turn);
        Line(a, new(a.X, turn), width, color);
        Line(new(a.X, turn), elbow, width, color);
        // Route long connections around intervening nodes.
        if (child is Geo or Selector)
        {
            Line(new(channel, turn), new(channel, b.Y + 81), width, color);
            Line(new(channel, b.Y + 81), new(b.X, b.Y + 81), width, color);
            elbow = new(b.X, b.Y + 81);
        }
        Line(elbow, new(b.X, b.Y + 65), width, color);
        Disc(new(b.X, b.Y + 65), 3, color);
    }

    void DrawNode(Kind k, bool highlight)
    {
        var p = NodeCenter(k);
        bool known = game.Known(k), ready = game.CanResearch(k);
        Color accent = known ? Teal : ready ? Amber : Muted;
        Rect2 tile = new(p.X - 36, p.Y - 36, 72, 72);
        Box(tile, known ? Rgb(12, 64, 73) : ready ? Rgb(61, 48, 32) : Rgb(22, 41, 58));
        Outline(tile, 2, known || ready ? accent : Rgb(55, 77, 97));
        if (highlight) Outline(tile.Grow(5), 2, White);
        Sprite(k.ToString(), p, 53, tint: known || ready ? White : LockedTint);
        if (!known && !ready) DrawLock(p.X + 30, p.Y + 28);
        if (known)
        {
            Disc(p + new V(30, 28), 10, Teal);
            Line(p + new V(25, 28), p + new V(29, 32), 3, Diagram);
            Line(p + new V(29, 32), p + new V(35, 24), 3, Diagram);
        }
        CenterLabel(ShortName(k), p.X, p.Y + 45, 19, highlight ? White : accent);
    }

    void ResearchDetails(Kind kind)
    {
        const int x = 1458;
        Box(new(1428, 118, 456, 930), Diagram);
        bool known = game.Known(kind), ready = game.CanResearch(kind);
        var tech = Technology.Tree.GetValueOrDefault(kind);
        var spec = All[kind];
        Text(tech == null ? "БАЗОВАЯ ПОСТРОЙКА" : $"ЯРУС {tech.Tier}", x, 152, 23, Muted);
        Sprite(kind.ToString(), new(1656, 272), 134);
        CenterLabel(spec.Name, 1656, 368, 36, White);
        CenterLabel(Purpose(kind), 1656, 415, 23, Muted);
        Line(new(x, 462), new(1854, 462), 1, Rgb(52, 82, 99));
        Text(known ? "Стоимость строительства" : "Стоимость исследования", x, 495, 27, Teal);
        if (kind != Hub) Text("Запас / цена", x, 530, 18, Muted);
        if (kind == Hub) Text("Бесплатная высадка", x, 554, 25, White);
        else Prices(known ? spec.Cost : tech!.Cost, x, 554);
        if (!known && tech != null)
        {
            Text("Требуется", x, 720, 21, Muted);
            Text(All[tech.Parent].Name, x, 752, 26, game.Known(tech.Parent) ? Teal : Amber);
            string reason = tech.FirstSector > Session.SectorNumber ? $"Доступно с сектора {tech.FirstSector}" :
                tech.Cost[Crystal] > 0 ? "Здесь нет алюминия и кристаллов" :
                tech.Cost[Aluminum] > 0 ? "В секторе 1 нет алюминия" :
                tech.Cost[Bronze] > 0 && !game.Known(Furnace) ? "Бронзу производит плавильня" :
                !game.Known(tech.Parent) ? "Сначала изучите предыдущий узел" :
                game.Lesson >= 0 && tech.Cost.Where((cost, r) => cost > game.Limit(r)).Any() ? "Сначала завершите обучение" :
                !ready ? "Пополните запасы ядра" : "Оплата из запасов ядра";
            Text(saveFailed && kind == focusTech ? "Ошибка записи. Ресурсы сохранены" : reason,
                x, 810, 24, saveFailed && kind == focusTech ? Danger : Muted);
        }
        else Text(tech == null ? "Доступно со старта" : "Исследование завершено", x, 753, 26, Teal);

        if (kind != focusTech) CenterLabel("Нажмите на узел для выбора", 1656, 914, 24, White);
        else if (ready)
        {
            if (Button("Исследовать", x, 890, 396, 68, true))
            {
                saveFailed = !game.Research(kind, ResearchFile.Save);
                if (!saveFailed) Play("research");
            }
        }
        else if (!known && tech != null && !game.Known(tech.Parent))
        {
            if (Button("К предыдущему узлу", x, 890, 396, 68))
            {
                focusTech = tech.Parent;
                saveFailed = false;
            }
        }
        else
        {
            Box(new(x, 890, 396, 68), Rgb(20, 41, 58));
            CenterLabel(known ? "Открыто" : "Недоступно", 1656, 915, 26, known ? Teal : Muted);
        }
        CenterLabel("T   Вернуться в сектор", 1656, 990, 22, Muted);
    }
}

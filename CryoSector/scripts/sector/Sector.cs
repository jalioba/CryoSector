using CryoSector.Data;
using Godot;
using CryoSector.Logic;
using Vector2 = System.Numerics.Vector2;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;

public partial class Sector : GameView
{
    Session game = null!;
    string? loadError, resultError;
    public override void _Ready()
    {
        base._Ready();
        if (!RequirePlayer()) return;
        GetNode<Control>("LandingLayout").Hide();
        GetNode<Control>("BattleLayout").Hide();
        try
        {
            var mode = Profiles.Local.Mode;
            game = OS.GetCmdlineUserArgs().Contains("--self-test") ? new Session(Checks.TestPath, mode) : new Session(mode);
        }
        catch (InvalidMapException e)
        {
            GD.PushWarning(e.ToString());
            loadError = e.Message;
            return;
        }
        try { Profiles.Local.LoadResearch(game); }
        catch (ProfileException e)
        {
            GD.PushWarning(e.ToString());
            loadError = e.Message;
            return;
        }
        game.Sound = Play;
        pausePanel = GetNode<Control>("Pause");
        Bind("Pause/Resume", pausePanel.Hide);
        Bind("Pause/Restart", () => Go("Sector"));
        Bind("Pause/Settings", OpenSettings);
        Bind("Pause/Exit", () => Go("Main"));
        terrain = new Node2D { ShowBehindParent = true };
        AddChild(terrain);
        terrain.Draw += DrawTerrain;
    }

    Rect2 Area(string name) => GetNode<Control>((Landing && name != "Dialog" ? "LandingLayout/" : "BattleLayout/") + name).GetRect();
    void AtPanel(string name, float x, float y, bool background = true)
    {
        var rect = Area(name);
        Origin(rect.Position - new Godot.Vector2(x, y));
        if (background) Box(x, y, rect.Size.X, rect.Size.Y);
    }

    bool PointerOnPanel(Godot.Vector2 point)
    {
        bool Over(Rect2 rect) => rect.HasPoint(point);
        if (Over(Area("Header"))) return true;
        if (Landing) return Over(LandingHelp) || Over(Area("Brief")) || Over(Area("Legend"));
        return Over(Area("Research")) || Over(Area("Status")) || Over(Area("Minimap")) || Over(PaletteBounds())
            || selected != null && Over(Area("Inspector"))
            || Over(GuideBounds());
    }

    internal void CheckLanding()
    {
        if (!Area("Dialog").HasArea()) throw new InvalidOperationException("Missing landing pause dialog");
        if (Land(new Cell(50, 2)) || !Land(new Cell(50, 85)) || game.Core?.Hp != All[Hub].Life)
            throw new InvalidOperationException("Landing smoke test failed");
        CheckConveyors();
        CheckGuide();
        if (Groups[0].Length != 8 || Groups[0].Distinct().Count() != 8)
            throw new InvalidOperationException("Expected two belts and six logistics helpers");
        foreach (var kind in Groups[0]) Texture(kind.ToString());
        Choose(1);
        if (category != 1 || tool != Cannon) throw new InvalidOperationException("Defense category failed");
        Choose(1);
        if (category != -1 || tool != null) throw new InvalidOperationException("Palette did not collapse");
        string[] panels = ["Header", "Status", "Research", "Minimap", "Training"];
        var canvas = new Rect2(0, 0, 1920, 1080);
        CheckBounds([.. panels.Select(Area), PaletteBounds()], canvas, .10f);
        CheckBounds([.. panels.Select(Area), Area("Palette")], canvas, .12f);
        var buttons = Enumerable.Range(1, Groups.Length)
            .Select(i => GetNode<Button>($"BattleLayout/Palette/Category{i}").GetRect());
        for (int group = 0; group < Groups.Length; group++)
        {
            var items = Enumerable.Range(0, Groups[group].Length).Select(i => ItemRect(group, i));
            CheckBounds(buttons.Concat(items).ToArray(), new Rect2(Godot.Vector2.Zero, Area("Palette").Size), 1);
        }
        foreach (var (kind, text) in Requirements)
            if (LineWidth(text, 20) > 528)
                throw new InvalidOperationException($"Requirement too long for {kind}");
    }

    static void CheckBounds(Rect2[] bounds, Rect2 container, float budget)
    {
        if (bounds.Sum(r => r.Size.X * r.Size.Y) > container.Size.X * container.Size.Y * budget ||
            bounds.Where((r, i) => !r.HasArea() || !container.Encloses(r) ||
                bounds.Take(i).Any(other => r.Intersects(other))).Any())
            throw new InvalidOperationException("Battle HUD overlaps or exceeds its screen budget");
    }

    internal bool Land(Cell center)
    {
        if (!game.Land(new Cell(center.X - 1, center.Y - 1))) return false;
        Play("build");
        return true;
    }
    Building? selected, source;
    Kind? tool;
    int category = -1, lastCategory, dir;
    bool manualDirection;
    Control pausePanel = null!;
    bool paused, steel, blocked, painting;
    float zoom = 1, elapsed;
    Vector2 ViewCenter => Landing ? new(Session.Size / 2f) : game.Robot;
    Cell cursor, last;
    Vector2 Middle => Landing ? N(Area("Map").GetCenter()) : new(960, 540);
    static readonly Cell[] Sites = [new(20, 60), new(80, 60), new(50, 85)];
    bool Landing => game.Core == null;
    float CellScale => Landing ? Math.Min(Area("Map").Size.X, Area("Map").Size.Y) / Session.Size : 40 * zoom;
    Vector2 projectionCenter;
    float pixelsPerCell;
    Vector2 ScreenAt(Vector2 p) => projectionCenter + (p - ViewCenter) * pixelsPerCell;
    bool Overlay => reading || researching || SettingsOpen || pausePanel.Visible || game.Lost || game.Won;

    Cell? selectionStart;
    SelectionArea SelectionBox => new(selectionStart ?? cursor, cursor);
    float heading, desiredHeading, thrust;
    bool flying, firing;
    Vector2? pendingAim;
    float zoneAngle, snowTime;
    bool wasLanding;
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut)
        {
            selectionStart = null;
            source = null;
            firing = false;
            pendingAim = null;
        }
    }

    protected override void UpdateGame(float dt)
    {
        if (loadError != null || resultError != null) return;
        dt = Math.Min(dt, .2f);

        if (reading) { GuideInput(); return; }
        if (Hit(Key.F1) && !pausePanel.Visible && !SettingsOpen && !researching && !game.Lost && !game.Won)
        {
            OpenGuide();
            return;
        }
        if (researching)
        {
            if (Hit(Key.T) || Hit(Key.Escape)) researching = false;
            return;
        }
        if (!Landing && !pausePanel.Visible && !game.Lost && Hit(Key.T))
        {
            OpenResearch(paletteHint);
            return;
        }
        if (!Busy && !game.Lost && !game.Won && Hit(Key.Escape))
        {
            if (selectionStart != null) selectionStart = null;
            else if (source != null) source = null;
            else pausePanel.Visible = !pausePanel.Visible;
        }
        bool live = !Busy && !Overlay;
        if (live && !paused)
        {
            zoneAngle = (zoneAngle + dt * .35f) % Mathf.Tau;
            snowTime += dt;
        }
        wasLanding = Landing;
        if (!live || source != null && game.At(source.Pos) != source)
            source = null;
        blocked = !live || PointerOnPanel(G(mouse));
        if (live && !Landing)
            Controls();
        Vector2 WorldAt(Vector2 point) => ViewCenter + (point - Middle) / CellScale;
        cursor = Cell.At(WorldAt(mouse));
        bool right = RightPress.HasValue;
        if (live && !Landing && RightPress is { } press)
        {
            var start = PointerOnPanel(press) ? null : game.At(Cell.At(WorldAt(N(press))));
            selected = null;
            tool = null;
            painting = manualDirection = false;
            game.Mining = null;
            source = selectionStart == null && start is { Source: true } ? start : null;
        }
        if (!live || right) selectionStart = null;
        else if (!Landing && !blocked && Hit(Key.R) && Session.Inside(cursor))
        {
            selectionStart = cursor;
            painting = false;
            source = null;
            selected = null;
        }
        if (!live || Landing || paused || blocked || tool != null || source != null ||
            selectionStart != null || right || Held(Key.R))
        {
            firing = false;
            pendingAim = null;
        }
        if (!Hold) firing = false;
        if (source != null)
        {
            if (RightRelease is { } release)
            {
                var end = Cell.At(WorldAt(N(release)));
                if (!PointerOnPanel(release) && Session.Inside(end)) FinishWire(source, end);
                source = null;
            }
        }
        else if (selectionStart != null)
        {
            if (!Held(Key.R))
            {
                if (!blocked && Session.Inside(cursor)) game.Dismantle(SelectionBox);
                selectionStart = null;
            }
        }
        else if (live && !blocked && !Held(Key.R) && !right)
        {
            if (Landing)
            {
                if (Click) Land(cursor);
            }
            else if (tool != null)
                Build();
            else if (Click)
            {
                var b = game.At(cursor);
                var ore = Ore.Symbols.Contains(game.Tile(cursor));
                bool enemy = game.Enemies.Any(e => Cell.At(e.Position) == cursor);
                firing = !paused && (Held(Key.Shift) || enemy || b == null && !ore);
                selected = firing ? null : b;
                if (!firing && b == null && ore)
                {
                    game.Mining = cursor;
                }
            }
        }
        if (firing)
        {
            if (Click) pendingAim = WorldAt(mouse);
            game.Mining = null;
        }
        if (blocked || !Hold) painting = false;
        if (live && !Landing && !paused && !Overlay)
        {
            elapsed += dt;
            var move = new Vector2(Axis(Key.D, Key.Right) - Axis(Key.A, Key.Left),
                Axis(Key.S, Key.Down) - Axis(Key.W, Key.Up));
            while (elapsed >= Session.Dt)
            {
                var previous = game.Robot;
                var shot = pendingAim ?? (firing ? WorldAt(mouse) : (Vector2?)null);
                pendingAim = null;
                game.Step(move, shot);
                if (game.Lost || game.Won)
                {
                    SaveResult();
                    break;
                }
                var velocity = game.Robot - previous;
                flying = velocity.LengthSquared() > .0001f;
                if (shot is Vector2 point && point != previous)
                    desiredHeading = MathF.Atan2(point.Y - previous.Y, point.X - previous.X);
                else if (flying) desiredHeading = MathF.Atan2(velocity.Y, velocity.X);
                else if (game.ActiveDemolition is Building target)
                {
                    var aim = target.Center - game.Robot;
                    desiredHeading = MathF.Atan2(aim.Y, aim.X);
                }
                elapsed -= Session.Dt;
            }
            heading = Mathf.RotateToward(heading, desiredHeading, dt * 15);
            thrust = Mathf.MoveToward(thrust, flying ? 1 : 0, dt * 8);
        }
        if (selected != null && !game.Buildings.Contains(selected))
            selected = null;
        projectionCenter = Middle; pixelsPerCell = CellScale;
        RefreshTerrain();
    }

    void SaveResult()
    {
        try
        {
            Profiles.Local.Finish(game);
            resultError = null;
        }
        catch (ProfileException e)
        {
            GD.PushWarning(e.ToString());
            resultError = e.Message;
        }
    }

    protected override void Frame(float dt)
    {
        if ((loadError ?? resultError) is string message)
        {
            interactive = !Busy;
            Box(190, 355, 1540, 370);
            Text(loadError != null ? "Ошибка загрузки сектора" : "Результат не записан", 250, 410, 42, Amber);
            Text(message, 250, 510, 23);
            if (resultError != null && Button("Повторить запись", 760, 602, 460, 64)) SaveResult();
            if ((loadError != null && Hit(Key.Escape)) || Button(loadError != null ? "В главное меню" : "Не сохранять", 250, 602, 460, 64))
            {
                if (loadError != null) Go("Main");
                else resultError = null;
            }
            return;
        }
        if (reading) { GuideWindow(); return; }
        paletteHint = null;
        World();
        if (game.Snow > .6f)
            DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(24, 45, 77, (int)((game.Snow - .6f) * 162.5f)));
        Snow(.55f + .45f * game.Snow, snowTime, game.Snow);
        if (researching) DrawResearch();
        else
        {
            Hud(!Overlay && !Busy && source == null && selectionStart == null && wasLanding == Landing);
            Origin(Godot.Vector2.Zero);
            if (!Overlay && !Busy && wasLanding == Landing) Training();
            Origin(Godot.Vector2.Zero);
            if (pausePanel.Visible)
                DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(3, 10, 20, 176));
            else if (!researching && (game.Lost || game.Won) && !Busy) ResultDialog();
        }
        Origin(Godot.Vector2.Zero);
    }
    int Axis(Key a, Key b) => Held(a) || Held(b) ? 1 : 0;
    void Controls()
    {
        if (Hit(Key.Space))
            paused = !paused;
        if (Hit(Key.Tab))
            TogglePalette();
        for (int i = 0; i < Groups.Length; i++)
            if (Hit((Key)(49 + i)))
                Choose(i);
        if (Hit(Key.Equal) || Hit(Key.KpAdd))
            zoom = Math.Min(2, zoom + .25f);
        if (Hit(Key.Minus) || Hit(Key.KpSubtract))
            zoom = Math.Max(.5f, zoom - .25f);
        if (blocked || source != null) return;
        int wheel = Math.Sign(this.wheel);
        if (wheel != 0)
        {
            if (Held(Key.Ctrl) && category >= 0)
            {
                var list = Groups[category];
                manualDirection = false;
                int index = Array.IndexOf(list, tool ?? Hub);
                do index = (index + wheel + list.Length) % list.Length;
                while (!game.Known(list[index]));
                tool = list[index];
            }
            else
            {
                manualDirection = true;
                dir = (dir + wheel + 4) % 4;
            }
        }
    }
    void FinishWire(Building from, Cell end)
    {
        var to = game.At(end);
        if (from == to) return;
        bool success = to != null ? game.Connect(from, to) : game.Order(Pole, end, wire: from.Pos);
        if (!success) game.Tell("Проверьте цель, дальность и свободные разъёмы");
    }

    void TogglePalette()
    {
        if (category >= 0)
        {
            lastCategory = category;
            category = -1;
            tool = null;
            source = null;
            painting = false;
        }
        else category = lastCategory;
    }

    void Choose(int i)
    {
        if (category == i)
        {
            TogglePalette();
            return;
        }
        category = i;
        tool = Groups[i][0];
        manualDirection = false;
        selected = null;
        source = null;
    }
    int Facing(Cell p) => !manualDirection && tool is (Belt or Fast) && game.At(p) == null ? game.FirstOutput(p, dir) : dir;
    Cell? strokeEnd;
    void Build()
    {
        if (!Hold)
            return;
        if (Click)
        {
            painting = true;
            strokeEnd = null;
            last = cursor;
            Paint(cursor);
        }
        if (!painting)
            return;
        while (last != cursor)
        {
            int step = last.X != cursor.X ? last.X < cursor.X ? 0 : 2 : last.Y < cursor.Y ? 1 : 3;
            last = last.Next(step);
            Paint(last, step);
        }
    }
    void Paint(Cell p, int step = -1)
    {
        Cell? previous = strokeEnd;
        strokeEnd = null;
        var b = game.At(p);
        if (tool is Kind k)
        {
            if (k == Fast && b is Conveyor && Held(Key.Shift))
                game.UpgradeLine(b);
            else if (k is Belt or Fast && !manualDirection)
            {
                // Only bend the last new segment of this stroke, never an existing line.
                int facing = step < 0 ? Facing(p) : b != null ? step : game.FirstOutput(p, step, previous);
                if (!game.Order(k, p, facing, steel: steel)) return;
                if (previous is Cell tail && step >= 0)
                {
                    if (game.At(tail) is Conveyor belt) belt.Dir = step;
                    else
                    {
                        int index = game.Plans.FindIndex(q => q.Pos == tail && q.Kind is Belt or Fast);
                        if (index >= 0) game.Plans[index] = game.Plans[index] with { Dir = step };
                    }
                }
                if (b == null) strokeEnd = p;
            }
            else
                game.Order(k, p, Facing(p), steel: steel);
        }
    }
}

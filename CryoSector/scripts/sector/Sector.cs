using Godot;
using CryoSector.Logic;
using Vector2 = System.Numerics.Vector2;
using static CryoSector.Logic.Kind;
using static CryoSector.Logic.Catalog;
using static CryoSector.Logic.Ore;

public partial class Sector : GameView
{
    readonly Session game = new();
    public override void _Ready()
    {
        base._Ready();
        game.Sound = Play;
        AddChild(terrain);
        terrain.Draw += DrawTerrain;
        GetNode<Control>("LandingLayout").Hide();
        GetNode<Control>("BattleLayout").Hide();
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
        if (Landing) return Over(Area("Brief")) || Over(Area("Legend"));
        return Over(Area("Status")) || Over(Area("Minimap")) || Over(PaletteBounds()) || Over(Area("Footer"))
            || selected != null && Over(Area("Inspector"))
            || game.Lesson >= 0 && Over(Area("Training"));
    }

    internal void CheckLanding()
    {
        if (!Area("Dialog").HasArea()) throw new InvalidOperationException("Missing landing pause dialog");
        if (Land(new Cell(50, 2)) || !Land(new Cell(50, 85)) || game.Core?.Hp != 2000)
            throw new InvalidOperationException("Landing smoke test failed");
        CheckConveyors();
        if (Groups[0].Length != 8 || Groups[0].Distinct().Count() != 8)
            throw new InvalidOperationException("Expected two belts and six logistics helpers");
        foreach (var kind in Groups[0]) Texture(kind.ToString());
        Choose(1);
        if (category != 1 || tool != Cannon) throw new InvalidOperationException("Defense category failed");
        Choose(1);
        if (category != -1 || tool != null) throw new InvalidOperationException("Palette did not collapse");
        string[] panels = ["Header", "Status", "Minimap", "Palette", "Footer", "Training"];
        CheckBounds(panels.Select(Area).ToArray(), new Rect2(0, 0, 1920, 1080), .10f);
        var buttons = Enumerable.Range(1, Groups.Length)
            .Select(i => GetNode<Button>($"BattleLayout/Palette/Category{i}").GetRect());
        CheckBounds(buttons.ToArray(), new Rect2(Godot.Vector2.Zero, Area("Palette").Size), 1);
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
        camera = game.Robot;
        Play("build");
        return true;
    }
    Building? selected, source;
    Kind? tool;
    int category = -1, lastCategory, dir;
    bool manualDirection;
    bool follow = true, paused, menu, settings, steel, blocked, painting;
    float zoom = 1, elapsed, edge, returnTime;
    Vector2 camera = new(50), lastMouse;
    Cell cursor, last;
    Vector2 Middle => Landing ? N(Area("Map").GetCenter()) : new(960, 540);
    static readonly Cell[] Sites = [new(20, 60), new(80, 60), new(50, 85)];
    bool Landing => game.Core == null;
    float CellScale => Landing ? Math.Min(Area("Map").Size.X, Area("Map").Size.Y) / Session.Size : 40 * zoom;
    Vector2 projectionCenter;
    float pixelsPerCell;
    Vector2 ScreenAt(Vector2 p) => projectionCenter + (p - camera) * pixelsPerCell;
    bool Overlay => menu || settings || game.Lost || game.Won;

    Cell? selectionStart;
    SelectionArea SelectionBox => new(selectionStart ?? cursor, cursor);
    float heading, desiredHeading, thrust;
    bool flying, firing;
    Vector2? pendingAim;
    float zoneAngle;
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
        dt = Math.Min(dt, .2f);

        if (!Busy && !game.Lost && !game.Won && Hit(Key.Escape))
        {
            if (selectionStart != null) selectionStart = null;
            else if (source != null) source = null;
            else if (settings) { EndSettings(); settings = false; }
            else
                menu = !menu;
        }
        bool live = !Busy && !Overlay;
        if (live && !paused) zoneAngle = (zoneAngle + dt * .35f) % Mathf.Tau;
        wasLanding = Landing;
        if (!live || source != null && game.At(source.Pos) != source)
            source = null;
        blocked = !live || PointerOnPanel(G(mouse));
        if (live && !Landing)
            Controls(dt);
        Cell CellAt(Vector2 point) => Cell.At(camera + (point - Middle) / CellScale);
        cursor = CellAt(mouse);
        bool right = RightPress.HasValue;
        if (live && !Landing && RightPress is { } press)
        {
            var start = PointerOnPanel(press) ? null : game.At(CellAt(N(press)));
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
                var end = CellAt(N(release));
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
                    game.StopOrders();
                    game.Mining = cursor;
                }
            }
        }
        if (firing)
        {
            if (Click) pendingAim = camera + (mouse - Middle) / CellScale;
            game.Mining = null;
        }
        if (blocked)
            painting = false;
        if (!Hold) painting = false;
        if (live && !Landing && !paused && !Overlay)
        {
            elapsed += dt;
            var move = new Vector2(Axis(Key.D, Key.Right) - Axis(Key.A, Key.Left),
                Axis(Key.S, Key.Down) - Axis(Key.W, Key.Up));
            while (elapsed >= Session.Dt)
            {
                var previous = game.Robot;
                var shot = pendingAim ?? (firing ? camera + (mouse - Middle) / CellScale : (Vector2?)null);
                pendingAim = null;
                game.Step(move, shot);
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
        if (!Landing && follow)
        {
            camera = returnTime <= 0 ? game.Robot : Vector2.Lerp(camera, game.Robot, Math.Min(1, dt / returnTime));
            returnTime -= dt;
        }
        ClampCamera();
        lastMouse = mouse;
        projectionCenter = Middle; pixelsPerCell = CellScale;
        RefreshTerrain();
    }

    protected override void Frame(float dt)
    {
        World();
        Hud(!Overlay && !Busy && source == null && selectionStart == null && wasLanding == Landing);
        if (Overlay && !Busy)
            Dialog();
        Origin(Godot.Vector2.Zero);
    }
    int Axis(Key a, Key b) => Held(a) || Held(b) ? 1 : 0;
    void ClampCamera()
    {
        if (Landing)
            return;
        Vector2 half = (Middle - new Vector2(490, 214)) / CellScale;
        camera = Vector2.Clamp(camera, half, new Vector2(100) - half);
    }
    void Controls(float dt)
    {
        if (Hit(Key.Space))
            paused = !paused;
        if (Hit(Key.B))
            game.Resume();
        if (Hit(Key.Alt))
        {
            follow = true;
            returnTime = .3f;
            game.Returned = true;
        }
        if (Hit(Key.Tab))
            TogglePalette();
        for (int i = 0; i < Groups.Length; i++)
            if (Hit((Key)(49 + i)))
                Choose(i);
        if (Hit(Key.Equal) || Hit(Key.KpAdd))
            zoom = Math.Min(2, zoom + .25f);
        if (Hit(Key.Minus) || Hit(Key.KpSubtract))
            zoom = Math.Max(.5f, zoom - .25f);
        if (blocked)
        {
            if (Click && Over(Area("Minimap")))
            {
                follow = false;
                var map = Area("Minimap").Grow(-4);
                camera = N((G(mouse) - map.Position) / map.Size) * Session.Size;
                ClampCamera();
            }
            if (Input.IsMouseButtonPressed(MouseButton.Middle))
            {
                follow = false;
                camera -= (mouse - lastMouse) / CellScale;
                ClampCamera();
            }
            return;
        }
        if (source != null) return;
        int wheel = Math.Sign(this.wheel);
        if (wheel != 0)
        {
            if (Held(Key.Ctrl) && category >= 0)
            {
                var list = Groups[category];
                manualDirection = false;
                tool = list[(Array.IndexOf(list, tool ?? Hub) + wheel + list.Length) % list.Length];
            }
            else
            {
                manualDirection = true;
                dir = (dir + wheel + 4) % 4;
            }
        }
        if (Input.IsMouseButtonPressed(MouseButton.Middle))
        {
            follow = false;
            camera -= (mouse - lastMouse) / CellScale;
        }
        else
        {
            Vector2 scroll = new(mouse.X < 12 ? -1 : mouse.X > 1908 ? 1 : 0, mouse.Y < 16 ? -1 : mouse.Y > 1064 ? 1 : 0);
            if (scroll != default)
            {
                follow = false;
                edge = Math.Min(1, edge + dt * 5);
                camera += Vector2.Normalize(scroll) * 15 * dt * edge;
            }
            else
                edge = 0;
        }
        ClampCamera();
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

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

    bool PointerOnPanel()
    {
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

    bool wasLanding;
    protected override void UpdateGame(float dt)
    {
        dt = Math.Min(dt, .2f);

        if (!Busy && !game.Lost && !game.Won && Hit(Key.Escape))
        {
            if (settings) { EndSettings(); settings = false; }
            else
                menu = !menu;
        }
        bool live = !Busy && !Overlay;
        wasLanding = Landing;
        if (source != null && !game.Buildings.Contains(source))
            source = null;
        blocked = !live || PointerOnPanel();
        if (live && !Landing)
            Controls(dt);
        cursor = Cell.At(camera + (mouse - Middle) / CellScale);
        if (live && !blocked)
        {
            if (Landing)
            {
                if (Click) Land(cursor);
            }
            else
                Build();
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
                game.Step(move);
                elapsed -= Session.Dt;
            }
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
        Hud(!Overlay && !Busy && wasLanding == Landing);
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
        for (int i = 0; i < 5; i++)
            if (Hit((Key)(49 + i)))
                Choose(i);
        if (Hit(Key.Equal) || Hit(Key.KpAdd))
            zoom = Math.Min(2, zoom + .25f);
        if (Hit(Key.Minus) || Hit(Key.KpSubtract))
            zoom = Math.Max(.5f, zoom - .25f);
        if (MousePressed(MouseButton.Right))
        {
            selected = null;
            tool = null;
            source = null;
            game.Mining = null;
            manualDirection = false;
        }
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
    void TogglePalette()
    {
        if (category >= 0)
        {
            lastCategory = category;
            category = -1;
        }
        else category = lastCategory;
    }

    void Choose(int i)
    {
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
        if (Held(Key.R))
        {
            if (game.Plans.RemoveAll(q => q.Covers(p)) == 0 && b != null)
                game.Remove(b, true);
        }
        else if (source != null)
        {
            if (!Click)
                return;
            if (b != null)
            {
                if (!game.Connect(source, b))
                    game.Tell("Проверьте расстояние и свободные места");
                source = null;
            }
            else
            {
                Vector2 delta = p.Center - source.Center;
                if (delta.Length() > 10)
                    p = Cell.At(source.Center + Vector2.Normalize(delta) * 9.4f);
                if (game.Order(Pole, p, wire: source.Pos))
                    source = null;
            }
        }
        else if (tool is Kind k)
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
        else if (Click)
        {
            selected = b;
            if (b == null && Ore.Symbols.Contains(game.Tile(p)))
            {
                game.StopOrders();
                game.Mining = p;
            }
        }
    }
}

using Godot;
using CryoSector.Data;
using CryoSector.Logic;

public partial class Main : MenuView
{
    string modal = "";
    bool open;
    float opacity;

    public override void _Ready()
    {
        base._Ready();
        GetNode<Control>("Layout").Hide();
        if (OS.GetCmdlineUserArgs().Contains("--self-test")) RunTests();
    }
    void RunTests()
    {
        try
        {
            Checks.Run();
            foreach (string name in new[] { "LevelSelect", "Sector" })
            {
                var view = GD.Load<PackedScene>($"res://scenes/{name}.tscn").Instantiate<GameView>();
                AddChild(view);
                if (view is Sector sector) sector.CheckLanding();
                view.QueueFree();
            }
            GD.Print("GODOT_SCENES_OK");
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    protected override void Frame(float dt)
    {
        step = dt;
        TitleArt();
        if (Settings.Current.Snow) Snow(.6f, Godot.Time.GetTicksMsec() / 1000f);
        Box(Layout("Layout/Panel"), Rgb(0, 0, 0, 160));
        Caption("Layout/Title", 78);
        DrawRect(Layout("Layout/Accent"), Teal);
        Caption("Layout/Version", 24, Gray);
        bool enabled = !open && opacity == 0;
        if (ActionButton("Layout/Continue", enabled)) Go("LevelSelect", Array.FindIndex(Level.All, l => l.State == LevelState.Available));
        if (ActionButton("Layout/Play", enabled)) Go("LevelSelect");
        if (ActionButton("Layout/Profile", enabled)) { modal = "Profile"; open = true; }
        if (ActionButton("Layout/Settings", enabled)) { modal = "Settings"; open = true; }
        if (ActionButton("Layout/Exit", enabled)) GetTree().Quit();
        opacity = Math.Clamp(opacity + (open ? 1 : -1) * dt / .15f, 0, 1);
        if (opacity <= 0) return;
        string path = "Layout/" + modal + "Window";
        var r = Layout(path);
        r.Position += new Vector2(0, (1 - opacity) * 36);
        DrawRect(new Rect2(0, 0, 1920, 1080), Rgb(0, 0, 0, (int)(150 * opacity)));
        Box(r, Rgb(18, 22, 28), opacity);
        var p = r.Position;
        DrawRect(new Rect2(p.X + 42, p.Y + 114, 135, 4), WithAlpha(Teal, opacity));
        Text(GetNode<Button>("Layout/" + modal).Text, p.X + 42, p.Y + 36, 54, WithAlpha(White, opacity));
        if (opacity >= 1)
        {
            if (modal == "Profile") Text("В разработке", p.X + 42, p.Y + 150, 30, Gray);
            else SettingsRows(new(p.X + 42, p.Y + 150, r.Size.X - 84, r.Size.Y - 270));
        }
        if (ActionButton(path + "/Close", open, 38, p) || Hit(Key.Escape) || Released && opacity >= 1 && !ReleaseOver(r)) { EndSettings(); open = false; }
    }
    private void TitleArt()
    {
        float phase = Godot.Time.GetTicksMsec() % 1000 / 1000f;
        for (int y = -1; y < 12; y++)
            for (int x = -1; x < 21; x++)
            {
                int v = Math.Abs(x * 23 + y * 17) % 6;
                var p = new System.Numerics.Vector2(x * 96, y * 96);
                Sprite((x + y < 10 || x - y > 16 ? "rock" : "ice") + v, p, 96);
                if (x == 10 && y >= 2 && y <= 4)
                    Track(Kind.Belt, p, 96, 1, 1, phase * 4);
                if (y == 5 && x >= 10 && x <= 12)
                    Track(Kind.Fast, p, 96, 0, x == 10 ? 2 : 1, phase * 6);
                if (y == 8 && x > 8 && x < 19)
                    Sprite("IronWall", p, 96);
            }
        Sprite("Drill2", new(1008, 96), 192);
        Sprite("Hub", new(1344, 480), 288);
        Sprite("Laser", new(1632, 576), 180, -48);
        Sprite("Rapid", new(864, 672), 180, -143);
        Sprite("robot", new(1230, 254), 110);
        var clear = Rgb(6, 23, 44, 60);
        DrawPolygon([new(0, 0), new(1920, 0), new(1920, 1080), new(0, 1080)], [Panel, clear, clear, Panel]);
    }
}

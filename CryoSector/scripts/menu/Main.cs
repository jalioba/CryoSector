using Godot;
using CryoSector.Data;
using CryoSector.Logic;

public partial class Main : GameView
{
    public override void _Ready()
    {
        base._Ready();
        GetNode<Control>("Layout/Backdrop").Hide();
        SetupProfiles();
        Bind("Layout/Continue", () => Go("LevelSelect", 0));
        Bind("Layout/Play", () => Go("LevelSelect"));
        Bind("Layout/Settings", OpenSettings);
        Bind("Layout/Exit", () => GetTree().Quit());
        if (OS.GetCmdlineUserArgs().Contains("--self-test")) RunTests();
        else if (Store.Active == null) OpenProfiles();
    }
    void RunTests()
    {
        try
        {
            Checks.Run();
            var folder = Directory.CreateTempSubdirectory("cryo-scenes-");
            try
            {
                Profiles.Local = new Profiles(Path.Combine(folder.FullName, "cryosector.db"));
                CheckProfileMenu();
                CheckScenes();
            }
            finally { folder.Delete(true); }
            GD.Print("GODOT_SCENES_OK");
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    void CheckScenes()
    {
        foreach (string name in new[] { "LevelSelect", "Sector" })
        {
            var view = GD.Load<PackedScene>($"res://scenes/{name}.tscn").Instantiate<GameView>();
            AddChild(view);
            if (view is Sector sector) sector.CheckLanding();
            view.QueueFree();
        }
    }

    protected override void Frame(float dt)
    {
        TitleArt();
        if (Settings.Current.Snow) Snow(.6f, Godot.Time.GetTicksMsec() / 1000f);
        if (profile.Visible && Hit(Key.Escape))
            CloseProfiles();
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

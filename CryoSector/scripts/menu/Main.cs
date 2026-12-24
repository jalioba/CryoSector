using Godot;
using CryoSector.Data;

public partial class Main : GameView
{
    public override void _Ready()
    {
        base._Ready();
        SetupProfiles();
        Bind("Layout/Continue", () => Go("LevelSelect", 0));
        Bind("Layout/Play", () => Go("LevelSelect"));
        Bind("Layout/Settings", OpenSettings);
        Bind("Layout/Exit", () => GetTree().Quit());
        if (Store.Active == null) OpenProfiles();
    }

    protected override void Frame(float dt)
    {
        if (Settings.Current.Snow) Snow(.6f, Godot.Time.GetTicksMsec() / 1000f);
        if (profile.Visible && Hit(Key.Escape))
            CloseProfiles();
    }
}

using Godot;
using CryoSector.Data;

public abstract partial class GameView
{
    Control? settingsPanel;

    protected void Bind(string path, Action action)
    {
        GetNode<Button>(path).Pressed += () =>
        {
            if (Busy) return;
            Play("click");
            action();
        };
    }

    protected void OpenSettings()
    {
        if (settingsPanel == null)
        {
            settingsPanel = GetNode<Control>("SettingsPanel");
            var rows = settingsPanel.GetNode<Control>("Card/Rows");
            var s = Settings.Current;
            void Slider(string name, float initial, Action<float> apply)
            {
                var slider = rows.GetNode<HSlider>(name);
                var label = rows.GetNode<Label>(name + "Value");
                slider.Value = Math.Round(initial * 100);
                label.Text = $"{slider.Value}%";
                slider.ValueChanged += v => { label.Text = $"{v}%"; apply((float)v / 100); };
            }
            void Toggle(string name, bool initial, Action<bool> apply)
            {
                var button = rows.GetNode<Button>(name);
                button.ButtonPressed = initial;
                button.Text = initial ? "ВКЛ" : "ВЫКЛ";
                button.Toggled += on => { button.Text = on ? "ВКЛ" : "ВЫКЛ"; apply(on); };
            }
            Slider("Music", s.MusicVolume, v => s.MusicVolume = v);
            Slider("Sfx", s.SfxVolume, v => s.SfxVolume = v);
            Toggle("Fullscreen", s.Fullscreen, on => { s.Fullscreen = on; Callable.From(ApplyMode).CallDeferred(); });
            Toggle("Snow", s.Snow, on => s.Snow = on);
            Bind("SettingsPanel/Card/Close", EndSettings);
            BindModal(settingsPanel, EndSettings);
        }
        settingsPanel.Show();
        settingsPanel.GetNode<HSlider>("Card/Rows/Music").GrabFocus();
    }

    protected void BindModal(Control panel, Action close)
    {
        panel.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Enabled;
        panel.VisibilityChanged += () => FocusBehaviorRecursive = panel.Visible
            ? FocusBehaviorRecursiveEnum.Disabled : FocusBehaviorRecursiveEnum.Inherited;
        var card = panel.GetNode<Control>("Card");
        panel.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click &&
                !card.GetRect().HasPoint(click.Position)) close();
        };
    }

    void EndSettings()
    {
        settingsPanel?.Hide();
        Settings.Save();
    }

    public override void _ExitTree()
    {
        if (settingsPanel?.Visible == true) Settings.Save();
    }
}

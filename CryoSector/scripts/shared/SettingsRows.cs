using Godot;
using CryoSector.Data;

public abstract partial class GameView
{
    string? dragging;
    bool dirty;

    protected void EndSettings()
    {
        dragging = null;
        if (dirty) { Settings.Save(); dirty = false; }
    }
    public override void _ExitTree() => EndSettings();

    protected void SettingsRows(Rect2 area)
    {
        var s = Settings.Current;
        float width = area.Size.X;
        float x = area.Position.X;
        float start = x + width * .45f;
        float length = width * .4f;
        float Slider(int index, string name, float value)
        {
            float y = area.Position.Y + index * 78 + 35;
            if (Click && Over(start - 14, y - 18, length + 28, 36)) dragging = name;
            if (!Hold) dragging = null;
            if (dragging == name)
            {
                value = MathF.Round(Math.Clamp((mouse.X - start) / length, 0, 1) * 20) / 20;
                dirty = true;
            }
            Text(name, x, y - 11.25f, 30);
            DrawRect(new Rect2(start, y - 4, length, 8), Rgb(255, 255, 255, 50));
            DrawRect(new Rect2(start, y - 4, length * value, 8), Teal);
            DrawRect(new Rect2(start + length * value - 8, y - 20, 16, 40), dragging == name ? White : Teal);
            Text($"{MathF.Round(value * 100)}%", start + length + 36, y - 11.25f, 30, Gray);
            return value;
        }
        bool Toggle(int index, string name, bool on)
        {
            float y = area.Position.Y + index * 78;
            bool over = Over(x, y, width, 70);
            Text(name, x, y + 23.75f, 30);
            Rect2 box = new(start, y + 11, 150, 48);
            DrawRect(box, on ? Rgb(0, 220, 200, 90) : Rgb(255, 255, 255, over ? 40 : 25));
            Outline(box, 1, on ? Teal : Gray);
            string text = on ? "ВКЛ" : "ВЫКЛ";
            Text(text, start + (150 - Measure(text, 28).X) / 2, y + 24.5f, 28, on ? Teal : Gray);
            if (!over || !Released) return on;
            dirty = true; return !on;
        }
        s.MusicVolume = Slider(0, "Музыка", s.MusicVolume);
        s.SfxVolume = Slider(1, "Звуковые эффекты", s.SfxVolume);
        if (Toggle(2, "Полный экран", s.Fullscreen) != s.Fullscreen)
        {
            s.Fullscreen = !s.Fullscreen; Callable.From(ApplyMode).CallDeferred();
        }
        s.Snow = Toggle(3, "Снег на заставке", s.Snow);
        if (dirty && !Hold) { Settings.Save(); dirty = false; }
    }
}

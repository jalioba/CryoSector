using Godot;
using CryoSector.Data;

public abstract partial class MenuView : GameView
{
    readonly Dictionary<string, float> hover = [];
    protected float step;
    protected Rect2 Layout(string path) => GetNode<Control>(path).GetRect();

    protected bool ActionButton(string name, bool enabled = true, float size = 38, Vector2 offset = default)
    {
        var button = GetNode<Button>(name);
        var r = button.GetRect();
        r.Position += offset;
        bool over = enabled && !Busy && Over(r);
        hover.TryGetValue(name, out var t);
        t = hover[name] = Math.Clamp(t + (over ? 1 : -1) * step / .12f, 0, 1);
        Keycap(r, over);
        Text(button.Text, r.Position.X + 36 + 9 * t, r.Position.Y + (r.Size.Y - size * .75f) / 2, size, over ? Teal : White);
        if (!enabled || !ReleaseOver(r)) return false;
        Play("click");
        return true;
    }
    protected void Caption(string name, float size, Color? color = null)
    {
        var label = GetNode<Label>(name);
        Text(label.Text, label.Position.X, label.Position.Y, size, color);
    }
}

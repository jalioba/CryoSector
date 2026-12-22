using Godot;
using CryoSector.Logic;

public partial class Sector
{
    ImageTexture? overview;

    ImageTexture CreateOverview()
    {
        using var surface = Ground().GetImage();
        surface.Resize(Session.Size, Session.Size, Image.Interpolation.Bilinear);
        for (int y = 0; y < Session.Size; y++)
            for (int x = 0; x < Session.Size; x++)
                if (game.Map[y][x] == '#') surface.SetPixel(x, y, Colors.Black);
        return ImageTexture.CreateFromImage(surface);
    }

    void Minimap()
    {
        var panel = Area("Minimap");
        Origin(Godot.Vector2.Zero);
        Box(panel, Panel);
        var map = panel.Grow(-4);
        DrawTextureRect(overview ??= CreateOverview(), map, false, new Color(.68f, .68f, .68f));
        var scale = map.Size / Session.Size;
        Godot.Vector2 Point(System.Numerics.Vector2 p) => map.Position + G(p) * scale;
        foreach (var enemy in game.Enemies) DrawCircle(Point(enemy.Position), 2, Danger);
        DrawCircle(Point(game.Robot), 2.5f, Amber);
    }
}

using Godot;
using CryoSector.Logic;

public partial class Sector
{
    ImageTexture? overview;

    ImageTexture CreateOverview()
    {
        using var image = Image.CreateEmpty(Session.Size, Session.Size, false, Image.Format.Rgb8);
        using var surface = Texture("surface").GetImage();
        surface.Resize(Session.Size, Session.Size, Image.Interpolation.Bilinear);
        Color[] ores = [new("f79758"), new("bdd9ea"), new("152437"), new("ffe262"),
            new("82e8bf"), new("88a6ff"), new("68e6ff")];
        for (int y = 0; y < Session.Size; y++)
            for (int x = 0; x < Session.Size; x++)
            {
                char tile = game.Tile(new Cell(x, y));
                int ore = Ore.Symbols.IndexOf(tile);
                image.SetPixel(x, y, ore >= 0 ? ores[ore] : tile switch
                {
                    '#' => Colors.Black,
                    'R' => Amber,
                    _ => surface.GetPixel(x, y).Darkened(.32f)
                });
            }
        return ImageTexture.CreateFromImage(image);
    }

    void Minimap()
    {
        var panel = Area("Minimap");
        Origin(Godot.Vector2.Zero);
        Box(panel, Panel);
        var map = panel.Grow(-4);
        DrawTextureRect(overview ??= CreateOverview(), map, false);
        var scale = map.Size / Session.Size;
        Godot.Vector2 Point(System.Numerics.Vector2 p) => map.Position + G(p) * scale;
        var view = new Rect2(Point(camera - Middle / CellScale), G(Middle * 2 / CellScale) * scale);
        Outline(view.Intersection(map), 1, White);
        foreach (var building in game.Buildings)
            DrawCircle(Point(building.Center), building == game.Core ? 4 : 1.5f, Teal);
        foreach (var enemy in game.Enemies) DrawCircle(Point(enemy.Position), 2, Danger);
        DrawCircle(Point(game.Robot), 2.5f, Amber);
    }
}

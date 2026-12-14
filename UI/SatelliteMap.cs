using System.Numerics;
using CryoSector.Core;
using CryoSector.Data;
using Raylib_cs;

namespace CryoSector.UI;

// Карточка спутника: маршрут и четыре точки высадки (зелёная — пройден, жёлтая — доступен, серая — закрыт).
public static class SatelliteMap
{
    static readonly Vector2[] Points = { new(0.12f, 0.70f), new(0.35f, 0.30f), new(0.62f, 0.72f), new(0.86f, 0.28f) };

    // Возвращает индекс уровня, по которому кликнули, иначе -1.
    public static int Frame(Rectangle area, int selected)
    {
        Ui.Box(area, new Color(0, 0, 0, 110));
        Vector2 P(int i) => new(area.X + Points[i].X * area.Width, area.Y + Points[i].Y * area.Height);
        for (int i = 0; i < Points.Length - 1; i++) Raylib.DrawLineEx(P(i), P(i + 1), 4, new Color(255, 255, 255, 70));

        int clicked = -1;
        Vector2 mouse = Raylib.GetMousePosition();
        for (int i = 0; i < Level.All.Length; i++)
        {
            var lvl = Level.All[i];
            Vector2 p = P(i);
            bool over = !ScreenManager.Busy && Vector2.Distance(mouse, p) < 45;
            Color c = lvl.State switch
            {
                LevelState.Completed => new Color(80, 210, 110, 255),
                LevelState.Available => new Color(245, 200, 60, 255),
                _ => new Color(130, 130, 130, 255),
            };
            if (i == selected) Raylib.DrawCircleLinesV(p, 51, Ui.Teal);
            Raylib.DrawCircleV(p, over ? 42 : 36, c);
            string num = lvl.Number.ToString();
            Vector2 sz = Ui.Measure(num, 39);
            Ui.Text(num, p.X - sz.X / 2, p.Y - sz.Y / 2, 39, new Color(20, 20, 20, 255));
            if (over && Raylib.IsMouseButtonReleased(MouseButton.Left) && lvl.State != LevelState.Locked) clicked = i;
        }
        return clicked;
    }
}

using CryoSector.Data;
using Raylib_cs;

namespace CryoSector.UI;

// Карточка выбранного уровня: параметры и кнопка «Высадиться».
public static class LevelCard
{
    // level = null — ничего не выбрано. Возвращает true, если нажата «Высадиться».
    public static bool Frame(Rectangle area, Level? level, float alpha)
    {
        Ui.Box(area, new Color(0, 0, 0, 160));
        if (level == null)
        {
            Ui.Text("Выберите точку высадки", area.X + 42, area.Y + 42, 33, Ui.Gray);
            Ui.Text("Серые точки закрыты до", area.X + 42, area.Y + 105, 24, Ui.Gray);
            Ui.Text("победы на предыдущем уровне", area.X + 42, area.Y + 138, 24, Ui.Gray);
            return false;
        }

        Color Fade(Color c) => Ui.WithAlpha(c, alpha);
        float x = area.X + 42, y = area.Y + 42;
        Ui.Text($"Уровень {level.Number}", x, y, 51, Fade(Ui.White));
        Ui.Text(level.Name, x, y + 66, 30, Fade(Ui.Teal));

        string[,] rows =
        {
            { "Карта", $"{level.MapSize}×{level.MapSize}" },
            { "Волн", level.Waves.ToString() },
            { "Выходы врагов", level.Exits },
            { "Старт", $"{level.Copper} меди, {level.Iron} железа" },
            { "Враги", level.Enemies },
        };
        for (int r = 0; r < rows.GetLength(0); r++)
        {
            Ui.Text(rows[r, 0], x, y + 150 + r * 81, 22, Fade(Ui.Gray));
            Ui.Text(rows[r, 1], x, y + 180 + r * 81, 30, Fade(Ui.White));
        }

        Ui.Text("Сводка командира появится позже", x, area.Y + area.Height - 190, 22, Fade(Ui.Gray));
        return Ui.Button("Высадиться", new Rectangle(area.X + 24, area.Y + area.Height - 108, area.Width - 48, 84));
    }
}

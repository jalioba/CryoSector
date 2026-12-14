using CryoSector.Core;
using CryoSector.Data;
using CryoSector.UI;
using Raylib_cs;

namespace CryoSector.Screens;

// Выбор уровня: слева карточка спутника с точками высадки, справа карточка выбранного уровня.
public class LevelSelectScreen : Screen
{
    const int InfoWidth = 630;
    int selected;                        // индекс в Level.All, -1 — ничего не выбрано
    float infoAlpha;                     // плавное появление карточки при выборе

    public LevelSelectScreen(int selected = -1) => this.selected = selected;

    public override void Frame(float dt)
    {
        Raylib.ClearBackground(new Color(70, 74, 80, 255));
        infoAlpha = Math.Min(1, infoAlpha + dt / 0.25f);

        Ui.Text("Выбор уровня", 60, 54, 60, Ui.White);
        Ui.Text("I спутник", 66, 126, 27, Ui.Gray);
        if (Ui.Button("← Назад", new Rectangle(Engine.Width - 330, 54, 270, 72), 33) || Raylib.IsKeyPressed(KeyboardKey.Escape))
            ScreenManager.GoTo(new MainMenuScreen());

        var map = new Rectangle(60, 180, Engine.Width - 120 - InfoWidth - 24, Engine.Height - 255);
        int clicked = SatelliteMap.Frame(map, selected);
        if (clicked >= 0) { selected = clicked; infoAlpha = 0; }

        var info = new Rectangle(Engine.Width - 60 - InfoWidth, 180, InfoWidth, Engine.Height - 255);
        if (LevelCard.Frame(info, selected >= 0 ? Level.All[selected] : null, infoAlpha))
            ScreenManager.GoTo(new StubScreen($"Уровень {Level.All[selected].Number}"));
    }
}

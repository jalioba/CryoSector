using CryoSector.Core;
using CryoSector.Data;
using CryoSector.UI;
using Raylib_cs;

namespace CryoSector.Screens;

// Главное меню: слева полупрозрачная панель с названием и кнопками, справа место под иллюстрацию.
public class MainMenuScreen : Screen
{
    const string Version = "v0.2";
    const string Author = "Карагаев Мирас";
    static readonly string[] Items = { "Продолжить", "Играть", "Профиль", "Настройки", "Выход" };
    readonly Modal modal = new();

    public override void Frame(float dt)
    {
        Raylib.ClearBackground(new Color(70, 74, 80, 255)); // серый фон (позже — анимированный лёд)

        // Панель не прижата к краю экрана: отступ Margin слева, сверху и снизу.
        const int Margin = 30, PanelW = 520, X = Margin;
        Ui.Box(new Rectangle(X, Margin, PanelW, Engine.Height - 2 * Margin), new Color(0, 0, 0, 160));
        Ui.Text("CryoSector", X + 40, 130, 78, Ui.White);
        Raylib.DrawRectangle(X + 40, 205, 180, 4, Ui.Teal);

        for (int i = 0; i < Items.Length; i++)
        {
            if (!Ui.Button(Items[i], new Rectangle(X + 16, 390 + i * 96, PanelW - 32, 78), enabled: !modal.IsOpen)) continue;
            switch (i)
            {
                case 0: ScreenManager.GoTo(new LevelSelectScreen(Array.FindIndex(Level.All, l => l.State == LevelState.Available))); break; // следующий непройденный
                case 1: ScreenManager.GoTo(new LevelSelectScreen()); break;
                case 2: modal.Show("Профиль", r => Ui.Text("В разработке", r.X, r.Y, 30, Ui.Gray)); break;
                case 3: modal.Show("Настройки", SettingsPanel.Frame, 0.58f); break;
                case 4: Engine.Quit(); break;
            }
        }
        Ui.Text($"{Version} · {Author}", X + 40, Engine.Height - Margin - 54, 24, Ui.Gray);

        modal.Frame(dt);
    }
}

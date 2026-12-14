using CryoSector.Core;
using CryoSector.UI;
using Raylib_cs;

namespace CryoSector.Screens;

// Заглушка для экранов, которых ещё нет (например, сам игровой уровень).
public class StubScreen : Screen
{
    readonly string title;
    public StubScreen(string title) => this.title = title;

    public override void Frame(float dt)
    {
        Raylib.ClearBackground(new Color(70, 74, 80, 255));
        Ui.Text(title, 60, 54, 60, Ui.White);
        Ui.Text("В разработке", 66, 150, 33, Ui.Gray);
        if (Ui.Button("← Назад", new Rectangle(Engine.Width - 330, 54, 270, 72), 33) || Raylib.IsKeyPressed(KeyboardKey.Escape))
            ScreenManager.GoTo(new MainMenuScreen());
    }
}

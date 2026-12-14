using CryoSector.Core;
using Raylib_cs;

namespace CryoSector.UI;

// Окно поверх экрана («Профиль», «Настройки»): фон затемняется, окно занимает ~36% ширины и ~45% высоты.
public class Modal
{
    string title = "";
    Action<Rectangle> content = _ => { };
    float heightFraction = 0.45f;
    float t;                             // 0 — скрыто, 1 — показано полностью

    public bool IsOpen { get; private set; }

// content рисует внутреннюю область окна (между заголовком и кнопкой «Закрыть»).
    public void Show(string windowTitle, Action<Rectangle> content, float heightFraction = 0.45f)
    {
        title = windowTitle; this.content = content; this.heightFraction = heightFraction; IsOpen = true;
    }
    public void Close() => IsOpen = false;

    public void Frame(float dt)
    {
        t = Math.Clamp(t + (IsOpen ? 1 : -1) * dt / 0.15f, 0, 1);
        if (t <= 0) return;

        Raylib.DrawRectangle(0, 0, Engine.Width, Engine.Height, new Color(0, 0, 0, (int)(150 * t)));
        float w = Engine.Width * 0.36f, h = Engine.Height * heightFraction;
        var dlg = new Rectangle((Engine.Width - w) / 2, (Engine.Height - h) / 2 + (1 - t) * 36, w, h);
        Ui.Box(dlg, new Color(18, 22, 28, 255), t);

        Raylib.DrawRectangle((int)dlg.X + 42, (int)dlg.Y + 114, 135, 4, Ui.WithAlpha(Ui.Teal, t));
        Ui.Text(title, dlg.X + 42, dlg.Y + 36, 54, Ui.WithAlpha(Ui.White, t));
        if (t >= 1) content(new Rectangle(dlg.X + 42, dlg.Y + 150, w - 84, h - 150 - 120));

        bool close = Ui.Button("Закрыть", new Rectangle(dlg.X + 24, dlg.Y + h - 108, w - 48, 84));
        bool clickOutside = IsOpen && t >= 1 && Raylib.IsMouseButtonReleased(MouseButton.Left)
            && !Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), dlg);
        if (close || clickOutside || (IsOpen && Raylib.IsKeyPressed(KeyboardKey.Escape))) Close();
    }
}

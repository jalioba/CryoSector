using Raylib_cs;

namespace CryoSector.Core;

// Хранит текущий экран и анимирует переход: экран гаснет, на пике подменяется, затем проявляется.
public static class ScreenManager
{
    const float FadeTime = 0.2f;         // длительность затемнения «туда» и «обратно», с
    static Screen current = null!;
    static Screen? pending;
    static float fade;                   // 0 — прозрачно, 1 — полностью чёрный экран
    static int dir;                      // 1 — затемняем, -1 — проявляем, 0 — перехода нет

    // Во время перехода ввод заблокирован.
    public static bool Busy => dir != 0;

    public static void Start(Screen first) => current = first;

    public static void GoTo(Screen next)
    {
        if (Busy) return;
        pending = next;
        dir = 1;
    }

    public static void Frame()
    {
        float dt = Raylib.GetFrameTime();
        if (dir != 0)
        {
            fade += dir * dt / FadeTime;
            if (dir == 1 && fade >= 1) { current = pending!; pending = null; dir = -1; }
            else if (dir == -1 && fade <= 0) { fade = 0; dir = 0; }
        }

        current.Frame(dt);

        if (fade > 0)
            Raylib.DrawRectangle(0, 0, Engine.Width, Engine.Height, new Color(0, 0, 0, (int)(255 * Math.Clamp(fade, 0, 1))));
    }
}

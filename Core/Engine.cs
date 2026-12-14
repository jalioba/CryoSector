using System.Numerics;
using CryoSector.Data;
using Raylib_cs;

namespace CryoSector.Core;

// Окно, шрифт и флаг выхода. Вся вёрстка и ассеты рассчитаны на Full HD (1920×1080) — «виртуальное» разрешение;
// BeginScaled/EndScaled растягивают его под реальный размер окна, сохраняя пропорции (чёрные полосы по краям).
public static class Engine
{
    public const int Width = 1920, Height = 1080;
    public static Font Font { get; private set; }
    static bool quit;

    public static bool ShouldQuit => quit || Raylib.WindowShouldClose();
    public static void Quit() => quit = true;

    public static void Init()
    {
        Raylib.SetConfigFlags(ConfigFlags.VSyncHint | ConfigFlags.ResizableWindow); // флаги задаются до создания окна
        Raylib.InitWindow(Width, Height, "CryoSector");
        Raylib.SetWindowMinSize(Width / 2, Height / 2);
        int monitor = Raylib.GetCurrentMonitor();
        if (Raylib.GetMonitorHeight(monitor) < Height) // маленький экран: вписываем окно в монитор с запасом на рамку
            Raylib.SetWindowSize(Raylib.GetMonitorWidth(monitor) * 9 / 10, Raylib.GetMonitorHeight(monitor) * 9 / 10);
        Raylib.SetTargetFPS(60);
        Settings.Load();
        ApplyScreenMode();
        Raylib.SetExitKey(KeyboardKey.Null); // Esc не закрывает игру: он возвращает назад

        // Шрифт по умолчанию без кириллицы, поэтому грузим свой: ASCII, Latin-1 (· ×), кириллица и стрелки.
        int[] glyphs = Enumerable.Range(32, 95).Concat(Enumerable.Range(0xA0, 0x60))
            .Concat(Enumerable.Range(0x400, 0x100)).Concat(Enumerable.Range(0x2190, 4)).ToArray();
        Font = Raylib.LoadFontEx(Path.Combine(AppContext.BaseDirectory, "assets/fonts/JetBrainsMonoNL-Bold.ttf"), 64, glyphs, glyphs.Length);
        Raylib.SetTextureFilter(Font.Texture, TextureFilter.Bilinear);
    }

    // Всё, что нарисовано между BeginScaled и EndScaled, масштабируется Camera2D. Мышь пересчитывается в координаты 1920×1080,
    // поэтому остальной код интерфейса о масштабе ничего не знает.
    public static void BeginScaled()
    {
        int sw = Raylib.GetScreenWidth(), sh = Raylib.GetScreenHeight();
        float scale = Math.Min(sw / (float)Width, sh / (float)Height);
        float ox = (sw - Width * scale) / 2, oy = (sh - Height * scale) / 2;
        Raylib.SetMouseOffset((int)-ox, (int)-oy);
        Raylib.SetMouseScale(1 / scale, 1 / scale);
        Raylib.BeginScissorMode((int)ox, (int)oy, (int)(Width * scale), (int)(Height * scale)); // не даёт рисовать в чёрных полосах
        Raylib.BeginMode2D(new Camera2D(new Vector2(ox, oy), Vector2.Zero, 0, scale));
    }

    public static void EndScaled()
    {
        Raylib.EndMode2D();
        Raylib.EndScissorMode();
    }

    // Полноэкранный режим — окно без рамки на весь экран; содержимое всё равно масштабируется из 1920×1080.
    public static void ApplyScreenMode()
    {
        if (Settings.Current.Fullscreen != Raylib.IsWindowState(ConfigFlags.BorderlessWindowMode))
            Raylib.ToggleBorderlessWindowed();
    }

    public static void Shutdown()
    {
        Raylib.UnloadFont(Font);
        Raylib.CloseWindow();
    }
}

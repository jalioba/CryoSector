using System.Numerics;
using Raylib_cs;

const string Version = "v0.1";
const string Author = "Карагаев Мирас";

Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.VSyncHint);
Raylib.InitWindow(1280, 720, "CryoSector");
Raylib.SetWindowMinSize(960, 540);
Raylib.SetTargetFPS(60);
Raylib.SetExitKey(KeyboardKey.Null); // Esc не закрывает меню

// Шрифт по умолчанию без кириллицы, поэтому грузим свой: ASCII + диапазон U+0400–U+04FF.
int[] glyphs = Enumerable.Range(32, 95).Concat(Enumerable.Range(0x400, 0x100)).ToArray();
Font font = Raylib.LoadFontEx(Path.Combine(AppContext.BaseDirectory, "assets/fonts/JetBrainsMonoNL-Bold.ttf"), 64, glyphs, glyphs.Length);
Raylib.SetTextureFilter(font.Texture, TextureFilter.Bilinear);

string[] buttons = { "Продолжить", "Играть", "Профиль", "Настройки", "Выход" };
Color teal = new(0, 220, 200, 255);
bool exit = false;

while (!exit && !Raylib.WindowShouldClose())
{
    int w = Raylib.GetScreenWidth(), h = Raylib.GetScreenHeight();
    int panelW = Math.Max(340, w / 4);
    Vector2 mouse = Raylib.GetMousePosition();

    Raylib.BeginDrawing();
    Raylib.ClearBackground(new Color(70, 74, 80, 255));                // серый фон (позже — анимированный лёд)
    Raylib.DrawRectangle(0, 0, panelW, h, new Color(0, 0, 0, 160));    // чёрная полупрозрачная панель меню

    Raylib.DrawTextEx(font, "CryoSector", new Vector2(40, h * 0.12f), 52, 1, Color.White);
    Raylib.DrawRectangle(40, (int)(h * 0.12f) + 62, 120, 3, teal);

    for (int i = 0; i < buttons.Length; i++)
    {
        var rect = new Rectangle(24, h * 0.36f + i * 64, panelW - 48, 52);
        bool hover = Raylib.CheckCollisionPointRec(mouse, rect);
        if (hover)
        {
            Raylib.DrawRectangleRec(rect, new Color(0, 220, 200, 40));
            Raylib.DrawRectangle((int)rect.X, (int)rect.Y, 4, (int)rect.Height, teal);
        }
        Raylib.DrawTextEx(font, buttons[i], new Vector2(rect.X + 24, rect.Y + 13), 26, 1, hover ? teal : Color.White);
        if (hover && Raylib.IsMouseButtonReleased(MouseButton.Left) && buttons[i] == "Выход") exit = true;
    }

    Raylib.DrawTextEx(font, $"{Version} · {Author}", new Vector2(40, h - 36), 16, 1, new Color(200, 200, 200, 255));
    Raylib.EndDrawing();
}

Raylib.UnloadFont(font);
Raylib.CloseWindow();

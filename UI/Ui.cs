using System.Numerics;
using CryoSector.Core;
using Raylib_cs;

namespace CryoSector.UI;

// Мелкие помощники интерфейса: текст, кнопка с плавной подсветкой, прямоугольник с рамкой.
public static class Ui
{
    public static readonly Color Teal = new(0, 220, 200, 255);
    public static readonly Color Gray = new(200, 200, 200, 255);
    public static readonly Color White = new(255, 255, 255, 255);
    // Общий множитель размера текста: все размеры шрифта в коде задаются «как в макете», а уменьшаются здесь.
    public const float TextScale = 0.75f;
    static readonly Dictionary<string, float> hover = new(); // плавность подсветки у каждой кнопки

    public static Color WithAlpha(Color c, float a) => new(c.R, c.G, c.B, (int)(c.A * Math.Clamp(a, 0, 1)));

    public static void Text(string s, float x, float y, float size, Color c) =>
        Raylib.DrawTextEx(Engine.Font, s, new Vector2(x, y), size * TextScale, 1, c);

    public static Vector2 Measure(string s, float size) => Raylib.MeasureTextEx(Engine.Font, s, size * TextScale, 1);

    // Прямоугольник с острыми углами и тонкой бирюзовой рамкой.
    public static void Box(Rectangle r, Color fill, float alpha = 1)
    {
        Raylib.DrawRectangleRec(r, WithAlpha(fill, alpha));
        Raylib.DrawRectangleLinesEx(r, 1, WithAlpha(new Color(0, 220, 200, 90), alpha));
    }

    static string? dragging; // какой ползунок сейчас тянут

    // Ползунок 0..1 с шагом 5%. Возвращает true, если значение изменилось.
    public static bool Slider(string label, Rectangle r, ref float value)
    {
        var track = new Rectangle(r.X + r.Width * 0.45f, r.Y + r.Height / 2 - 4, r.Width * 0.40f, 8);
        var hit = new Rectangle(track.X - 14, r.Y, track.Width + 28, r.Height);
        Vector2 mouse = Raylib.GetMousePosition();
        if (!ScreenManager.Busy && Raylib.IsMouseButtonPressed(MouseButton.Left) && Raylib.CheckCollisionPointRec(mouse, hit)) dragging = label;
        if (!Raylib.IsMouseButtonDown(MouseButton.Left)) dragging = null;

        bool changed = false;
        if (dragging == label)
        {
            float v = MathF.Round(Math.Clamp((mouse.X - track.X) / track.Width, 0, 1) * 20) / 20;
            changed = v != value;
            value = v;
        }

        Text(label, r.X, r.Y + (r.Height - 30 * TextScale) / 2, 30, White);
        Raylib.DrawRectangleRec(track, new Color(255, 255, 255, 50));
        Raylib.DrawRectangle((int)track.X, (int)track.Y, (int)(track.Width * value), 8, Teal);
        Raylib.DrawRectangle((int)(track.X + track.Width * value) - 8, (int)(r.Y + r.Height / 2 - 20), 16, 40, dragging == label ? White : Teal);
        Text($"{(int)MathF.Round(value * 100)}%", track.X + track.Width + 36, r.Y + (r.Height - 30 * TextScale) / 2, 30, Gray);
        return changed;
    }

    // Переключатель «вкл/выкл» в строке. Возвращает true, если значение изменилось.
    public static bool Toggle(string label, Rectangle r, ref bool value)
    {
        bool over = !ScreenManager.Busy && Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), r);
        Text(label, r.X, r.Y + (r.Height - 30 * TextScale) / 2, 30, White);
        var box = new Rectangle(r.X + r.Width * 0.45f, r.Y + r.Height / 2 - 24, 150, 48);
        Raylib.DrawRectangleRec(box, value ? new Color(0, 220, 200, 90) : new Color(255, 255, 255, over ? 40 : 25));
        Raylib.DrawRectangleLinesEx(box, 1, value ? Teal : Gray);
        string state = value ? "ВКЛ" : "ВЫКЛ";
        Text(state, box.X + (box.Width - Measure(state, 28).X) / 2, box.Y + (box.Height - 28 * TextScale) / 2, 28, value ? Teal : Gray);
        if (!over || !Raylib.IsMouseButtonReleased(MouseButton.Left)) return false;
        value = !value;
        return true;
    }

    // Кнопка: рисует себя и возвращает true в момент отпускания мыши.
    // enabled = false — когда поверх открыто окно; во время перехода между экранами ввод тоже заблокирован.
    public static bool Button(string label, Rectangle r, float size = 38, bool enabled = true)
    {
        bool over = enabled && !ScreenManager.Busy && Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), r);
        hover.TryGetValue(label, out float t);
        t = Math.Clamp(t + (over ? 1 : -1) * Raylib.GetFrameTime() / 0.12f, 0, 1);
        hover[label] = t;

        Raylib.DrawRectangleRec(r, new Color(0, 220, 200, (int)(45 * t)));
        Raylib.DrawRectangle((int)r.X, (int)r.Y, (int)(6 * t), (int)r.Height, Teal);
        Text(label, r.X + 36 + 9 * t, r.Y + (r.Height - size * TextScale) / 2, size, over ? Teal : White);
        return over && Raylib.IsMouseButtonReleased(MouseButton.Left);
    }
}

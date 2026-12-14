using CryoSector.Core;
using CryoSector.Data;
using Raylib_cs;

namespace CryoSector.UI;

// Содержимое окна «Настройки»: громкость, режим экрана, снег. Изменения сохраняются в settings.json,
// когда игрок отпускает мышь (чтобы не писать файл на каждый кадр перетаскивания).
public static class SettingsPanel
{
    const float RowHeight = 78;
    static bool dirty;

    public static void Frame(Rectangle area)
    {
        var s = Settings.Current;
        Rectangle Row(int i) => new(area.X, area.Y + i * RowHeight, area.Width, RowHeight - 8);

        float music = s.MusicVolume, sfx = s.SfxVolume; // свойство нельзя передать по ref, поэтому через локальные копии
        if (Ui.Slider("Музыка", Row(0), ref music)) { s.MusicVolume = music; dirty = true; }
        if (Ui.Slider("Звуковые эффекты", Row(1), ref sfx)) { s.SfxVolume = sfx; dirty = true; }

        bool fullscreen = s.Fullscreen;
        if (Ui.Toggle("Полный экран", Row(2), ref fullscreen)) { s.Fullscreen = fullscreen; Engine.ApplyScreenMode(); dirty = true; }

        bool snow = s.Snow;
        if (Ui.Toggle("Снег на заставке", Row(3), ref snow)) { s.Snow = snow; dirty = true; }

        if (dirty && !Raylib.IsMouseButtonDown(MouseButton.Left)) { Settings.Save(); dirty = false; }
    }
}

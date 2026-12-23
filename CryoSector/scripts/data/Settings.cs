using System.Text.Json;

namespace CryoSector.Data;

// Общие настройки на ПК (MECHANICS.md → «Настройки v1.0»). Хранятся в settings.json в каталоге пользователя.
public class Settings
{
    public float MusicVolume { get; set; } = 0.7f;
    public float SfxVolume { get; set; } = 0.7f;
    public bool Fullscreen { get; set; }
    public bool Snow { get; set; } = true;

    public static Settings Current { get; private set; } = new();
    static readonly string FilePath = Godot.ProjectSettings.GlobalizePath("user://settings.json");

    // Нет файла или он повреждён — работаем с настройками по умолчанию, игра не падает.
    public static void Load()
    {
        try
        {
            Current = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
            Current.MusicVolume = Math.Clamp(Current.MusicVolume, 0, 1);
            Current.SfxVolume = Math.Clamp(Current.SfxVolume, 0, 1);
        }
        catch (FileNotFoundException) { Current = new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Godot.GD.PushWarning(e.Message); Current = new(); }
    }

    public static void Save()
    {
        try
        {
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(Current));
            File.Move(FilePath + ".tmp", FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Godot.GD.PushWarning($"Не удалось сохранить настройки: {e.Message}"); }
    }
}

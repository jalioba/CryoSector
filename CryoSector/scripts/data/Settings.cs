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
        try { Current = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Current = new(); }
    }

    public static void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* настройки просто не сохранятся */ }
    }
}

using System.Text.Json;
using CryoSector.Logic;

namespace CryoSector.Data;

internal static class ResearchFile
{
    static readonly string Path = Godot.ProjectSettings.GlobalizePath("user://research.json");

    public static void Load(Session session)
    {
        if (!File.Exists(Path)) return;
        try
        {
            var names = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path)) ?? [];
            session.RestoreResearch(Technology.Tree.Keys.Where(k => names.Contains(k.ToString())));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Godot.GD.PushWarning($"Не удалось прочитать исследования: {e.Message}");
        }
    }

    public static bool Save(IEnumerable<Kind> kinds)
    {
        try
        {
            File.WriteAllText(Path + ".tmp", JsonSerializer.Serialize(kinds.Select(k => k.ToString())));
            File.Move(Path + ".tmp", Path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Godot.GD.PushWarning($"Не удалось сохранить исследования: {e.Message}");
            return false;
        }
    }
}

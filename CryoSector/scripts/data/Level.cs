using CryoSector.Logic;

namespace CryoSector.Data;

// Данные уровней I спутника (MECHANICS.md → «Карты и размещение базы», «Награды, артефакт и сложность»).
// Значения стартовых ресурсов — для «Нормального» режима. Названия сектора пока рабочие.
public enum LevelState { Locked, Available, Completed }

public record Level(int Number, string Name, int MapSize, string Exits, string Enemies, int Copper, int Iron)
{
    public LevelState State => Number != Session.SectorNumber ? LevelState.Locked :
        Profiles.Local.Progress?.Completed == true ? LevelState.Completed : LevelState.Available;

    public static readonly Level[] All =
    {
        new(Session.SectorNumber, $"Сектор {Session.SectorNumber}", Session.Size, "1 × S", "Ползун, Роевик", Session.StartingCopper, Session.StartingIron),
        new(2, "Сектор 2", 140, "2 × S", "+ Голем",                           200, 60),
        new(3, "Сектор 3", 180, "3 × S", "+ Плевун",                          250, 100),
        new(4, "Сектор 4", 220, "3 × S и 1 × B", "Все виды и Ледяной Титан в финале", 300, 150),
    };
}

namespace CryoSector.Data;

// Данные уровней I спутника (MECHANICS.md → «Карты и размещение базы», «Награды, артефакт и сложность»).
// Значения стартовых ресурсов — для «Нормального» режима. Названия сектора пока рабочие.
public enum LevelState { Locked, Available, Completed }

public record Level(int Number, string Name, int MapSize, string Exits, int Waves, string Enemies, int Copper, int Iron)
{
    // Состояние уровня потом придёт из SQLite (v0.8); пока открыт только первый.
    public LevelState State { get; set; } = Number == 1 ? LevelState.Available : LevelState.Locked;

    public static readonly Level[] All =
    {
        new(1, "Сектор 1", 100, "1 × S",         10, "Ползун, Роевик",                    120, 30),
        new(2, "Сектор 2", 140, "2 × S",         10, "+ Голем",                           200, 60),
        new(3, "Сектор 3", 180, "3 × S",         10, "+ Плевун",                          250, 100),
        new(4, "Сектор 4", 220, "3 × S и 1 × B", 10, "Все виды и Ледяной Титан в финале", 300, 150),
    };
}

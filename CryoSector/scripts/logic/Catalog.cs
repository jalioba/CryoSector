using System.Numerics;
using System.Text.Json;
using static CryoSector.Logic.Ore;
using static CryoSector.Logic.Kind;

namespace CryoSector.Logic;

public readonly record struct Cell(int X, int Y)
{
    public Vector2 Center => new(X + .5f, Y + .5f);
    public Cell Next(int d) => (d & 3) switch { 0 => new(X + 1, Y), 1 => new(X, Y + 1), 2 => new(X - 1, Y), _ => new(X, Y - 1) };
    public static Cell At(Vector2 p) => new((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));
    public IEnumerable<Cell> Area(int size)
    {
        for (int y = Y; y < Y + size; y++)
        for (int x = X; x < X + size; x++)
            yield return new(x, y);
    }
}

public static class Ore
{
    public const int Copper = 0, Iron = 1, Coal = 2, Sulfur = 3, Tin = 4, Aluminum = 5, Crystal = 6, Bronze = 7;
    public const string Symbols = "MFCUTAK";
    public static readonly string[] Names = ["Медь", "Железо", "Уголь", "Сера", "Олово", "Алюминий", "Кристалл", "Бронза"];
    public static int[] Price(int copper = 0, int iron = 0, int bronze = 0, int aluminum = 0, int tin = 0, int crystal = 0)
        => [copper, iron, 0, 0, tin, aluminum, crystal, bronze];
}

public enum Kind
{
    Hub, Belt, Fast, Cross, Split, Router, Filter, Sorter,
    Cannon, Scatter, Rapid, Flame, Laser, Mortar, Missile, CopperWall, IronWall, BronzeWall,
    Buffer, Small, Medium, Large, Drill1, Drill2, Drill3, Furnace,
    Pole, Solar, Burner, Wind, Geo, Battery, Bank, Mender
}

public record Spec(string Name, int Size, int Life, int[] Cost, int Watts = 0, int Capacity = 0, int Range = 0);
public record Wave(int Crawlers, int Swarm, double Delay);
public record Balance(int Preparation, int Interval, int CoreRadius, int BuildRadius, double[] Values, int[][] Weather);

public static class Catalog
{
    public static string PathOf(string file) => Path.Combine(AppContext.BaseDirectory, "assets", "sector", file);
    static T Read<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllText(PathOf(file)))!;
    public static readonly Balance Rules = Read<Balance>("balance.json");
    public static readonly Wave[] Waves = Read<Wave[]>("waves.json");
    public static readonly string[] Skies = ["Штиль", "Ветер", "Облачно", "Снегопад", "Метель"];
    public static readonly Dictionary<Kind, Spec> All = new()
    {
        [Hub] = new("Ядро", 3, 2000, Price(), 0, 480),
        [Belt] = new("Конвейер I", 1, 40, Price(1)),
        [Fast] = new("Конвейер II", 1, 70, Price(aluminum: 1)),
        [Cross] = new("Перекрёсток", 1, 60, Price(2)),
        [Split] = new("Разветвитель", 1, 70, Price(3)),
        [Router] = new("Распределитель", 1, 90, Price(4, 2)),
        [Filter] = new("Фильтр", 1, 80, Price(3, 2)),
        [Sorter] = new("Сортировщик", 1, 100, Price(5, 3, tin: 1)),
        [Cannon] = new("Базовая", 1, 200, Price(20), Range: 5),
        [Scatter] = new("Дробовая", 2, 350, Price(30, 10), Range: 4),
        [Rapid] = new("Пулемётная", 2, 400, Price(35, 15), Range: 6),
        [Flame] = new("Огнемётная", 2, 400, Price(30, 15, 5), Range: 4),
        [Laser] = new("Лазерная", 2, 450, Price(40, aluminum: 20, crystal: 5), 30, Range: 8),
        [Mortar] = new("Миномётная", 3, 550, Price(40, 25, 10), Range: 10),
        [Missile] = new("Ракетная", 3, 600, Price(50, 30, 15, 10), Range: 12),
        [CopperWall] = new("Медная стена", 1, 300, Price(4)),
        [IronWall] = new("Железная стена", 1, 450, Price(0, 4)),
        [BronzeWall] = new("Бронзовая стена", 1, 500, Price(bronze: 2)),
        [Kind.Buffer] = new("Буфер", 2, 200, Price(12, 5), 0, 200),
        [Small] = new("Малый склад", 2, 250, Price(20, 10), 0, 100),
        [Medium] = new("Средний склад", 3, 500, Price(40, 20, 4), 0, 250),
        [Large] = new("Большой склад", 4, 900, Price(70, 40, 12), 0, 500),
        [Drill1] = new("Бур I", 2, 200, Price(10), 5),
        [Drill2] = new("Бур II", 2, 450, Price(20, 10), 10),
        [Drill3] = new("Бур III", 2, 900, Price(30, 20, 6, 8), 20),
        [Furnace] = new("Плавильня", 3, 400, Price(20, 15), 15),
        [Pole] = new("Столб ЛЭП", 1, 150, Price(3)),
        [Solar] = new("Солнечная панель", 2, 150, Price(12, aluminum: 4)),
        [Burner] = new("Угольный генератор", 2, 350, Price(20, 15)),
        [Wind] = new("Ветрогенератор", 3, 300, Price(20, 15, aluminum: 8)),
        [Geo] = new("Геотермальный", 3, 650, Price(40, 30, 12, 12)),
        [Battery] = new("Аккумулятор", 2, 250, Price(15, 10)),
        [Mender] = new("Ремонтник", 2, 250, Price(20, 10), 15, Range: 6),
        [Bank] = new("Большая батарея", 3, 600, Price(40, 25, 6, 6))
    };
}

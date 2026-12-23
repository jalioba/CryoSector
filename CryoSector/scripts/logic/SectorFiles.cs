using System.Text.Json;

namespace CryoSector.Logic;

public sealed class InvalidMapException(string message, Exception? cause = null) : Exception(message, cause);

internal static class SectorFiles
{
    static T Read<T>(Func<string, string> path, string file, Func<string, T> parse)
    {
        try { return parse(path(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new InvalidMapException($"Не удалось загрузить {file}. Проверьте наличие файла, доступ и формат.", e);
        }
    }

    public static string[] Lines(Func<string, string> path, string file) => Read(path, file, File.ReadAllLines);

    public static Wave[] Waves(Func<string, string> path, Balance rules, Difficulty mode = Difficulty.Normal)
    {
        var waves = Read(path, "waves.json", p => JsonSerializer.Deserialize<Wave[]>(File.ReadAllText(p)));
        if (waves is not { Length: > 0 }) throw new InvalidMapException("В waves.json нет волн.");
        // Carry hundredths of an enemy forward so rounding does not bias the sector total.
        int carry = 0;
        for (int i = 0; i < waves.Length; i++)
        {
            var w = waves[i];
            if (w == null || w.Crawlers < 0 || w.Swarm < 0 ||
                w.Crawlers + (long)w.Swarm is <= 0 or > Session.Size * Session.Size ||
                w.Delay < 0 || !double.IsFinite(w.Delay))
                throw new InvalidMapException($"Проверьте состав и интервал волны {i + 1} в waves.json.");
            int original = w.Crawlers + w.Swarm;
            int scaled = original * (int)mode + carry;
            int count = Math.Max(1, (scaled + 50) / 100);
            carry = Math.Max(-50, scaled - count * 100);
            if (count > Session.Size * Session.Size)
                throw new InvalidMapException($"Слишком много врагов в волне {i + 1} на сложности «{mode.Title()}».");
            int swarm = (count * w.Swarm + original / 2) / original;
            waves[i] = new Wave(count - swarm, swarm, w.Delay);
            long start = rules.Preparation + (long)i * rules.Interval;
            double delay = Math.Round((count - 1) * w.Delay * Session.Rate);
            if (start > int.MaxValue / Session.Rate || start * Session.Rate + delay > int.MaxValue)
                throw new InvalidMapException($"Волна {i + 1} выходит за пределы игрового времени.");
        }
        return waves;
    }

    public static Balance Balance(Func<string, string> path)
    {
        var rules = Read(path, "balance.json", p => JsonSerializer.Deserialize<Balance>(File.ReadAllText(p)));
        if (rules == null || rules.Preparation < 0 || rules.Interval <= 0 || rules.CoreRadius < 0 ||
            rules.BuildRadius < 0 || !float.IsFinite(rules.BuildRadius) ||
            rules.Values?.Length != Ore.Names.Length || rules.Values.Any(x => x <= 0 || !double.IsFinite(x)) ||
            rules.Weather is not { Length: > 0 })
            throw new InvalidMapException("В balance.json проверьте параметры волн, ресурсов и погоды.");
        int last = -1;
        foreach (var row in rules.Weather)
        {
            if (row is not [int time, int sky] || time <= last || time > int.MaxValue / Session.Rate || last < 0 && time != 0 ||
                sky < 0 || sky >= Catalog.Skies.Length)
                throw new InvalidMapException("В balance.json проверьте время и тип погоды.");
            last = time;
        }
        return rules;
    }
}

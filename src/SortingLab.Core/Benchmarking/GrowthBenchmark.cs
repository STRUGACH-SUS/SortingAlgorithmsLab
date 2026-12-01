namespace SortingLab.Core.Benchmarking;

/// <summary>
/// Время одного алгоритма на одном размере входа.
/// </summary>
public sealed record AlgorithmTiming(
    string Id,
    string Name,
    string Complexity,
    double MedianMs,
    double MinMs);

/// <summary>
/// Строка эксперимента: размер входа и времена всех алгоритмов.
/// </summary>
public sealed record GrowthBenchmarkRow(int Size, IReadOnlyList<AlgorithmTiming> Timings);

/// <summary>
/// Результат серии замеров времени для построения графика сложности.
/// </summary>
public sealed record GrowthBenchmarkReport(
    IReadOnlyList<GrowthBenchmarkRow> Rows,
    int Repeats,
    int Seed,
    DateTimeOffset CompletedAt);

/// <summary>
/// Прогресс экспериментов по росту размера входа.
/// </summary>
public sealed record GrowthBenchmarkProgress(
    int CompletedSteps,
    int TotalSteps,
    int Size,
    string Stage);

internal static class GrowthBenchmarkMath
{
    public static double Median(IReadOnlyList<double> values)
    {
        var copy = values.OrderBy(value => value).ToArray();
        var middle = copy.Length / 2;
        return copy.Length % 2 == 0
            ? (copy[middle - 1] + copy[middle]) / 2
            : copy[middle];
    }

    /// <summary>
    /// Короткая запись сложности для легенды графика: "O(n log n)" вместо
    /// полного описания вида "O(n log n) сравнений и файлового ввода-вывода".
    /// </summary>
    public static string Notation(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        // Берём последнюю запись: в описаниях вида «лучшее O(n); худшее O(n²)»
        // для графика важна именно худшая оценка.
        var start = text.LastIndexOf("O(", StringComparison.Ordinal);
        if (start < 0)
        {
            return text;
        }

        var end = text.IndexOf(')', start);
        return end < 0 ? text[start..] : text[start..(end + 1)];
    }
}

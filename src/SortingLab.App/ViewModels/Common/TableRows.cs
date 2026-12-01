using SortingLab.Core.Benchmarking;

namespace SortingLab.App.ViewModels.Common;

public sealed record FrequencyRowViewModel(string Word, int Count, double Percent)
{
    public string CountText => Count.ToString();
    public string PercentText => $"{Percent:0.0}%";
}

public sealed record BenchmarkRowViewModel(
    int WordCount,
    double QuickSortMs,
    double RadixSortMs,
    double QuickSortMinMs,
    double RadixSortMinMs)
{
    public string WordCountText => WordCount.ToString("N0");

    public string QuickSortText => QuickSortMs < 1
        ? $"{QuickSortMs * 1000:0} мкс"
        : $"{QuickSortMs:0.000} мс";

    public string RadixSortText => RadixSortMs < 1
        ? $"{RadixSortMs * 1000:0} мкс"
        : $"{RadixSortMs:0.000} мс";

    public string RatioText => QuickSortMs <= 0.000001 || RadixSortMs <= 0.000001
        ? "—"
        : $"×{QuickSortMs / RadixSortMs:0.00}";
}

/// <summary>
/// Строка таблицы экспериментов по росту размера входа.
/// Колонки фиксированы порядком алгоритмов в соответствующем задании.
/// </summary>
public sealed record GrowthBenchmarkRowViewModel(int Size, IReadOnlyList<AlgorithmTiming> Timings)
{
    public string SizeText => Size.ToString("N0");

    public string FirstText => Format(0);

    public string SecondText => Format(1);

    public string ThirdText => Format(2);

    public string FourthText => Format(3);

    public static string FormatMs(double milliseconds) => milliseconds < 1
        ? $"{milliseconds * 1000:0} мкс"
        : $"{milliseconds:0.000} мс";

    private string Format(int index) =>
        Timings.Count > index ? FormatMs(Timings[index].MedianMs) : "—";
}

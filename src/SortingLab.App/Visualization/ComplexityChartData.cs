namespace SortingLab.App.Visualization;

/// <summary>
/// Точка графика временной сложности: размер входа и измеренное время.
/// </summary>
public readonly record struct ComplexityPoint(double Size, double ValueMs);

/// <summary>
/// Серия графика: алгоритм (или режим), его сложность и замеры.
/// </summary>
public sealed record ComplexitySeries(
    string Name,
    string Complexity,
    IReadOnlyList<ComplexityPoint> Points,
    int ColorIndex)
{
    public string LegendText => string.IsNullOrWhiteSpace(Complexity)
        ? Name
        : $"{Name} · {Complexity}";
}

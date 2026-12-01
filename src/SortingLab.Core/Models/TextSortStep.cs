using SortingLab.Core.Models;

namespace SortingLab.Core.Models;

public enum TextStepKind
{
    Initial,
    Range,
    Pivot,
    Compare,
    Swap,
    SetValue,
    RadixPass,
    RadixPlace,
    RadixPassComplete,
    Completed
}

public sealed record TextBucketInfo(int Index, string Label, int Count);

public sealed record TextSortStep : DemoStep
{
    public TextStepKind Kind { get; init; }

    public IReadOnlyList<int> Indices { get; init; } = Array.Empty<int>();

    public IReadOnlyList<string> Values { get; init; } = Array.Empty<string>();

    public int? RangeStart { get; init; }

    public int? RangeEnd { get; init; }

    public int? PivotIndex { get; init; }

    public string? PivotValue { get; init; }

    public int? CurrentPosition { get; init; }

    public int? PassNumber { get; init; }

    public int? CharacterPosition { get; init; }

    public int? BucketIndex { get; init; }

    public string? BucketLabel { get; init; }

    public int? OutputIndex { get; init; }

    public IReadOnlyList<TextBucketInfo>? Buckets { get; init; }

    public string[]? Snapshot { get; init; }

    public double ElapsedMilliseconds { get; init; }

    public override bool IsInitial => Kind == TextStepKind.Initial;

    public override bool IsCompleted => Kind == TextStepKind.Completed;

    public override string KindLabel => Kind switch
    {
        TextStepKind.Initial => "Исходные слова",
        TextStepKind.Range => "Диапазон",
        TextStepKind.Pivot => "Опорный элемент",
        TextStepKind.Compare => "Сравнение",
        TextStepKind.Swap => "Перестановка",
        TextStepKind.SetValue => "Перенос слова",
        TextStepKind.RadixPass => "Разряд",
        TextStepKind.RadixPlace => "Корзина",
        TextStepKind.RadixPassComplete => "Разряд завершён",
        TextStepKind.Completed => "Сортировка завершена",
        _ => "Операция"
    };

    public override string Details
    {
        get
        {
            if (Kind is TextStepKind.Compare or TextStepKind.Swap)
            {
                return string.Join(" ↔ ", Values);
            }

            if (Kind == TextStepKind.Pivot)
            {
                return $"Опорное слово: «{PivotValue}»";
            }

            if (Kind == TextStepKind.Range && RangeStart is not null && RangeEnd is not null)
            {
                return $"Диапазон [{RangeStart}–{RangeEnd}]";
            }

            if (Kind is TextStepKind.RadixPass or TextStepKind.RadixPlace or TextStepKind.RadixPassComplete)
            {
                return $"Разряд: {CharacterPosition ?? 0}; корзина: {BucketLabel ?? "—"}";
            }

            if (Kind == TextStepKind.SetValue)
            {
                return string.Join(", ", Indices.Select((index, position) =>
                    position < Values.Count ? $"[{index}] = {Values[position]}" : $"[{index}]"));
            }

            return Snapshot is null ? string.Empty : $"Слов: {Snapshot.Length}";
        }
    }
}

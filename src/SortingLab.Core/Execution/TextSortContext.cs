using System.Diagnostics;
using SortingLab.Core.Models;

namespace SortingLab.Core.Execution;

/// <summary>
/// Контекст пошаговой визуализации текстовых алгоритмов.
/// </summary>
public sealed class TextSortContext
{
    private readonly Action<TextSortStep>? _sink;
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private int _stepNumber;

    public TextSortContext(Action<TextSortStep>? sink)
    {
        _sink = sink;
    }

    public void Initial(string[] words) =>
        Emit(new TextSortStep
        {
            Kind = TextStepKind.Initial,
            Title = "Исходные слова",
            Explanation = $"Получено слов: {words.Length}. Начинаем пошаговую сортировку.",
            Snapshot = (string[])words.Clone()
        });

    public void Range(int start, int end, int depth) =>
        Emit(new TextSortStep
        {
            Kind = TextStepKind.Range,
            Title = "Текущий диапазон",
            Explanation = $"Рассматриваем диапазон слов [{start}–{end}] на уровне рекурсии {depth}.",
            RangeStart = start,
            RangeEnd = end
        });

    public void Pivot(int index, string value) =>
        Emit(new TextSortStep
        {
            Kind = TextStepKind.Pivot,
            Title = "Выбран опорный элемент",
            Explanation = $"Опорное слово — «{value}». Слова меньше него пойдут влево, больше — вправо.",
            PivotIndex = index,
            PivotValue = value,
            Indices = new[] { index },
            Values = new[] { value }
        });

    public void Compare(int left, int right, string leftValue, string rightValue) =>
        Emit(new TextSortStep
        {
            Kind = TextStepKind.Compare,
            Title = "Сравнение слов",
            Explanation = $"Сравниваем «{leftValue}» и «{rightValue}» в лексикографическом порядке.",
            Indices = new[] { left, right },
            Values = new[] { leftValue, rightValue }
        });

    public void Swap(int left, int right, string leftValue, string rightValue) =>
        Emit(new TextSortStep
        {
            Kind = TextStepKind.Swap,
            Title = "Перестановка слов",
            Explanation = $"Меняем местами «{leftValue}» и «{rightValue}».",
            Indices = new[] { left, right },
            Values = new[] { leftValue, rightValue }
        });

    public void SetValue(int index, string value, string explanation) =>
        Emit(new TextSortStep
        {
            Kind = TextStepKind.SetValue,
            Title = "Перенос слова",
            Explanation = explanation,
            Indices = new[] { index },
            Values = new[] { value },
            CurrentPosition = index
        });

    public void RadixPass(
        int pass,
        int characterPosition,
        int maxLength,
        IReadOnlyList<TextBucketInfo> buckets) =>
        Emit(new TextSortStep
        {
            Kind = TextStepKind.RadixPass,
            Title = $"Разряд {pass}: позиция {characterPosition}",
            Explanation = $"Сортируем по символу с позиции {characterPosition} (считая с конца). Всего разрядов: {maxLength}.",
            PassNumber = pass,
            CharacterPosition = characterPosition,
            Buckets = buckets
        });

    public void RadixPlace(
        int pass,
        int characterPosition,
        int sourceIndex,
        int outputIndex,
        string word,
        int bucketIndex,
        string bucketLabel) =>
        Emit(new TextSortStep
        {
            Kind = TextStepKind.RadixPlace,
            Title = "Распределение по корзине",
            Explanation = $"Слово «{word}» относится к корзине «{bucketLabel}» и записывается в буфер на позицию {outputIndex}.",
            PassNumber = pass,
            CharacterPosition = characterPosition,
            Indices = new[] { sourceIndex },
            Values = new[] { word },
            OutputIndex = outputIndex,
            BucketIndex = bucketIndex,
            BucketLabel = bucketLabel
        });

    public void RadixPassComplete(int pass) =>
        Emit(new TextSortStep
        {
            Kind = TextStepKind.RadixPassComplete,
            Title = $"Разряд {pass} завершён",
            Explanation = "Буфер стал новым порядком слов. Переходим к следующему разряду.",
            PassNumber = pass
        });

    public void Complete(string[] sorted, string explanation)
    {
        _stopwatch.Stop();
        Emit(new TextSortStep
        {
            Kind = TextStepKind.Completed,
            Title = "Сортировка завершена",
            Explanation = explanation,
            Snapshot = (string[])sorted.Clone(),
            ElapsedMilliseconds = _stopwatch.Elapsed.TotalMilliseconds
        });
    }

    public void Emit(TextSortStep step)
    {
        if (_sink is null)
        {
            return;
        }

        var numbered = step with
        {
            Number = ++_stepNumber,
            Statistics = new OperationStatistics(ElapsedMilliseconds: _stopwatch.Elapsed.TotalMilliseconds)
        };
        _sink(numbered);
    }
}

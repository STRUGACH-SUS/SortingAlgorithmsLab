using SortingLab.Core.Abstractions;
using SortingLab.Core.Execution;
using SortingLab.Core.Models;

namespace SortingLab.Core.Algorithms.Text;

/// <summary>
/// LSD-поразрядная сортировка строк по кодовым единицам UTF-16.
/// Виртуальный терминатор 0 обеспечивает корректный порядок строк
/// переменной длины и совпадение с ординальным сравнением.
/// </summary>
public sealed class RadixSort : ITextSortAlgorithm
{
    private const int BucketCount = 65536 + 1;

    public AlgorithmDescriptor Descriptor { get; } = new(
        Id: "radix-sort",
        Name: "Radix Sort",
        Category: "Поразрядная сортировка",
        ShortDescription: "Устойчивая LSD-сортировка строк по символам UTF-16, от последнего разряда к первому.",
        Idea: "Каждый символ строки — разряд. Строки дополняются виртуальным нулевым символом, затем устойчиво сортируются подсчётом по каждому разряду справа налево.",
        Principle: "Для каждой позиции символа строится массив частот на 65 537 значений и выполняется устойчивое распределение. После прохода по всем позициям строки упорядочены лексикографически.",
        TimeComplexity: "O(d · (n + 65536)), где d — максимальная длина слова",
        SpaceComplexity: "O(n + 65536) дополнительной памяти",
        Features: "Поддерживает Unicode и строки переменной длины, не использует сравнение строк на каждом шаге.");

    public string[] Sort(
        IReadOnlyList<string> words,
        CancellationToken cancellationToken = default,
        Action<TextSortStep>? stepSink = null)
    {
        ArgumentNullException.ThrowIfNull(words);
        var source = words.ToArray();
        var context = new TextSortContext(stepSink);
        context.Initial(source);

        if (source.Length <= 1)
        {
            context.Complete(source, "Массив содержит не более одного слова и уже отсортирован.");
            return source;
        }

        var maxLength = 0;
        foreach (var word in source)
        {
            if (word.Length > maxLength)
            {
                maxLength = word.Length;
            }
        }

        if (maxLength == 0)
        {
            context.Complete(source, "Все слова пусты, сортировать нечего.");
            return source;
        }

        var buffer = new string[source.Length];
        var counts = new int[BucketCount];
        var current = source;
        var pass = 0;

        for (var position = maxLength - 1; position >= 0; position--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pass++;
            Array.Clear(counts, 0, counts.Length);

            foreach (var word in current)
            {
                var bucket = CharAt(word, position) + 1;
                counts[bucket]++;
            }

            var buckets = new List<TextBucketInfo>();
            for (var code = 0; code < 65536; code++)
            {
                if (counts[code + 1] > 0)
                {
                    buckets.Add(new TextBucketInfo(code, LabelFor(code), counts[code + 1]));
                }
            }

            context.RadixPass(pass, position, maxLength, buckets);

            for (var bucket = 1; bucket < counts.Length; bucket++)
            {
                counts[bucket] += counts[bucket - 1];
            }

            for (var sourceIndex = 0; sourceIndex < current.Length; sourceIndex++)
            {
                var word = current[sourceIndex];
                var code = CharAt(word, position);
                var outputIndex = counts[code]++;
                buffer[outputIndex] = word;
                context.RadixPlace(pass, position, sourceIndex, outputIndex, word, code, LabelFor(code));
            }

            context.RadixPassComplete(pass);
            (current, buffer) = (buffer, current);
        }

        context.Complete(current, "Radix Sort завершил сортировку слов.");
        return current;
    }

    private static string LabelFor(int code) =>
        code == 0 ? "конец" : ((char)code).ToString();

    private static int CharAt(string word, int position) =>
        position < word.Length ? word[position] : 0;
}

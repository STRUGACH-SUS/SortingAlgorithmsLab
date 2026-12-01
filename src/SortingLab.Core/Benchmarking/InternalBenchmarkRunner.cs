using System.Diagnostics;
using SortingLab.Core.Abstractions;
using SortingLab.Core.Algorithms.Internal;
using SortingLab.Core.Execution;
using SortingLab.Core.Models;

namespace SortingLab.Core.Benchmarking;

public sealed record InternalBenchmarkOptions(
    IReadOnlyList<int> Sizes,
    int Repeats = 3,
    int WarmupRuns = 1,
    int Seed = 2024);

/// <summary>
/// Замеры всех внутренних алгоритмов на массивах одинакового размера.
/// Массивы копируются из одного исходного набора, поэтому сравнение честное.
/// </summary>
public sealed class InternalBenchmarkRunner
{
    private static readonly (string Id, string Name, Func<IArraySortAlgorithm> Factory)[] Algorithms =
    {
        ("odd-even", "Odd-Even Sort", () => new OddEvenSort()),
        ("tournament", "Tournament Sort", () => new TournamentSort()),
        ("gnome", "Gnome Sort", () => new GnomeSort()),
        ("merge", "Merge Sort", () => new MergeSort())
    };

    public async Task<GrowthBenchmarkReport> RunAsync(
        InternalBenchmarkOptions options,
        IProgress<GrowthBenchmarkProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var sizes = options.Sizes
            .Where(size => size > 0)
            .Distinct()
            .OrderBy(size => size)
            .ToArray();
        if (sizes.Length == 0)
        {
            throw new ArgumentException("Не задан ни один положительный размер массива.", nameof(options));
        }

        var repeats = Math.Max(1, options.Repeats);
        var warmups = Math.Max(0, options.WarmupRuns);
        var rows = new List<GrowthBenchmarkRow>(sizes.Length);
        var totalSteps = sizes.Length * Algorithms.Length;
        var completedSteps = 0;

        foreach (var size in sizes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new GrowthBenchmarkProgress(completedSteps, totalSteps, size, "Генерация массива"));
            var source = Generate(size, options.Seed + size);
            var timings = new List<AlgorithmTiming>(Algorithms.Length);

            foreach (var (id, name, factory) in Algorithms)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var algorithm = factory();
                var complexity = GrowthBenchmarkMath.Notation(algorithm.Descriptor.TimeComplexity);

                for (var warmup = 0; warmup < warmups; warmup++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await algorithm.SortAsync(
                        (int[])source.Clone(),
                        NullStepSink<ArraySortStep>.Instance,
                        cancellationToken);
                }

                var times = new double[repeats];
                var stopwatch = new Stopwatch();
                for (var repeat = 0; repeat < repeats; repeat++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report(new GrowthBenchmarkProgress(
                        completedSteps,
                        totalSteps,
                        size,
                        $"{name}: замер {repeat + 1} из {repeats}"));

                    stopwatch.Restart();
                    var result = await algorithm.SortAsync(
                        (int[])source.Clone(),
                        NullStepSink<ArraySortStep>.Instance,
                        cancellationToken);
                    stopwatch.Stop();
                    times[repeat] = stopwatch.Elapsed.TotalMilliseconds;

                    if (!IsSorted(result.SortedValues))
                    {
                        throw new InvalidOperationException(
                            $"{name} вернул неупорядоченный массив на размере {size}.");
                    }
                }

                timings.Add(new AlgorithmTiming(
                    id,
                    name,
                    complexity,
                    GrowthBenchmarkMath.Median(times),
                    times.Min()));
                completedSteps++;
                progress?.Report(new GrowthBenchmarkProgress(completedSteps, totalSteps, size, $"{name}: готово"));
            }

            rows.Add(new GrowthBenchmarkRow(size, timings));
            await Task.Yield();
        }

        return new GrowthBenchmarkReport(rows, repeats, options.Seed, DateTimeOffset.Now);
    }

    private static int[] Generate(int size, int seed)
    {
        var random = new Random(seed);
        var values = new int[size];
        for (var index = 0; index < size; index++)
        {
            values[index] = random.Next(0, Math.Max(10, size * 4));
        }

        return values;
    }

    private static bool IsSorted(IReadOnlyList<int> values)
    {
        for (var index = 1; index < values.Count; index++)
        {
            if (values[index - 1] > values[index])
            {
                return false;
            }
        }

        return true;
    }
}

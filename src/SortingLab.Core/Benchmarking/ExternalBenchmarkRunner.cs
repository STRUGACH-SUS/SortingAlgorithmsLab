using System.Diagnostics;
using SortingLab.Core.Abstractions;
using SortingLab.Core.Algorithms.External;
using SortingLab.Core.Csv;
using SortingLab.Core.Execution;
using SortingLab.Core.Models;

namespace SortingLab.Core.Benchmarking;

public sealed record ExternalBenchmarkOptions(
    IReadOnlyList<int> Sizes,
    int Repeats = 3,
    int WarmupRuns = 1,
    int Seed = 2024);

/// <summary>
/// Замеры трёх режимов внешнего слияния на синтетических таблицах.
/// Каждый режим получает одинаковые записи, поэтому времена сравнимы.
/// </summary>
public sealed class ExternalBenchmarkRunner
{
    private static readonly ExternalMergeMode[] Modes =
    {
        ExternalMergeMode.Natural,
        ExternalMergeMode.Direct,
        ExternalMergeMode.Multiway
    };

    private static readonly string[] Headers = { "№", "Ключ", "Значение" };

    private static readonly SortKey SortKey = new(1, SortKeyType.Integer, SortDirection.Ascending);

    public async Task<GrowthBenchmarkReport> RunAsync(
        ExternalBenchmarkOptions options,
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
            throw new ArgumentException("Не задан ни один положительный размер таблицы.", nameof(options));
        }

        var repeats = Math.Max(1, options.Repeats);
        var warmups = Math.Max(0, options.WarmupRuns);
        var rows = new List<GrowthBenchmarkRow>(sizes.Length);
        var totalSteps = sizes.Length * Modes.Length;
        var completedSteps = 0;

        foreach (var size in sizes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new GrowthBenchmarkProgress(completedSteps, totalSteps, size, "Генерация записей"));
            var records = GenerateRecords(size, options.Seed + size);
            var timings = new List<AlgorithmTiming>(Modes.Length);

            foreach (var mode in Modes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var algorithm = new NaturalMergeSorter(mode);
                var name = algorithm.Descriptor.Name;
                var complexity = GrowthBenchmarkMath.Notation(algorithm.Descriptor.TimeComplexity);

                for (var warmup = 0; warmup < warmups; warmup++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await SortOnceAsync(algorithm, records, cancellationToken);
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
                    var result = await SortOnceAsync(algorithm, records, cancellationToken);
                    stopwatch.Stop();
                    times[repeat] = stopwatch.Elapsed.TotalMilliseconds;

                    if (result.SortedRecords.Count != records.Count || !IsSortedByKey(result.SortedRecords))
                    {
                        throw new InvalidOperationException(
                            $"{name} вернул некорректный результат на размере {size}.");
                    }
                }

                timings.Add(new AlgorithmTiming(
                    algorithm.Descriptor.Id,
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

    private static Task<ExternalSortResult> SortOnceAsync(
        NaturalMergeSorter algorithm,
        IReadOnlyList<CsvRecord> records,
        CancellationToken cancellationToken) =>
        algorithm.SortAsync(
            new ExternalSortRequest(Headers, records, SortKey),
            NullStepSink<ExternalSortStep>.Instance,
            cancellationToken);

    private static List<CsvRecord> GenerateRecords(int size, int seed)
    {
        var random = new Random(seed);
        var records = new List<CsvRecord>(size);
        for (var index = 0; index < size; index++)
        {
            var key = random.Next(0, Math.Max(10, size * 4));
            records.Add(new CsvRecord(index, new[]
            {
                (index + 1).ToString(),
                key.ToString(),
                $"value-{key:D6}"
            }));
        }

        return records;
    }

    private static bool IsSortedByKey(IReadOnlyList<CsvRecord> records)
    {
        var previous = int.MinValue;
        foreach (var record in records)
        {
            if (!int.TryParse(record.Field(1), out var value) || value < previous)
            {
                return false;
            }

            previous = value;
        }

        return true;
    }
}

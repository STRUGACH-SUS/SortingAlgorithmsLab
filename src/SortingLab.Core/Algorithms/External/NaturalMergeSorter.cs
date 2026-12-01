using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using SortingLab.Core.Abstractions;
using SortingLab.Core.Csv;
using SortingLab.Core.Execution;
using SortingLab.Core.Models;
using SortingLab.Core.Services;

namespace SortingLab.Core.Algorithms.External;

public enum ExternalMergeMode
{
    Natural,
    Direct,
    Multiway
}

/// <summary>
/// Внешнее слияние с реальными временными файлами.
/// Поддерживает естественное, прямое и трёхпутевое многопутевое слияние.
/// </summary>
public sealed class NaturalMergeSorter : IExternalSortAlgorithm
{
    private const int PreviewSize = 8;
    private readonly ExternalMergeMode _mode;
    private int _runCounter;
    private string _tempDirectory = string.Empty;

    public NaturalMergeSorter(ExternalMergeMode mode = ExternalMergeMode.Natural)
    {
        _mode = mode;
    }

    public AlgorithmDescriptor Descriptor => _mode switch
    {
        ExternalMergeMode.Direct => DirectDescriptor,
        ExternalMergeMode.Multiway => MultiwayDescriptor,
        _ => NaturalDescriptor
    };

    public static AlgorithmDescriptor NaturalDescriptor { get; } = new(
        Id: "natural-merge-external",
        Name: "Natural Merge Sort",
        Category: "Внешняя сортировка",
        ShortDescription: "Естественное слияние: упорядоченные серии находятся в файле и попарно сливаются во временные файлы.",
        Idea: "Файл читается последовательно, из уже упорядоченных участков формируются естественные серии. Затем серии попарно сливаются, пока не останется одна.",
        Principle: "Каждая серия хранится в отдельном временном файле. При слиянии сравниваются текущие записи двух серий; меньшая запись пишется в новый файл. При равенстве выбирается левая запись — сортировка устойчива.",
        TimeComplexity: "O(n log R) сравнений и файлового ввода-вывода, где R — число естественных серий",
        SpaceComplexity: "O(1) записей в буферах слияния; метаданные серий",
        Features: "Устойчива, использует уже существующий порядок, не изменяет исходный CSV, удаляет временные файлы после работы.");

    public static AlgorithmDescriptor DirectDescriptor { get; } = new(
        Id: "direct-merge-external",
        Name: "Direct Merge Sort",
        Category: "Внешняя сортировка",
        ShortDescription: "Прямое слияние: файл принудительно делится на серии по одной записи, затем серии попарно сливаются.",
        Idea: "Прямое слияние не ищет готовые упорядоченные участки. Каждая запись сначала становится отдельной серией, после чего соседние серии последовательно сливаются в файлах.",
        Principle: "Серии из одной записи попарно сливаются во временные файлы. Количество серий уменьшается на каждом проходе, пока не останется одна.",
        TimeComplexity: "O(n log n) сравнений и файлового ввода-вывода",
        SpaceComplexity: "O(1) записей в буферах слияния; серии хранятся в файлах",
        Features: "Устойчива, не зависит от исходного порядка, использует реальные временные файлы.");

    public static AlgorithmDescriptor MultiwayDescriptor { get; } = new(
        Id: "multiway-merge-external",
        Name: "Multiway Merge Sort",
        Category: "Внешняя сортировка",
        ShortDescription: "Трёхпутевое слияние: одновременно сливаются три естественные серии, из голов выбирается минимальная запись.",
        Idea: "Файл разбивается на естественные серии, после чего группы из трёх серий сливаются за один проход. Это уменьшает число проходов по файлам.",
        Principle: "Для каждой группы из трёх серий одновременно читаются три текущие записи. Минимальная из них пишется в результат; при равенстве выбирается самая левая серия — устойчивость сохраняется.",
        TimeComplexity: "O(n log₃ R) сравнений и файлового ввода-вывода",
        SpaceComplexity: "O(1) записей в буферах слияния; метаданные серий",
        Features: "Устойчива, уменьшает число проходов по сравнению с попарным слиянием, использует реальные файлы.");

    private int GroupSize => _mode == ExternalMergeMode.Multiway ? 3 : 2;

    public async Task<ExternalSortResult> SortAsync(
        ExternalSortRequest request,
        IStepSink<ExternalSortStep> stepSink,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);

        var comparer = new SortKeyComparer(
            request.SortKey.ColumnIndex,
            request.SortKey.Type,
            request.SortKey.Direction);

        var validationErrors = comparer.Validate(request.Records);
        if (validationErrors.Count > 0)
        {
            var details = string.Join(" ", validationErrors.Take(3).Select(error => error.Message));
            throw new CsvFormatException(
                $"В выбранном ключевом столбце есть некорректные значения. {details}" +
                (validationErrors.Count > 3 ? $" И ещё {validationErrors.Count - 3} ошибок." : string.Empty));
        }

        _runCounter = 0;
        _tempDirectory = TempDirectoryManager.CreateSessionDirectory(request.WorkingRoot);
        var context = new ExternalSortContext(stepSink);
        var keyName = request.Headers[request.SortKey.ColumnIndex];
        var directionText = request.SortKey.Direction == SortDirection.Ascending ? "по возрастанию" : "по убыванию";

        try
        {
            await context.EmitAsync(new ExternalSortStep
            {
                Kind = ExternalStepKind.Initial,
                Title = "Исходная таблица",
                Explanation = $"{Descriptor.Name}: записей {request.Records.Count}. Ключевой столбец: «{keyName}», сортировка {directionText}.",
                Runs = Array.Empty<ExternalRunInfo>(),
                PassNumber = 0
            }, cancellationToken);

            if (request.Records.Count == 0)
            {
                context.Stop();
                await context.EmitAsync(new ExternalSortStep
                {
                    Kind = ExternalStepKind.Completed,
                    Title = "Сортировка завершена",
                    Explanation = "Таблица пуста: сортировать нечего.",
                    Runs = Array.Empty<ExternalRunInfo>(),
                    FinalRecordIds = Array.Empty<int>()
                }, cancellationToken);
                return new ExternalSortResult(
                    Array.Empty<CsvRecord>(),
                    context.Statistics,
                    0,
                    0,
                    _tempDirectory);
            }

            var inputPath = Path.Combine(_tempDirectory, "input.jsonl");
            await WriteInputFileAsync(request.Records, inputPath, context, cancellationToken);
            await context.EmitAsync(new ExternalSortStep
            {
                Kind = ExternalStepKind.FileWrite,
                Title = "Рабочий файл создан",
                Explanation = $"Таблица записана во временный файл {Path.GetFileName(inputPath)}. Исходные данные не изменяются.",
                FileName = Path.GetFileName(inputPath)
            }, cancellationToken);

            var runs = _mode == ExternalMergeMode.Direct
                ? await DetectDirectRunsAsync(inputPath, comparer, context, cancellationToken)
                : await DetectRunsAsync(inputPath, comparer, context, cancellationToken);
            var initialRunCount = runs.Count;
            var passCount = 0;

            await context.EmitAsync(new ExternalSortStep
            {
                Kind = ExternalStepKind.RunsCompleted,
                Title = _mode == ExternalMergeMode.Direct
                    ? "Серии для прямого слияния созданы"
                    : "Естественные серии определены",
                Explanation = $"Найдено серий: {runs.Count}. " +
                              (runs.Count == 1
                                  ? "Весь файл уже образует одну упорядоченную серию, слияние не требуется."
                                  : _mode == ExternalMergeMode.Multiway
                                      ? "Теперь группы из трёх серий будут сливаться одновременно."
                                      : "Теперь соседние серии будут сливаться попарно."),
                Runs = runs.Select(run => run.ToInfo()).ToArray(),
                NextRuns = Array.Empty<ExternalRunInfo>(),
                PassNumber = 0
            }, cancellationToken);

            if (runs.Count > 1)
            {
                var pass = 1;
                while (runs.Count > 1)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var inputRuns = runs;
                    var nextRuns = new List<TempRun>();
                    var outputOffset = 0;

                    for (var index = 0; index < inputRuns.Count; index += GroupSize)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var group = inputRuns.Skip(index).Take(GroupSize).ToArray();
                        if (group.Length == 1)
                        {
                            var carried = group[0];
                            carried.StartIndex = outputOffset;
                            carried.EndIndex = outputOffset + carried.Count - 1;
                            outputOffset += carried.Count;
                            nextRuns.Add(carried);
                            await context.EmitAsync(new ExternalSortStep
                            {
                                Kind = ExternalStepKind.MergeCompleted,
                                Title = $"Серия #{carried.Number} перенесена",
                                Explanation = "Для этой серии не нашлось пары в текущем проходе, поэтому она переходит в следующий проход без изменений.",
                                Runs = inputRuns.Select(run => run.ToInfo()).ToArray(),
                                NextRuns = nextRuns.Select(run => run.ToInfo()).ToArray(),
                                TargetRunNumber = carried.Number,
                                PassNumber = pass
                            }, cancellationToken);
                            continue;
                        }

                        var merged = await MergeGroupAsync(
                            group,
                            pass,
                            outputOffset,
                            comparer,
                            context,
                            inputRuns,
                            nextRuns,
                            cancellationToken);

                        outputOffset += merged.Count;
                    }

                    runs = nextRuns;
                    passCount = pass;
                    await context.EmitAsync(new ExternalSortStep
                    {
                        Kind = ExternalStepKind.PassCompleted,
                        Title = $"Проход {pass} завершён",
                        Explanation = $"Получено серий: {runs.Count}. " +
                                      (runs.Count == 1
                                          ? "Осталась одна серия — сортировка завершена."
                                          : _mode == ExternalMergeMode.Multiway
                                              ? "Серии снова будут сливаться группами по три."
                                              : "Серии снова будут сливаться попарно."),
                        Runs = inputRuns.Select(run => run.ToInfo()).ToArray(),
                        NextRuns = runs.Select(run => run.ToInfo()).ToArray(),
                        PassNumber = pass
                    }, cancellationToken);

                    pass++;
                }
            }

            var sortedRecords = new List<CsvRecord>(request.Records.Count);
            var finalRun = runs[0];
            await foreach (var record in ReadTempRecordsAsync(finalRun.Path, cancellationToken))
            {
                context.CountRead();
                sortedRecords.Add(record);
            }

            if (sortedRecords.Count != request.Records.Count)
            {
                throw new InvalidDataException(
                    $"Внутренняя ошибка внешней сортировки: получено {sortedRecords.Count} записей вместо {request.Records.Count}.");
            }

            context.Stop();
            await context.EmitAsync(new ExternalSortStep
            {
                Kind = ExternalStepKind.Completed,
                Title = "Сортировка завершена",
                Explanation = $"Отсортировано записей: {sortedRecords.Count}. Исходные записи сохранены полностью, включая все столбцы.",
                Runs = runs.Select(run => run.ToInfo()).ToArray(),
                FinalRecordIds = sortedRecords.Select(record => record.Id).ToArray(),
                PassNumber = 0
            }, cancellationToken);

            return new ExternalSortResult(
                sortedRecords,
                context.Statistics,
                initialRunCount,
                passCount,
                _tempDirectory);
        }
        finally
        {
            TempDirectoryManager.TryDelete(_tempDirectory);
        }
    }

    private static void ValidateRequest(ExternalSortRequest request)
    {
        if (request.Headers.Count == 0)
        {
            throw new CsvFormatException("В таблице нет столбцов.");
        }

        if (request.SortKey.ColumnIndex < 0 || request.SortKey.ColumnIndex >= request.Headers.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Выбранный ключевой столбец отсутствует в таблице.");
        }

        foreach (var record in request.Records)
        {
            if (record.Fields.Count != request.Headers.Count)
            {
                throw new CsvFormatException(
                    $"Запись #{record.Id} содержит {record.Fields.Count} значений, а столбцов — {request.Headers.Count}.");
            }
        }
    }

    private static async Task WriteInputFileAsync(
        IReadOnlyList<CsvRecord> records,
        string path,
        ExternalSortContext context,
        CancellationToken cancellationToken)
    {
        await using var writer = CreateWriter(path);
        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WriteTempRecordAsync(writer, record, cancellationToken);
            context.CountWrite();
        }

        await writer.FlushAsync(cancellationToken);
    }

    private async Task<List<TempRun>> DetectRunsAsync(
        string inputPath,
        SortKeyComparer comparer,
        ExternalSortContext context,
        CancellationToken cancellationToken)
    {
        var runs = new List<TempRun>();
        TempRun? currentRun = null;
        CsvRecord? previous = null;
        var position = 0;

        await context.EmitAsync(new ExternalSortStep
        {
            Kind = ExternalStepKind.Scan,
            Title = "Поиск естественных серий",
            Explanation = "Читаем рабочий файл по порядку и ищем уже упорядоченные участки.",
            Runs = Array.Empty<ExternalRunInfo>(),
            PassNumber = 0
        }, cancellationToken);

        await foreach (var record in ReadTempRecordsAsync(inputPath, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            context.CountRead();

            if (currentRun is null)
            {
                currentRun = StartRun(position, record, comparer);
            }
            else if (previous is not null && comparer.Compare(previous, record) > 0)
            {
                await FinishRunAsync(currentRun, runs, context, cancellationToken);
                currentRun = StartRun(position, record, comparer);
            }

            await WriteRunRecordAsync(currentRun!, record, comparer, context, cancellationToken);
            previous = record;
            position++;
        }

        if (currentRun is not null)
        {
            await FinishRunAsync(currentRun, runs, context, cancellationToken);
        }

        return runs;
    }

    private async Task<List<TempRun>> DetectDirectRunsAsync(
        string inputPath,
        SortKeyComparer comparer,
        ExternalSortContext context,
        CancellationToken cancellationToken)
    {
        var runs = new List<TempRun>();
        var position = 0;

        await context.EmitAsync(new ExternalSortStep
        {
            Kind = ExternalStepKind.Scan,
            Title = "Разбиение на серии",
            Explanation = "Прямое слияние не ищет готовый порядок: каждая запись становится отдельной начальной серией.",
            Runs = Array.Empty<ExternalRunInfo>(),
            NextRuns = Array.Empty<ExternalRunInfo>(),
            PassNumber = 0
        }, cancellationToken);

        await foreach (var record in ReadTempRecordsAsync(inputPath, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            context.CountRead();

            var run = StartRun(position, record, comparer);
            await WriteRunRecordAsync(run, record, comparer, context, cancellationToken);
            await FinishRunAsync(run, runs, context, cancellationToken);
            position++;
        }

        return runs;
    }

    private TempRun StartRun(int startIndex, CsvRecord firstRecord, SortKeyComparer comparer)
    {
        var number = ++_runCounter;
        var path = Path.Combine(_tempDirectory, $"run-{number:D4}.jsonl");
        var writer = CreateWriter(path);

        return new TempRun
        {
            Number = number,
            Path = path,
            Writer = writer,
            StartIndex = startIndex,
            EndIndex = startIndex,
            Count = 0,
            FirstKey = comparer.FormatKey(firstRecord),
            LastKey = comparer.FormatKey(firstRecord)
        };
    }

    private static async Task WriteRunRecordAsync(
        TempRun run,
        CsvRecord record,
        SortKeyComparer comparer,
        ExternalSortContext context,
        CancellationToken cancellationToken)
    {
        await WriteTempRecordAsync(run.Writer, record, cancellationToken);
        context.CountWrite();
        run.Count++;
        run.EndIndex = run.StartIndex + run.Count - 1;
        run.LastKey = comparer.FormatKey(record);
        if (run.PreviewRecordIds.Count < PreviewSize)
        {
            run.PreviewRecordIds.Add(record.Id);
        }
    }

    private static async Task FinishRunAsync(
        TempRun run,
        List<TempRun> runs,
        ExternalSortContext context,
        CancellationToken cancellationToken)
    {
        await run.Writer.FlushAsync(cancellationToken);
        await run.Writer.DisposeAsync();
        runs.Add(run);

        if (!context.IsTracing)
        {
            return;
        }

        await context.EmitAsync(new ExternalSortStep
        {
            Kind = ExternalStepKind.RunDetected,
            Title = $"Найдена серия #{run.Number}",
            Explanation = $"Серия #{run.Number}: записей {run.Count}, диапазон {run.StartIndex}–{run.EndIndex}, ключи от «{run.FirstKey}» до «{run.LastKey}».",
            Runs = runs.Select(item => item.ToInfo()).ToArray(),
            PassNumber = 0
        }, cancellationToken);
    }

    private async Task<TempRun> MergeGroupAsync(
        IReadOnlyList<TempRun> group,
        int pass,
        int outputOffset,
        SortKeyComparer comparer,
        ExternalSortContext context,
        IReadOnlyList<TempRun> allInputRuns,
        List<TempRun> completedOutputs,
        CancellationToken cancellationToken)
    {
        var number = ++_runCounter;
        var path = Path.Combine(_tempDirectory, $"run-{number:D4}.jsonl");
        var output = new TempRun
        {
            Number = number,
            Path = path,
            Writer = CreateWriter(path),
            StartIndex = outputOffset,
            EndIndex = outputOffset,
            FirstKey = "—",
            LastKey = "—"
        };

        var groupNumbers = group.Select(run => run.Number).ToArray();
        // Снимки всех входных серий нужны только визуализации: при замерах
        // они превращали бы линейный проход в квадратичный по памяти.
        var inputInfos = context.IsTracing
            ? allInputRuns.Select(run => run.ToInfo()).ToArray()
            : Array.Empty<ExternalRunInfo>();
        var outputInfos = context.IsTracing
            ? completedOutputs.Select(run => run.ToInfo()).ToArray()
            : Array.Empty<ExternalRunInfo>();

        await context.EmitAsync(new ExternalSortStep
        {
            Kind = ExternalStepKind.MergeStarted,
            Title = group.Count == 2
                ? $"Слияние серий #{group[0].Number} и #{group[1].Number}"
                : $"Слияние серий #{group[0].Number}, #{group[1].Number} и #{group[2].Number}",
            Explanation = $"Начинаем слияние {group.Count} серий. Результат пишется в файл run-{number:D4}.jsonl. " +
                          $"Вход: {string.Join(", ", group.Select(run => $"#{run.Number} ({run.Count} записей)"))}.",
            Runs = inputInfos,
            NextRuns = outputInfos,
            ActiveRunNumbers = groupNumbers,
            TargetRunNumber = number,
            LeftRunNumber = group[0].Number,
            RightRunNumber = group.Count > 1 ? group[1].Number : null,
            PassNumber = pass
        }, cancellationToken);

        var enumerators = new List<IAsyncEnumerator<CsvRecord>>();
        var heads = new CsvRecord?[group.Count];
        var outputIndex = 0;

        try
        {
            for (var index = 0; index < group.Count; index++)
            {
                var enumerator = ReadTempRecordsAsync(group[index].Path, cancellationToken)
                    .GetAsyncEnumerator(cancellationToken);
                enumerators.Add(enumerator);
                if (await enumerator.MoveNextAsync())
                {
                    heads[index] = enumerator.Current;
                    context.CountRead();
                }
            }

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var active = Enumerable.Range(0, group.Count)
                    .Where(index => heads[index] is not null)
                    .ToArray();
                if (active.Length == 0)
                {
                    break;
                }

                var chosen = active[0];
                if (active.Length > 1)
                {
                    for (var candidateIndex = 1; candidateIndex < active.Length; candidateIndex++)
                    {
                        var candidate = active[candidateIndex];
                        var leftRecord = heads[chosen]!;
                        var rightRecord = heads[candidate]!;
                        var comparison = comparer.Compare(leftRecord, rightRecord);
                        context.CountComparison();

                        var candidateKeys = active
                            .Select(index => comparer.FormatKey(heads[index]!))
                            .ToArray();
                        var candidateIds = active
                            .Select(index => heads[index]!.Id)
                            .ToArray();

                        await context.EmitAsync(new ExternalSortStep
                        {
                            Kind = ExternalStepKind.Compare,
                            Title = "Сравнение записей",
                            Explanation = comparison <= 0
                                ? $"Сравниваем головы серий. Ключ «{candidateKeys[Array.IndexOf(active, chosen)]}» не больше «{candidateKeys[candidateIndex]}», поэтому текущий кандидат остаётся."
                                : $"Сравниваем головы серий. Ключ «{candidateKeys[candidateIndex]}» меньше, поэтому новым кандидатом становится эта запись.",
                            LeftRecordId = leftRecord.Id,
                            RightRecordId = rightRecord.Id,
                            LeftKey = candidateKeys[Array.IndexOf(active, chosen)],
                            RightKey = candidateKeys[candidateIndex],
                            CandidateRecordIds = candidateIds,
                            CandidateKeys = candidateKeys,
                            LeftRunNumber = group[chosen].Number,
                            RightRunNumber = group[candidate].Number,
                            TargetRunNumber = number,
                            Runs = inputInfos,
                            NextRuns = outputInfos,
                            PassNumber = pass
                        }, cancellationToken);

                        if (comparison > 0)
                        {
                            chosen = candidate;
                        }
                    }
                }

                var chosenRecord = heads[chosen]!;
                var chosenKey = comparer.FormatKey(chosenRecord);
                var activeKeys = active
                    .Select(index => comparer.FormatKey(heads[index]!))
                    .ToArray();
                var activeIds = active
                    .Select(index => heads[index]!.Id)
                    .ToArray();

                await context.EmitAsync(new ExternalSortStep
                {
                    Kind = ExternalStepKind.Select,
                    Title = "Выбор записи",
                    Explanation = $"Выбираем минимальную голову: запись #{chosenRecord.Id} (ключ «{chosenKey}») из серии #{group[chosen].Number}.",
                    WrittenRecordId = chosenRecord.Id,
                    LeftRecordId = chosenRecord.Id,
                    LeftKey = chosenKey,
                    CandidateRecordIds = activeIds,
                    CandidateKeys = activeKeys,
                    LeftRunNumber = group[chosen].Number,
                    TargetRunNumber = number,
                    Runs = inputInfos,
                    NextRuns = outputInfos,
                    PassNumber = pass
                }, cancellationToken);

                await WriteTempRecordAsync(output.Writer, chosenRecord, cancellationToken);
                context.CountWrite();
                output.Count++;
                output.EndIndex = output.StartIndex + output.Count - 1;
                if (output.Count == 1)
                {
                    output.FirstKey = chosenKey;
                }

                output.LastKey = chosenKey;
                if (output.PreviewRecordIds.Count < PreviewSize)
                {
                    output.PreviewRecordIds.Add(chosenRecord.Id);
                }

                await context.EmitAsync(new ExternalSortStep
                {
                    Kind = ExternalStepKind.WriteRecord,
                    Title = "Запись в результат",
                    Explanation = $"Запись #{chosenRecord.Id} записана в файл run-{number:D4}.jsonl на позицию {outputIndex}.",
                    WrittenRecordId = chosenRecord.Id,
                    OutputIndex = outputIndex,
                    TargetRunNumber = number,
                    Runs = inputInfos,
                    NextRuns = outputInfos,
                    PassNumber = pass
                }, cancellationToken);

                outputIndex++;

                if (await enumerators[chosen].MoveNextAsync())
                {
                    heads[chosen] = enumerators[chosen].Current;
                    context.CountRead();
                }
                else
                {
                    heads[chosen] = null;
                }
            }

            await output.Writer.FlushAsync(cancellationToken);
            completedOutputs.Add(output);
            await context.EmitAsync(new ExternalSortStep
            {
                Kind = ExternalStepKind.MergeCompleted,
                Title = "Слияние завершено",
                Explanation = $"Получена серия #{number}: записей {output.Count}, ключи от «{output.FirstKey}» до «{output.LastKey}».",
                Runs = inputInfos,
                NextRuns = context.IsTracing
                    ? completedOutputs.Select(run => run.ToInfo()).ToArray()
                    : Array.Empty<ExternalRunInfo>(),
                ActiveRunNumbers = groupNumbers,
                TargetRunNumber = number,
                LeftRunNumber = group[0].Number,
                RightRunNumber = group.Count > 1 ? group[1].Number : null,
                PassNumber = pass
            }, cancellationToken);

            return output;
        }
        finally
        {
            foreach (var enumerator in enumerators)
            {
                await enumerator.DisposeAsync();
            }

            await output.Writer.DisposeAsync();
        }
    }
    private static StreamWriter CreateWriter(string path) =>
        new(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    private static async ValueTask WriteTempRecordAsync(
        StreamWriter writer,
        CsvRecord record,
        CancellationToken cancellationToken)
    {
        var temp = new TempRecord
        {
            Id = record.Id,
            Fields = record.Fields.ToArray()
        };
        var json = JsonSerializer.Serialize(temp);
        await writer.WriteLineAsync(json.AsMemory(), cancellationToken);
    }

    private static async IAsyncEnumerable<CsvRecord> ReadTempRecordsAsync(
        string path,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new StreamReader(stream, new UTF8Encoding(false));
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var temp = JsonSerializer.Deserialize<TempRecord>(line)
                       ?? throw new InvalidDataException($"Не удалось прочитать временную запись из файла {Path.GetFileName(path)}.");
            yield return new CsvRecord(temp.Id, temp.Fields ?? Array.Empty<string>());
        }
    }

    private sealed class TempRun
    {
        public required int Number { get; init; }

        public required string Path { get; init; }

        public required StreamWriter Writer { get; init; }

        public int StartIndex { get; set; }

        public int EndIndex { get; set; }

        public int Count { get; set; }

        public string FirstKey { get; set; } = "—";

        public string LastKey { get; set; } = "—";

        public List<int> PreviewRecordIds { get; } = new();

        public ExternalRunInfo ToInfo() =>
            new(Number, StartIndex, EndIndex, Count, FirstKey, LastKey, PreviewRecordIds.ToArray());
    }

    private sealed class TempRecord
    {
        public int Id { get; set; }

        public string[]? Fields { get; set; }
    }
}

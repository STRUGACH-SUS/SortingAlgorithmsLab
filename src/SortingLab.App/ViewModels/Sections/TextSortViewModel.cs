using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SortingLab.App.Services;
using SortingLab.App.ViewModels.Common;
using SortingLab.App.Visualization;
using SortingLab.Core.Abstractions;
using SortingLab.Core.Algorithms.Text;
using SortingLab.Core.Execution;
using SortingLab.Core.Models;
using SortingLab.Core.Text;

namespace SortingLab.App.ViewModels.Sections;

public sealed partial class TextSortViewModel : ObservableObject
{
    private readonly FileDialogService _dialogs;
    private readonly List<FrequencyRowViewModel> _allFrequencies = new();
    private readonly List<ComplexitySeries> _benchmarkSeries = new();
    private readonly HashSet<int> _highlightedIndices = new();
    private string[] _words = Array.Empty<string>();
    private string[] _currentWords = Array.Empty<string>();
    private string[]? _bufferWords;
    private IReadOnlyList<TextBucketInfo> _currentBuckets = Array.Empty<TextBucketInfo>();
    private int? _pivotIndex;
    private int? _rangeStart;
    private WordTileState _highlightState = WordTileState.Active;
    private CancellationTokenSource? _experimentCancellation;

    [ObservableProperty]
    private TextAlgorithmChoice? _selectedAlgorithm;

    [ObservableProperty]
    private string _textContent = string.Empty;

    [ObservableProperty]
    private string _textPreview = string.Empty;

    [ObservableProperty]
    private string _sourceName = "Текст не загружен";

    [ObservableProperty]
    private decimal _generatedWordCount = 500;

    [ObservableProperty]
    private decimal _seed = 2024;

    [ObservableProperty]
    private LanguageOption? _selectedLanguage;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _sortMessage = "Загрузите текст или сгенерируйте его, затем выберите алгоритм.";

    [ObservableProperty]
    private string _sortElapsedText = "—";

    [ObservableProperty]
    private string _sortedPreview = string.Empty;

    [ObservableProperty]
    private string _wordSummary = "Слов: 0";

    [ObservableProperty]
    private string _searchSummary = "Найдено слов: 0";

    [ObservableProperty]
    private bool _hasSorted;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string _experimentSizesText = "100, 500, 1000, 2000, 5000";

    [ObservableProperty]
    private decimal _experimentRepeats = 5;

    [ObservableProperty]
    private decimal _experimentSeed = 2024;

    [ObservableProperty]
    private string _experimentStatus = "Эксперименты ещё не запускались.";

    [ObservableProperty]
    private double _experimentProgress;

    [ObservableProperty]
    private bool _isExperimentRunning;

    [ObservableProperty]
    private bool _hasExperimentResults;

    [ObservableProperty]
    private int _benchmarkRevision;

    [ObservableProperty]
    private string _visualizationStatus = "Выберите алгоритм и нажмите «Запустить».";

    [ObservableProperty]
    private string _visualizationRange = string.Empty;

    [ObservableProperty]
    private string _pivotText = "—";

    [ObservableProperty]
    private bool _hasBuckets;

    [ObservableProperty]
    private bool _isRadixVisualization;

    [ObservableProperty]
    private double _visualizationSpeed = 70;

    public TextSortViewModel(FileDialogService dialogs)
    {
        _dialogs = dialogs;

        var quick = new QuickSort();
        var radix = new RadixSort();
        Algorithms = new ObservableCollection<TextAlgorithmChoice>
        {
            new(quick, quick.Descriptor),
            new(radix, radix.Descriptor)
        };
        _selectedAlgorithm = Algorithms[0];

        Languages = new ObservableCollection<LanguageOption>
        {
            new(TextLanguage.English, "Английский"),
            new(TextLanguage.Russian, "Русский"),
            new(TextLanguage.Mixed, "Смешанный")
        };
        _selectedLanguage = Languages[0];

        Playback = new PlaybackViewModel();
        Playback.PropertyChanged += OnPlaybackPropertyChanged;
        Playback.Configure(
            CreateTextStream,
            ApplyTextStep,
            ResetVisualization,
            ResetVisualization,
            ValidateVisualizationStart);
        Playback.StepDelayMilliseconds = 120;

        GenerateText();
    }

    public PlaybackViewModel Playback { get; }

    public ObservableCollection<WordTileViewModel> Tiles { get; } = new();

    public ObservableCollection<BucketItemViewModel> Buckets { get; } = new();

    public ObservableCollection<TextAlgorithmChoice> Algorithms { get; }

    public ObservableCollection<LanguageOption> Languages { get; }

    public ObservableCollection<FrequencyRowViewModel> Frequencies { get; } = new();

    public ObservableCollection<FrequencyRowViewModel> TopWords { get; } = new();

    public ObservableCollection<BenchmarkRowViewModel> BenchmarkRows { get; } = new();

    public IReadOnlyList<ComplexitySeries> BenchmarkSeries => _benchmarkSeries;

    public AlgorithmDescriptor? AlgorithmInfo => SelectedAlgorithm?.Descriptor;

    public bool HasText => _words.Length > 0;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasSearch => !string.IsNullOrWhiteSpace(SearchText);

    public bool IsBusy => IsExperimentRunning || Playback.IsActive;

    public bool CanEditText => !IsBusy;

    public string ExperimentInfo => "Медиана нескольких замеров; генерация и отрисовка не входят во время.";

    public string TotalWordsText => _words.Length.ToString("N0");

    public string UniqueWordsText => _allFrequencies.Count == 0 ? "—" : _allFrequencies.Count.ToString("N0");

    [RelayCommand]
    private async Task LoadTextAsync()
    {
        if (IsBusy)
        {
            return;
        }

        try
        {
            var path = await _dialogs.OpenFileAsync("Выберите текстовый файл", _dialogs.TextType);
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            var info = new FileInfo(path);
            if (info.Length > 16L * 1024 * 1024)
            {
                ErrorMessage = "Файл больше 16 МБ. Для экспериментов используйте генерацию текста.";
                return;
            }

            using var reader = new StreamReader(
                path,
                new UTF8Encoding(false, false),
                detectEncodingFromByteOrderMarks: true);
            var text = await reader.ReadToEndAsync();
            SetText(text, Path.GetFileName(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = $"Не удалось прочитать файл: {exception.Message}";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Ошибка загрузки текста: {exception.Message}";
        }
    }

    [RelayCommand]
    private void GenerateText()
    {
        if (IsBusy)
        {
            return;
        }

        if (GeneratedWordCount < 1 || GeneratedWordCount > 50000)
        {
            ErrorMessage = "Количество слов должно быть от 1 до 50 000.";
            return;
        }

        var seed = (int)Math.Clamp(Seed, int.MinValue, int.MaxValue);
        var text = TextGenerator.Generate(
            (int)GeneratedWordCount,
            seed,
            SelectedLanguage?.Value ?? TextLanguage.English);
        SetText(text, $"Сгенерированный текст · зерно {seed}");
    }

    [RelayCommand]
    private void ClearText()
    {
        if (IsBusy)
        {
            return;
        }

        _words = Array.Empty<string>();
        TextContent = string.Empty;
        TextPreview = string.Empty;
        SourceName = "Текст не загружен";
        ResetVisualization();
        WordSummary = "Слов: 0";
        OnPropertyChanged(nameof(HasText));
        OnPropertyChanged(nameof(TotalWordsText));
    }

    private DemonstrationStream CreateTextStream(CancellationToken cancellationToken)
    {
        var algorithm = SelectedAlgorithm?.Algorithm ?? new QuickSort();
        var words = _words.ToArray();
        var channel = new StepChannel<TextSortStep>();
        var completion = Task.Run(async () =>
        {
            try
            {
                var trace = new List<TextSortStep>();
                algorithm.Sort(words, cancellationToken, trace.Add);
                foreach (var step in trace)
                {
                    await channel.WriteAsync(step, cancellationToken);
                }

                channel.Complete();
            }
            catch (OperationCanceledException)
            {
                channel.Complete();
            }
            catch (Exception exception)
            {
                channel.Complete(exception);
            }
        }, cancellationToken);

        return new DemonstrationStream(channel, completion);
    }

    private string? ValidateVisualizationStart()
    {
        if (_words.Length == 0)
        {
            return "В тексте нет слов для визуализации.";
        }

        if (SelectedAlgorithm is null)
        {
            return "Выберите алгоритм сортировки.";
        }

        return null;
    }

    private void ApplyTextStep(DemoStep baseStep)
    {
        if (baseStep is not TextSortStep step)
        {
            return;
        }

        switch (step.Kind)
        {
            case TextStepKind.Initial:
                _currentWords = step.Snapshot?.ToArray() ?? _words.ToArray();
                _highlightedIndices.Clear();
                _highlightState = WordTileState.Active;
                _pivotIndex = null;
                _rangeStart = null;
                IsRadixVisualization = SelectedAlgorithm?.Descriptor.Id == "radix-sort";
                HasBuckets = false;
                Buckets.Clear();
                VisualizationStatus = step.Explanation;
                RefreshTiles(0);
                break;

            case TextStepKind.Range:
                _rangeStart = step.RangeStart;
                _highlightedIndices.Clear();
                _pivotIndex = null;
                VisualizationStatus = step.Explanation;
                RefreshTiles(step.RangeStart ?? 0);
                break;

            case TextStepKind.Pivot:
                _pivotIndex = step.PivotIndex;
                _highlightedIndices.Clear();
                if (step.PivotIndex is { } pivot)
                {
                    _highlightedIndices.Add(pivot);
                }

                PivotText = step.PivotValue ?? "—";
                VisualizationStatus = step.Explanation;
                RefreshTiles(step.PivotIndex ?? 0);
                break;

            case TextStepKind.Compare:
                _highlightState = WordTileState.Comparing;
                _highlightedIndices.Clear();
                foreach (var index in step.Indices)
                {
                    _highlightedIndices.Add(index);
                }

                VisualizationStatus = step.Explanation;
                RefreshTiles(step.Indices.Count > 0 ? step.Indices[0] : 0);
                break;

            case TextStepKind.Swap:
                _highlightState = WordTileState.Active;
                if (step.Indices.Count >= 2)
                {
                    (_currentWords[step.Indices[0]], _currentWords[step.Indices[1]]) =
                        (_currentWords[step.Indices[1]], _currentWords[step.Indices[0]]);
                }

                _highlightedIndices.Clear();
                foreach (var index in step.Indices)
                {
                    _highlightedIndices.Add(index);
                }

                VisualizationStatus = step.Explanation;
                RefreshTiles(step.Indices.Count > 0 ? step.Indices[0] : 0);
                break;

            case TextStepKind.SetValue:
                _highlightState = WordTileState.Active;
                if (step.Indices.Count > 0 && step.Values.Count > 0)
                {
                    _currentWords[step.Indices[0]] = step.Values[0];
                    _highlightedIndices.Clear();
                    _highlightedIndices.Add(step.Indices[0]);
                }

                VisualizationStatus = step.Explanation;
                RefreshTiles(step.Indices.Count > 0 ? step.Indices[0] : 0);
                break;

            case TextStepKind.RadixPass:
                IsRadixVisualization = true;
                _bufferWords = new string[_currentWords.Length];
                _currentBuckets = step.Buckets ?? Array.Empty<TextBucketInfo>();
                _highlightedIndices.Clear();
                HasBuckets = _currentBuckets.Count > 0;
                UpdateBuckets();
                VisualizationStatus = step.Explanation;
                RefreshTiles(0);
                break;

            case TextStepKind.RadixPlace:
                if (_bufferWords is not null &&
                    step.OutputIndex is { } outputIndex &&
                    outputIndex >= 0 &&
                    outputIndex < _bufferWords.Length &&
                    step.Values.Count > 0)
                {
                    _bufferWords[outputIndex] = step.Values[0];
                }

                _highlightedIndices.Clear();
                if (step.Indices.Count > 0)
                {
                    _highlightedIndices.Add(step.Indices[0]);
                }

                UpdateBuckets(step.BucketIndex);
                VisualizationStatus = step.Explanation;
                RefreshTiles(step.Indices.Count > 0 ? step.Indices[0] : 0);
                break;

            case TextStepKind.RadixPassComplete:
                if (_bufferWords is not null)
                {
                    _currentWords = _bufferWords;
                    _bufferWords = null;
                }

                _highlightedIndices.Clear();
                _pivotIndex = null;
                VisualizationStatus = step.Explanation;
                RefreshTiles(0);
                break;

            case TextStepKind.Completed:
                _currentWords = step.Snapshot?.ToArray() ?? _currentWords;
                ApplySortedResult(_currentWords, step.ElapsedMilliseconds);
                _highlightedIndices.Clear();
                _pivotIndex = null;
                HasBuckets = false;
                Buckets.Clear();
                VisualizationStatus = "Сортировка завершена. Частоты слов обновлены.";
                RefreshTiles(0, sorted: true);
                break;
        }
    }

    private void ResetVisualization()
    {
        _currentWords = _words.ToArray();
        _bufferWords = null;
        _currentBuckets = Array.Empty<TextBucketInfo>();
        _highlightedIndices.Clear();
        _highlightState = WordTileState.Active;
        _pivotIndex = null;
        _rangeStart = null;
        IsRadixVisualization = false;
        HasBuckets = false;
        Buckets.Clear();
        PivotText = "—";
        VisualizationStatus = _words.Length == 0
            ? "В тексте нет слов."
            : "Выберите алгоритм и нажмите «Запустить».";
        VisualizationRange = string.Empty;
        ResetResults();
        RefreshTiles(0);
    }

    private void RefreshTiles(int centerIndex, bool sorted = false)
    {
        Tiles.Clear();
        if (_currentWords.Length == 0)
        {
            VisualizationRange = string.Empty;
            return;
        }

        const int windowSize = 32;
        var start = Math.Clamp(centerIndex - windowSize / 2, 0, Math.Max(0, _currentWords.Length - windowSize));
        var end = Math.Min(_currentWords.Length - 1, start + windowSize - 1);
        VisualizationRange = $"Слова {start + 1}–{end + 1} из {_currentWords.Length}";

        for (var index = start; index <= end; index++)
        {
            var state = sorted
                ? WordTileState.Sorted
                : _pivotIndex == index
                    ? WordTileState.Pivot
                    : _highlightedIndices.Contains(index)
                        ? _highlightState
                        : WordTileState.Normal;
            Tiles.Add(new WordTileViewModel(index, _currentWords[index], state));
        }
    }

    private void UpdateBuckets(int? activeBucket = null)
    {
        Buckets.Clear();
        foreach (var bucket in _currentBuckets.Take(48))
        {
            Buckets.Add(new BucketItemViewModel(
                bucket.Label,
                bucket.Count,
                activeBucket == bucket.Index));
        }

        HasBuckets = _currentBuckets.Count > 0;
    }

    private void ApplySortedResult(string[] sorted, double elapsedMilliseconds)
    {
        var report = WordFrequencyAnalyzer.Analyze(sorted);
        _allFrequencies.Clear();
        _allFrequencies.AddRange(report.Frequencies.Select(item =>
            new FrequencyRowViewModel(
                item.Word,
                item.Count,
                report.TotalWords == 0 ? 0 : item.Count * 100.0 / report.TotalWords)));
        TopWords.Clear();
        foreach (var item in report.TopWords)
        {
            TopWords.Add(new FrequencyRowViewModel(
                item.Word,
                item.Count,
                report.TotalWords == 0 ? 0 : item.Count * 100.0 / report.TotalWords));
        }

        ApplySearch();
        HasSorted = true;
        SortElapsedText = elapsedMilliseconds < 1
            ? $"{elapsedMilliseconds * 1000:0} мкс"
            : $"{elapsedMilliseconds:0.000} мс";
        SortedPreview = sorted.Length == 0
            ? string.Empty
            : string.Join("  ", sorted.Take(160)) + (sorted.Length > 160 ? " …" : string.Empty);
        SortMessage = $"Отсортировано слов: {sorted.Length:N0} · уникальных: {report.UniqueWords:N0}.";
        WordSummary = $"Слов: {report.TotalWords:N0} · уникальных: {report.UniqueWords:N0}";
        OnPropertyChanged(nameof(TotalWordsText));
        OnPropertyChanged(nameof(UniqueWordsText));
    }

    private void OnPlaybackPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlaybackViewModel.IsActive) or nameof(PlaybackViewModel.State))
        {
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(CanEditText));
            RunExperimentsCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunExperiments))]
    private async Task RunExperimentsAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var sizes = ParseSizes(ExperimentSizesText);
        if (sizes.Count == 0)
        {
            ErrorMessage = "Укажите размеры текстов через запятую или пробел.";
            return;
        }

        if (sizes.Any(size => size > 50000))
        {
            ErrorMessage = "Максимальный размер в эксперименте — 50 000 слов.";
            return;
        }

        var repeats = (int)Math.Clamp(ExperimentRepeats, 1, 20);
        var seed = (int)Math.Clamp(ExperimentSeed, int.MinValue, int.MaxValue);
        IsExperimentRunning = true;
        ErrorMessage = null;
        HasExperimentResults = false;
        BenchmarkRows.Clear();
        _benchmarkSeries.Clear();
        BenchmarkRevision++;
        ExperimentProgress = 0;
        ExperimentStatus = "Подготовка…";
        _experimentCancellation = new CancellationTokenSource();
        var token = _experimentCancellation.Token;

        try
        {
            var progress = new Progress<BenchmarkProgress>(value =>
            {
                ExperimentProgress = value.TotalSizes == 0
                    ? 0
                    : value.CompletedSizes * 100.0 / value.TotalSizes;
                ExperimentStatus = $"{value.Stage} · {value.WordCount:N0} слов · " +
                                   $"{value.CompletedSizes}/{value.TotalSizes}";
            });

            var runner = new BenchmarkRunner();
            var report = await Task.Run(
                () => runner.RunAsync(
                    new BenchmarkOptions(sizes, repeats, WarmupRuns: 1, Seed: seed, Language: TextLanguage.English),
                    progress,
                    token),
                token);

            foreach (var row in report.Rows)
            {
                BenchmarkRows.Add(new BenchmarkRowViewModel(
                    row.WordCount,
                    row.QuickSortMedianMs,
                    row.RadixSortMedianMs,
                    row.QuickSortMinMs,
                    row.RadixSortMinMs));
            }

            _benchmarkSeries.Add(new ComplexitySeries(
                "QuickSort",
                "O(n log n)",
                report.Rows
                    .Select(row => new ComplexityPoint(row.WordCount, row.QuickSortMedianMs))
                    .ToArray(),
                0));
            _benchmarkSeries.Add(new ComplexitySeries(
                "Radix Sort",
                "O(n · d)",
                report.Rows
                    .Select(row => new ComplexityPoint(row.WordCount, row.RadixSortMedianMs))
                    .ToArray(),
                1));

            HasExperimentResults = true;
            BenchmarkRevision++;
            ExperimentProgress = 100;
            ExperimentStatus = $"Готово. Размеров: {report.Rows.Count}; медиана из {report.Repeats} замеров.";
        }
        catch (OperationCanceledException)
        {
            ExperimentStatus = "Эксперименты отменены.";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Ошибка экспериментов: {exception.Message}";
            ExperimentStatus = "Эксперименты не завершены.";
        }
        finally
        {
            IsExperimentRunning = false;
            _experimentCancellation?.Dispose();
            _experimentCancellation = null;
        }
    }

    [RelayCommand]
    private void CancelExperiments()
    {
        _experimentCancellation?.Cancel();
    }

    public void Shutdown()
    {
        Playback.Shutdown();
        _experimentCancellation?.Cancel();
    }

    private void SetText(string text, string sourceName)
    {
        TextContent = text;
        TextPreview = text.Length <= 3500 ? text : text[..3500] + "\n…";
        SourceName = sourceName;
        _words = TextTokenizer.Tokenize(text).ToArray();
        ResetVisualization();
        WordSummary = $"Слов: {_words.Length:N0}";
        OnPropertyChanged(nameof(HasText));
        OnPropertyChanged(nameof(TotalWordsText));
        ErrorMessage = null;
        SortMessage = _words.Length == 0
            ? "В тексте не найдено слов."
            : "Текст готов. Выберите алгоритм и нажмите «Запустить».";
    }

    private void ResetResults()
    {
        _allFrequencies.Clear();
        Frequencies.Clear();
        TopWords.Clear();
        SortedPreview = string.Empty;
        SortElapsedText = "—";
        HasSorted = false;
        SearchText = string.Empty;
        SearchSummary = "Найдено слов: 0";
        OnPropertyChanged(nameof(UniqueWordsText));
    }

    private void ApplySearch()
    {
        var query = SearchText.Trim();
        var filtered = query.Length == 0
            ? _allFrequencies
            : _allFrequencies
                .Where(item => item.Word.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();

        Frequencies.Clear();
        foreach (var item in filtered)
        {
            Frequencies.Add(item);
        }

        SearchSummary = $"Найдено слов: {filtered.Count:N0}";
        OnPropertyChanged(nameof(HasSearch));
        OnPropertyChanged(nameof(UniqueWordsText));
    }

    private static IReadOnlyList<int> ParseSizes(string text)
    {
        var separators = new[] { ',', ';', ' ', '\r', '\n', '\t' };
        var sizes = text
            .Split(separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => int.TryParse(part, out var value) ? value : -1)
            .Where(value => value > 0)
            .Distinct()
            .OrderBy(value => value)
            .ToArray();

        return sizes;
    }

    private bool CanRunExperiments() => !IsBusy;

    private void NotifyBusy()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanEditText));
        RunExperimentsCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsExperimentRunningChanged(bool value) => NotifyBusy();

    partial void OnSearchTextChanged(string value)
    {
        if (HasSorted)
        {
            ApplySearch();
        }
    }

    partial void OnErrorMessageChanged(string? value) =>
        OnPropertyChanged(nameof(HasError));

    partial void OnSelectedAlgorithmChanged(TextAlgorithmChoice? value)
    {
        OnPropertyChanged(nameof(AlgorithmInfo));
        if (Playback.State != DemoPlaybackState.Idle)
        {
            Playback.ResetCommand.Execute(null);
        }
        else
        {
            ResetVisualization();
        }

        SortMessage = "Алгоритм изменён. Нажмите «Запустить» для новой визуализации.";
    }

    partial void OnVisualizationSpeedChanged(double value) =>
        Playback.StepDelayMilliseconds = Math.Max(0, 400 - value * 4);

    partial void OnHasExperimentResultsChanged(bool value) =>
        OnPropertyChanged(nameof(HasExperimentResults));

    partial void OnHasSortedChanged(bool value)
    {
        OnPropertyChanged(nameof(HasSorted));
        OnPropertyChanged(nameof(TotalWordsText));
    }
}

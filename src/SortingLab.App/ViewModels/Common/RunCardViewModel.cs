namespace SortingLab.App.ViewModels.Common;

public sealed record RunCardViewModel(
    int Number,
    int StartIndex,
    int EndIndex,
    int Count,
    string FirstKey,
    string LastKey,
    bool IsActive,
    bool IsOutput)
{
    public string Title => $"Серия #{Number}";

    public string FileName => $"run-{Number:D4}.jsonl";

    public string RangeText => $"{StartIndex}–{EndIndex}";

    public string CountText => $"{Count} зап.";

    public string KeysText => $"{FirstKey} → {LastKey}";
}

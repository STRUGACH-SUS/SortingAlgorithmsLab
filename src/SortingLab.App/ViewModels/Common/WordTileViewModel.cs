namespace SortingLab.App.ViewModels.Common;

public enum WordTileState
{
    Normal,
    Comparing,
    Active,
    Pivot,
    Sorted
}

public sealed record WordTileViewModel(int Index, string Word, WordTileState State)
{
    public string DisplayWord => Word.Length <= 14 ? Word : Word[..13] + "…";

    public bool IsComparing => State == WordTileState.Comparing;

    public bool IsActive => State == WordTileState.Active;

    public bool IsPivot => State == WordTileState.Pivot;

    public bool IsSorted => State == WordTileState.Sorted;
}

public sealed record BucketItemViewModel(string Label, int Count, bool IsActive)
{
    public string CountText => Count.ToString("N0");
}

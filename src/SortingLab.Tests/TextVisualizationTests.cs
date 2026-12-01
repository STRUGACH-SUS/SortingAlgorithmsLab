using SortingLab.Core.Algorithms.Text;
using SortingLab.Core.Models;

namespace SortingLab.Tests;

public sealed class TextVisualizationTests
{
    [Fact]
    public void QuickSort_EmitsFullVisualizationTrace()
    {
        var steps = new List<TextSortStep>();
        var input = Enumerable.Range(0, 24)
            .Select(index => $"word{(index * 17) % 23:D2}")
            .ToArray();
        var result = new QuickSort().Sort(input, stepSink: steps.Add);

        Assert.NotEmpty(steps);
        Assert.True(steps[0].IsInitial);
        Assert.Contains(steps, step => step.Kind == TextStepKind.Range);
        Assert.Contains(steps, step => step.Kind == TextStepKind.Pivot);
        Assert.Contains(steps, step => step.Kind == TextStepKind.Compare);
        Assert.Contains(steps, step => step.Kind == TextStepKind.Swap || step.Kind == TextStepKind.SetValue);
        Assert.True(steps[^1].IsCompleted);
        Assert.Equal(result, steps[^1].Snapshot);
        Assert.Equal(steps.Count, steps[^1].Number);
        Assert.True(steps[^1].ElapsedMilliseconds >= 0);
    }

    [Fact]
    public void RadixSort_EmitsPassesBucketsAndPlacements()
    {
        var steps = new List<TextSortStep>();
        var words = new[] { "delta", "alpha", "charlie", "bravo", "alpha" };
        var result = new RadixSort().Sort(words, stepSink: steps.Add);

        Assert.Contains(steps, step => step.Kind == TextStepKind.RadixPass);
        Assert.Contains(steps, step => step.Kind == TextStepKind.RadixPlace);
        Assert.Contains(steps, step => step.Kind == TextStepKind.RadixPassComplete);
        Assert.True(steps[^1].IsCompleted);
        Assert.Equal(result, steps[^1].Snapshot);
        Assert.All(
            steps.Where(step => step.Kind == TextStepKind.RadixPass),
            step => Assert.NotEmpty(step.Buckets ?? Array.Empty<TextBucketInfo>()));
    }

    [Fact]
    public void RadixTrace_CanRebuildSortedResult()
    {
        var words = new[] { "delta", "alpha", "charlie", "bravo", "alpha" };
        var steps = new List<TextSortStep>();
        var result = new RadixSort().Sort(words, stepSink: steps.Add);
        var current = words.ToArray();
        string[]? buffer = null;

        foreach (var step in steps)
        {
            switch (step.Kind)
            {
                case TextStepKind.RadixPass:
                    buffer = new string[current.Length];
                    break;
                case TextStepKind.RadixPlace when buffer is not null:
                    buffer[step.OutputIndex!.Value] = step.Values[0];
                    break;
                case TextStepKind.RadixPassComplete when buffer is not null:
                    current = buffer;
                    buffer = null;
                    break;
            }
        }

        Assert.Equal(result, current);
    }
}

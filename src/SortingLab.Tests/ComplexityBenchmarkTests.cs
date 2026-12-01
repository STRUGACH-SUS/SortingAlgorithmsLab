using SortingLab.Core.Benchmarking;

namespace SortingLab.Tests;

public sealed class ComplexityBenchmarkTests
{
    [Fact]
    public async Task InternalRunner_MeasuresAllAlgorithms()
    {
        var report = await new InternalBenchmarkRunner().RunAsync(
            new InternalBenchmarkOptions(new[] { 16, 32 }, Repeats: 1, WarmupRuns: 0, Seed: 7));

        Assert.Equal(new[] { 16, 32 }, report.Rows.Select(row => row.Size));
        Assert.All(report.Rows, row =>
        {
            Assert.Equal(4, row.Timings.Count);
            Assert.All(row.Timings, timing => Assert.True(timing.MedianMs >= 0));
        });
        Assert.Equal(
            new[] { "odd-even", "tournament", "gnome", "merge" },
            report.Rows[0].Timings.Select(timing => timing.Id));
        Assert.All(report.Rows[0].Timings, timing => Assert.StartsWith("O(", timing.Complexity));
    }

    [Fact]
    public async Task ExternalRunner_MeasuresAllModes()
    {
        var report = await new ExternalBenchmarkRunner().RunAsync(
            new ExternalBenchmarkOptions(new[] { 25, 50 }, Repeats: 1, WarmupRuns: 0, Seed: 11));

        Assert.Equal(2, report.Rows.Count);
        Assert.All(report.Rows, row =>
        {
            Assert.Equal(3, row.Timings.Count);
            Assert.All(row.Timings, timing => Assert.True(timing.MedianMs >= 0));
        });
        Assert.Contains(
            report.Rows[0].Timings,
            timing => timing.Id == "multiway-merge-external");
        Assert.All(report.Rows[0].Timings, timing => Assert.StartsWith("O(", timing.Complexity));
    }

    [Fact]
    public async Task Runners_RejectEmptySizes()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new InternalBenchmarkRunner().RunAsync(
                new InternalBenchmarkOptions(Array.Empty<int>(), Repeats: 1, WarmupRuns: 0)));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new ExternalBenchmarkRunner().RunAsync(
                new ExternalBenchmarkOptions(Array.Empty<int>(), Repeats: 1, WarmupRuns: 0)));
    }
}

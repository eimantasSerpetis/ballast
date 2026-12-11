using Ballast.Core.Cleanup;
using Ballast.Core.Rules;
using Xunit;

namespace Ballast.Core.Tests;

/// <summary>Queue building: dedupe overlapping rules by path, drop contained entries.</summary>
public sealed class CleanupQueueBuilderTests
{
    private static CleanupEntry File(string path, long bytes = 1, SuggestionRisk risk = SuggestionRisk.Safe) =>
        new(path, IsDirectory: false, bytes, "rule-a", "Rule A", risk);

    private static CleanupEntry Folder(string path, long bytes = 1, SuggestionRisk risk = SuggestionRisk.Safe) =>
        new(path, IsDirectory: true, bytes, "rule-a", "Rule A", risk);

    [Fact]
    public void Duplicate_Paths_From_Overlapping_Rules_Collapse()
    {
        var a = File(@"C:\temp\x.tmp");
        var b = File(@"C:\TEMP\X.TMP"); // same path, different case
        var queue = CleanupQueueBuilder.Build([a, b]);
        Assert.Single(queue);
        Assert.Same(a, queue[0]);
    }

    [Fact]
    public void File_Inside_Accepted_Folder_Is_Dropped()
    {
        var folder = Folder(@"C:\proj\bin");
        var file = File(@"C:\proj\bin\nested.dll");
        var queue = CleanupQueueBuilder.Build([file, folder]);
        Assert.Single(queue);
        Assert.True(queue[0].IsDirectory);
    }

    [Fact]
    public void Nested_Folder_Keeps_Outer_Only()
    {
        var outer = Folder(@"C:\proj\bin");
        var inner = Folder(@"C:\proj\bin\Debug");
        var queue = CleanupQueueBuilder.Build([inner, outer]);
        Assert.Single(queue);
        Assert.Equal(@"C:\proj\bin", queue[0].FullPath);
    }

    [Fact]
    public void Segment_Boundary_Is_Respected()
    {
        // "C:\temporary\..." is NOT contained in folder "C:\temp" (segment boundary).
        var sibling = File(@"C:\temporary\x.txt");
        var folder = Folder(@"C:\temp");
        var queue = CleanupQueueBuilder.Build([sibling, folder]);
        Assert.Equal(2, queue.Count);
        Assert.Contains(folder, queue);
        Assert.Contains(sibling, queue);
    }

    [Fact]
    public void Unrelated_Paths_Are_Kept()
    {
        var queue = CleanupQueueBuilder.Build([File(@"C:\a\t.txt"), File(@"C:\b\t.txt")]);
        Assert.Equal(2, queue.Count);
    }

    [Fact]
    public void Lazy_Projection_Input_Is_Kept()
    {
        // Regression: Build enumerates its source twice (dedupe pass, then the
        // order-preserving filter). A lazy projection re-evaluates on the second
        // pass and produced new record instances, which the reference-based final
        // filter silently dropped — the queue ended up empty.
        var entries = new[] { @"C:\a\t.txt", @"C:\b\t.txt" }
            .Select(path => File(path, 10));
        var queue = CleanupQueueBuilder.Build(entries);
        Assert.Equal(2, queue.Count);
        Assert.All(queue, e => Assert.Equal(10, e.Bytes));
    }

    [Fact]
    public void Totals_Breakdown_Sums_Per_Risk()
    {
        var totals = CleanupTotals.Compute([
            File(@"C:\a", 10, SuggestionRisk.Safe),
            File(@"C:\b", 20, SuggestionRisk.Safe),
            File(@"C:\c", 30, SuggestionRisk.Review),
            File(@"C:\d", 40, SuggestionRisk.Risky),
        ]);
        Assert.Equal(4, totals.TotalCount);
        Assert.Equal(100, totals.TotalBytes);
        Assert.Equal((2, 30), (totals.SafeCount, totals.SafeBytes));
        Assert.Equal((1, 30), (totals.ReviewCount, totals.ReviewBytes));
        Assert.Equal((1, 40), (totals.RiskyCount, totals.RiskyBytes));
        Assert.Contains("safe: 2", totals.BreakdownText);
        Assert.Contains("risky: 1", totals.BreakdownText);
    }
}

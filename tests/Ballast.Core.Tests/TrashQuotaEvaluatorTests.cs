using Ballast.Core.Cleanup;
using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Xunit;

namespace Ballast.Core.Tests;

/// <summary>Recycle-bin quota pre-check on fake quotas: oversized → permanent section.</summary>
public sealed class TrashQuotaEvaluatorTests
{
    private static CleanupEntry File(string path, long bytes) =>
        new(path, IsDirectory: false, bytes, "r", "Rule", SuggestionRisk.Safe);

    [Fact]
    public void Fits_In_Quota_Stays_In_Trash_Section()
    {
        var entry = File(@"C:\tmp\small.tmp", bytes: 100);
        var verdicts = TrashQuotaEvaluator.Evaluate(
            [entry],
            volumeRoot => new TrashQuota(volumeRoot, CapacityBytes: 10_000, UsedBytes: 0));
        var verdict = Assert.Single(verdicts);
        Assert.False(verdict.Permanent);
        Assert.Null(verdict.Reason);
    }

    [Fact]
    public void Oversized_Entry_Is_Flagged_Permanent_With_Reason()
    {
        var entry = File(@"C:\tmp\big.iso", bytes: 50_000);
        var verdicts = TrashQuotaEvaluator.Evaluate(
            [entry],
            volumeRoot => new TrashQuota(volumeRoot, CapacityBytes: 10_000, UsedBytes: 0));
        var verdict = Assert.Single(verdicts);
        Assert.True(verdict.Permanent);
        Assert.NotNull(verdict.Reason);
        Assert.Contains("permanently", verdict.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Used_Space_Reduces_Remaining_Capacity()
    {
        var entry = File(@"C:\tmp\big.iso", bytes: 9_500);
        var verdicts = TrashQuotaEvaluator.Evaluate(
            [entry],
            volumeRoot => new TrashQuota(volumeRoot, CapacityBytes: 10_000, UsedBytes: 4_000));
        Assert.True(Assert.Single(verdicts).Permanent);
    }

    [Fact]
    public void Pending_Entries_Consume_The_Same_Volume()
    {
        var first = File(@"C:\tmp\a.iso", bytes: 6_000);
        var second = File(@"C:\tmp\b.iso", bytes: 5_000); // only 4,000 left after the first
        var verdicts = TrashQuotaEvaluator.Evaluate(
            [first, second],
            volumeRoot => new TrashQuota(volumeRoot, CapacityBytes: 10_000, UsedBytes: 0));
        Assert.False(verdicts.Single(v => v.Entry.Bytes == 6_000).Permanent);
        Assert.True(verdicts.Single(v => v.Entry.Bytes == 5_000).Permanent);
    }

    [Fact]
    public void Unknown_Quota_Stays_In_Trash_Section()
    {
        var entry = File(@"C:\tmp\x.tmp", bytes: 10_000_000);
        var verdicts = TrashQuotaEvaluator.Evaluate([entry], _ => null);
        Assert.False(Assert.Single(verdicts).Permanent);
    }

    [Fact]
    public void Volumes_Are_Independent()
    {
        var big = File(@"C:\tmp\big.iso", bytes: 9_000);
        var smallVolume = File(@"D:\tmp\small.dat", bytes: 500);
        var verdicts = TrashQuotaEvaluator.Evaluate(
            [big, smallVolume],
            root => root.StartsWith("C:") ? new TrashQuota(root, 10_000, 0) : new TrashQuota(root, 100, 0));
        Assert.Equal(2, verdicts.Count);
        Assert.True(verdicts.Single(v => v.Entry.Bytes == 500).Permanent);
        Assert.False(verdicts.Single(v => v.Entry.Bytes == 9_000).Permanent);
    }

    [Fact]
    public void VolumeRootOf_Resolves_Windows_Roots()
    {
        Assert.Equal(@"C:\", TrashVolume.RootOf(@"C:\Windows\Temp\x.tmp"));
        Assert.Equal(@"\\server\share\", TrashVolume.RootOf(@"\\server\share\folder\file.txt"));
    }
}

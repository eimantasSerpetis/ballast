using Ballast.App.ViewModels;
using Ballast.Core.Rules;

namespace Ballast.App.Tests;

public class SuggestionsTabViewModelTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static CleanupRule MakeRule(string id, SuggestionRisk risk) => new(
        id,
        "Test",
        $"Rule {id}",
        risk,
        "why: {count} item(s), {size}.",
        new RuleCriteria(RuleTarget.Files, ["**/Downloads/**"], [], [], [], null, null, null));

    private static Suggestion Suggestion(string ruleId, SuggestionRisk risk, params long[] sizes) => new(
        MakeRule(ruleId, risk),
        [.. sizes.Select(s => new Ballast.Core.Rules.SuggestionItem($@"C:\x\{ruleId}\{s}", false, s, 1,
            [new Ballast.Core.Rules.SuggestionEvidence($@"C:\x\{ruleId}\{s}", s, AsOf)]))],
        sizes.Sum(),
        "why text");

    [Fact]
    public void Groups_AreBuiltPerSuggestion_AndEveryItemStartsUnchecked()
    {
        var vm = new SuggestionsTabViewModel(
            TreeFake.Scan(new TreeFake.FileSystem().AddDirectory(@"C:\r"), @"C:\r").Root,
            suggestions: [Suggestion("a", SuggestionRisk.Safe, 100), Suggestion("b", SuggestionRisk.Review, 50)]);

        Assert.True(vm.HasSuggestions);
        Assert.Equal(2, vm.Groups.Count);
        Assert.All(vm.Groups.SelectMany(g => g.Items), i => Assert.False(i.IsChecked));
        Assert.Equal("selected: 0 items, 0 B", vm.SelectedTotalsText);
    }

    [Fact]
    public void SelectAllSafe_ChecksOnlySafeGroups_AndUpdatesTotals()
    {
        var vm = new SuggestionsTabViewModel(
            TreeFake.Scan(new TreeFake.FileSystem().AddDirectory(@"C:\r"), @"C:\r").Root,
            suggestions:
            [
                Suggestion("safe1", SuggestionRisk.Safe, 100, 200),
                Suggestion("rev1", SuggestionRisk.Review, 50),
                Suggestion("risk1", SuggestionRisk.Risky, 10),
            ]);

        vm.SelectAllSafeCommand.Execute(null);

        Assert.All(vm.Groups.Single(g => g.Rule.Id == "safe1").Items, i => Assert.True(i.IsChecked));
        Assert.All(vm.Groups.Single(g => g.Rule.Id == "rev1").Items, i => Assert.False(i.IsChecked));
        Assert.All(vm.Groups.Single(g => g.Rule.Id == "risk1").Items, i => Assert.False(i.IsChecked));
        Assert.Equal("selected: 2 items, 300 B", vm.SelectedTotalsText);
    }

    [Fact]
    public void Totals_UpdateWhenItemsAreCheckedIndividually()
    {
        var vm = new SuggestionsTabViewModel(
            TreeFake.Scan(new TreeFake.FileSystem().AddDirectory(@"C:\r"), @"C:\r").Root,
            suggestions: [Suggestion("a", SuggestionRisk.Review, 100), Suggestion("b", SuggestionRisk.Review, 50)]);

        vm.Groups[0].Items[0].IsChecked = true;
        Assert.Equal("selected: 1 items, 100 B", vm.SelectedTotalsText);

        vm.Groups[1].Items[0].IsChecked = true;
        Assert.Equal("selected: 2 items, 150 B", vm.SelectedTotalsText);

        vm.Groups[0].Items[0].IsChecked = false;
        Assert.Equal("selected: 1 items, 50 B", vm.SelectedTotalsText);
    }

    [Fact]
    public void RiskyGroups_ShowInlineWarning_AndReviewGroupsDoNot()
    {
        var vm = new SuggestionsTabViewModel(
            TreeFake.Scan(new TreeFake.FileSystem().AddDirectory(@"C:\r"), @"C:\r").Root,
            suggestions: [Suggestion("r", SuggestionRisk.Risky, 1), Suggestion("v", SuggestionRisk.Review, 1)]);

        var risky = vm.Groups.Single(g => g.Rule.Id == "r");
        Assert.True(risky.IsRisky);
        Assert.Equal("risky", risky.RiskBadge);
        Assert.Contains("data loss", risky.WarningText, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(string.Empty, vm.Groups.Single(g => g.Rule.Id == "v").WarningText);
    }

    [Fact]
    public void NoSuggestions_ShowsEmptyState()
    {
        var vm = new SuggestionsTabViewModel(
            TreeFake.Scan(new TreeFake.FileSystem().AddDirectory(@"C:\r"), @"C:\r").Root,
            suggestions: []);

        Assert.False(vm.HasSuggestions);
        Assert.Empty(vm.Groups);
        Assert.Equal("Nothing to suggest here.", vm.EmptyText);
    }

    [Fact]
    public void AddToQueue_RequiresSelection_FiresOnceWithCheckedItems_AndUnchecks()
    {
        var vm = new SuggestionsTabViewModel(
            TreeFake.Scan(new TreeFake.FileSystem().AddDirectory(@"C:\r"), @"C:\r").Root,
            suggestions: [Suggestion("a", SuggestionRisk.Safe, 1), Suggestion("b", SuggestionRisk.Review, 2)]);

        Assert.False(vm.CanAddToQueue);
        Assert.False(vm.AddToQueueCommand.CanExecute(null)); // nothing selected yet

        vm.Groups[0].Items[0].IsChecked = true;
        Assert.True(vm.CanAddToQueue);
        Assert.True(vm.AddToQueueCommand.CanExecute(null));

        var fired = new List<System.Collections.Generic.IReadOnlyList<QueueAddition>>();
        vm.AddToQueueRequested += fired.Add;
        vm.AddToQueueCommand.Execute(null);

        var additions = Assert.Single(fired); // one event per click
        var addition = Assert.Single(additions);
        Assert.Equal("a", addition.Rule.Id);
        Assert.Equal(@"C:\x\a\1", addition.Item.FullPath);
        Assert.False(vm.Groups[0].Items[0].IsChecked); // consumed — nothing pre-selected in the queue
        Assert.False(vm.CanAddToQueue);
    }

    [Fact]
    public void AddToQueue_WhenHandlerThrows_KeepsSelectionAndReports()
    {
        var vm = new SuggestionsTabViewModel(
            TreeFake.Scan(new TreeFake.FileSystem().AddDirectory(@"C:\r"), @"C:\r").Root,
            suggestions: [Suggestion("a", SuggestionRisk.Safe, 1)]);
        vm.Groups[0].Items[0].IsChecked = true;

        vm.AddToQueueRequested += _ => throw new InvalidOperationException("hand-off broke");
        vm.AddToQueueCommand.Execute(null);

        Assert.True(vm.Groups[0].Items[0].IsChecked); // selection survives — user can retry
        Assert.True(vm.HasError);
        Assert.Contains("hand-off broke", vm.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public void FromRealRules_OnSyntheticTree_ProducesSameSetTheEngineGives()
    {
        // The CLI/UI parity contract: the tab must render exactly the engine's output.
        var fs = new TreeFake.FileSystem()
            .AddDirectory(@"C:\r\Windows\Temp")
            .AddFile(@"C:\r\Windows\Temp\a.tmp", 100)
            .AddDirectory(@"C:\r\logs")
            .AddFile(@"C:\r\logs\app.dmp", 4000)
            .AddFile(@"C:\r\logs\old.log", 100, TreeFake.Time);
        var root = TreeFake.Scan(fs, @"C:\r").Root;

        var vm = new SuggestionsTabViewModel(root, () => AsOf, protectedPaths: () => []);
        var engine = RuleEngine.Evaluate(root, RuleSetLoader.LoadEmbedded(), AsOf, []);

        Assert.Equal(engine.Select(s => s.Rule.Id), vm.Groups.Select(g => g.Rule.Id));
        Assert.Equal(engine.Sum(s => s.TotalBytes), vm.Groups.Sum(g => g.Items.Sum(i => i.Item.Bytes)));
    }

    [Fact]
    public void OversizedItemLists_AreTruncatedForDisplay_ButTotalsStayComplete()
    {
        var many = Enumerable.Range(1, 250).Select(i => (long)i).ToArray();
        var vm = new SuggestionsTabViewModel(
            TreeFake.Scan(new TreeFake.FileSystem().AddDirectory(@"C:\r"), @"C:\r").Root,
            suggestions: [Suggestion("big", SuggestionRisk.Safe, many)]);

        var group = vm.Groups.Single();
        Assert.Equal(SuggestionGroupViewModel.MaxDisplayedItems, group.Items.Count);
        Assert.True(group.HasTruncatedText);
        Assert.Equal("selected: 0 items, 0 B", vm.SelectedTotalsText);
    }
}

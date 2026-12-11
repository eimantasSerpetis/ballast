using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Ballast.Core.Scanning;

namespace Ballast.Core.Tests;

public class RuleEngineTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static SizeNode File(string fullPath, long size, DateTimeOffset? modified = null)
    {
        var name = fullPath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)[^1];
        return new SizeNode
        {
            Name = name,
            FullPath = fullPath,
            IsDirectory = false,
            FileSize = size,
            TotalSize = size,
            IsComplete = true,
            ModifiedUtc = modified ?? (AsOf - TimeSpan.FromDays(1)),
        };
    }

    private static SizeNode Dir(string fullPath, params SizeNode[] children)
    {
        var name = fullPath.TrimEnd('\\', '/').Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)[^1];
        var node = new SizeNode
        {
            Name = name,
            FullPath = fullPath,
            IsDirectory = true,
            TotalSize = children.Sum(c => c.TotalSize),
            IsComplete = true,
            ModifiedUtc = AsOf,
        };
        foreach (var child in children)
        {
            child.Parent = node;
            node.ChildrenList.Add(child);
        }

        return node;
    }

    private static IReadOnlyList<Suggestion> Evaluate(SizeNode root, string protectedPath = "")
    {
        var rules = RuleSetLoader.LoadEmbedded();
        var protectedPaths = protectedPath.Length == 0 ? [] : (IReadOnlyList<string>)[protectedPath];
        return RuleEngine.Evaluate(root, rules, AsOf, protectedPaths);
    }

    private static Suggestion? Find(IReadOnlyList<Suggestion> suggestions, string ruleId) =>
        suggestions.FirstOrDefault(s => s.Rule.Id == ruleId);

    // --- temp-folders ---------------------------------------------------------------

    [Fact]
    public void TempFolders_MatchUserAndWindowsTemp_WithFolderEvidence()
    {
        var root = Dir(@"C:\",
            Dir(@"C:\Windows",
                Dir(@"C:\Windows\Temp", File(@"C:\Windows\Temp\a.tmp", 100), File(@"C:\Windows\Temp\b.tmp", 200))),
            Dir(@"C:\Users",
                Dir(@"C:\Users\me",
                    Dir(@"C:\Users\me\AppData",
                        Dir(@"C:\Users\me\AppData\Local",
                            Dir(@"C:\Users\me\AppData\Local\Temp", File(@"C:\Users\me\AppData\Local\Temp\c.tmp", 50)))))));

        var suggestion = Find(Evaluate(root), "temp-folders");
        Assert.NotNull(suggestion);
        Assert.Equal(2, suggestion!.Items.Count);
        Assert.Equal(350, suggestion.TotalBytes);
        var windowsTemp = suggestion.Items.Single(i => i.FullPath == @"C:\Windows\Temp");
        Assert.True(windowsTemp.IsDirectory);
        Assert.Equal(2, windowsTemp.EvidenceCount);
        Assert.Contains(@"C:\Windows\Temp\b.tmp", windowsTemp.Evidence.Select(e => e.FilePath));
        Assert.Contains("2 item(s)", suggestion.Explanation, StringComparison.Ordinal);
    }

    [Fact]
    public void TempFolders_DoNotMatchSimilarNames()
    {
        var root = Dir(@"C:\",
            Dir(@"C:\TempFiles", File(@"C:\TempFiles\a.tmp", 10)),
            File(@"C:\Temp.txt", 5));

        Assert.Null(Find(Evaluate(root), "temp-folders"));
    }

    // --- browser / package caches ---------------------------------------------------

    [Fact]
    public void BrowserCaches_MatchChromeAndFirefoxCacheDirs()
    {
        var root = Dir(@"C:\",
            Dir(@"C:\Users\me\AppData\Local",
                Dir(@"C:\Users\me\AppData\Local\Google",
                    Dir(@"C:\Users\me\AppData\Local\Google\Chrome",
                        Dir(@"C:\Users\me\AppData\Local\Google\Chrome\User Data",
                            Dir(@"C:\Users\me\AppData\Local\Google\Chrome\User Data\Default",
                                Dir(@"C:\Users\me\AppData\Local\Google\Chrome\User Data\Default\Cache",
                                    File(@"...\Cache\data_0", 5000))))))),
            Dir(@"C:\Users\me\AppData\Local\Mozilla",
                Dir(@"C:\Users\me\AppData\Local\Mozilla\Firefox",
                    Dir(@"C:\Users\me\AppData\Local\Mozilla\Firefox\Profiles",
                        Dir(@"C:\Users\me\AppData\Local\Mozilla\Firefox\Profiles\x.default",
                            Dir(@"C:\Users\me\AppData\Local\Mozilla\Firefox\Profiles\x.default\cache2",
                                File(@"...\cache2\entry", 700)))))));

        var suggestion = Find(Evaluate(root), "browser-caches");
        Assert.NotNull(suggestion);
        Assert.Equal(2, suggestion!.Items.Count);
        Assert.Equal(5700, suggestion.TotalBytes);
    }

    [Fact]
    public void PackageCaches_MatchNpmPipAndNuGetCaches()
    {
        var root = Dir(@"C:\",
            Dir(@"C:\Users\me\AppData\Local\npm-cache", File(@"...\npm-cache\tarball", 1000)),
            Dir(@"C:\Users\me\AppData\Local\pip",
                Dir(@"C:\Users\me\AppData\Local\pip\cache", File(@"...\cache\wheel", 2000))),
            Dir(@"C:\Users\me\.nuget",
                Dir(@"C:\Users\me\.nuget\packages", File(@"...\packages\pkg", 4000))),
            Dir(@"C:\Users\me\.nuget\packagesX", File(@"C:\Users\me\.nuget\packagesX\notacache", 99)));

        var suggestion = Find(Evaluate(root), "package-manager-caches");
        Assert.NotNull(suggestion);
        Assert.Equal(3, suggestion!.Items.Count);
        Assert.Equal(7000, suggestion.TotalBytes);
    }

    // --- build artifacts ------------------------------------------------------------

    [Fact]
    public void BuildArtifacts_MatchBinAndObjFolders()
    {
        var root = Dir(@"C:\",
            Dir(@"C:\src",
                Dir(@"C:\src\app",
                    File(@"C:\src\app\Program.cs", 300),
                    Dir(@"C:\src\app\bin", File(@"C:\src\app\bin\app.dll", 4000)),
                    Dir(@"C:\src\app\obj", File(@"C:\src\app\obj\app.pdb", 500)))));

        var suggestion = Find(Evaluate(root), "build-artifacts");
        Assert.NotNull(suggestion);
        Assert.Equal(2, suggestion!.Items.Count);
        Assert.Equal(4500, suggestion.TotalBytes);
    }

    [Fact]
    public void BuildArtifacts_DeduplicateNestedBinObj_WithinOneItem()
    {
        // obj nested inside bin: the bin item covers the whole subtree.
        var root = Dir(@"C:\",
            Dir(@"C:\proj\bin",
                Dir(@"C:\proj\bin\obj", File(@"C:\proj\bin\obj\x.dll", 100)),
                File(@"C:\proj\bin\y.dll", 200)));

        var suggestion = Find(Evaluate(root), "build-artifacts");
        var item = Assert.Single(suggestion!.Items);
        Assert.Equal(@"C:\proj\bin", item.FullPath);
        Assert.Equal(300, item.Bytes);
    }

    // --- crash dumps ----------------------------------------------------------------

    [Fact]
    public void CrashDumps_MatchDmpFiles()
    {
        var root = Dir(@"C:\",
            File(@"C:\logs\app.dmp", 4096),
            File(@"C:\logs\MEMORY.DMP", 10_000));

        var suggestion = Find(Evaluate(root), "crash-dumps");
        Assert.NotNull(suggestion);
        Assert.Equal(2, suggestion!.Items.Count);
        Assert.All(suggestion.Items, i => Assert.False(i.IsDirectory));
    }

    [Fact]
    public void CrashDumps_DoNotMatchSimilarNamesOrFolders()
    {
        var root = Dir(@"C:\",
            File(@"C:\logs\app.dmpx", 100),
            Dir(@"C:\weird.dmp", File(@"C:\weird.dmp\a.txt", 10)));

        Assert.Null(Find(Evaluate(root), "crash-dumps"));
    }

    // --- old logs -------------------------------------------------------------------

    [Fact]
    public void OldLogs_MatchOnlyOldLogFiles_WithInclusiveBoundary()
    {
        var root = Dir(@"C:\logs",
            File(@"C:\logs\old.log", 100, AsOf - TimeSpan.FromDays(40)),
            File(@"C:\logs\boundary.log", 10, AsOf - TimeSpan.FromDays(30)), // exactly 30 days: matches
            File(@"C:\logs\fresh.log", 10, AsOf - TimeSpan.FromDays(29)),
            File(@"C:\logs\readme.txt", 10, AsOf - TimeSpan.FromDays(400)));

        var suggestion = Find(Evaluate(root), "old-logs");
        Assert.NotNull(suggestion);
        Assert.Equal(["old.log", "boundary.log"], suggestion!.Items.Select(i => i.Name()));
    }

    [Fact]
    public void OldLogs_NeverMatchEntriesWithUnknownTime()
    {
        var root = Dir(@"C:\logs", File(@"C:\logs\old.log", 100, DateTimeOffset.MinValue));
        Assert.Null(Find(Evaluate(root), "old-logs"));
    }

    // --- old installers / old downloads ---------------------------------------------

    [Fact]
    public void OldInstallers_MatchOldExeMsiUnderDownloadsOnly()
    {
        var root = Dir(@"C:\Users\me",
            Dir(@"C:\Users\me\Downloads",
                File(@"C:\Users\me\Downloads\setup.exe", 1000, AsOf - TimeSpan.FromDays(31)),
                File(@"C:\Users\me\Downloads\new.exe", 1000, AsOf - TimeSpan.FromDays(10)),
                File(@"C:\Users\me\Downloads\doc.txt", 1000, AsOf - TimeSpan.FromDays(31))),
            Dir(@"C:\Users\me\Documents",
                File(@"C:\Users\me\Documents\setup.exe", 1000, AsOf - TimeSpan.FromDays(31))));

        var suggestion = Find(Evaluate(root), "old-installers");
        Assert.NotNull(suggestion);
        var item = Assert.Single(suggestion!.Items);
        Assert.Equal(@"C:\Users\me\Downloads\setup.exe", item.FullPath);
    }

    [Fact]
    public void OldDownloads_MatchOldNonInstallerFiles_AndDoNotOverlapInstallers()
    {
        var root = Dir(@"C:\Users\me\Downloads",
            File(@"C:\Users\me\Downloads\readme.txt", 100, AsOf - TimeSpan.FromDays(91)),
            File(@"C:\Users\me\Downloads\boundary.pdf", 100, AsOf - TimeSpan.FromDays(90)), // boundary: matches
            File(@"C:\Users\me\Downloads\fresh.txt", 100, AsOf - TimeSpan.FromDays(89)),
            File(@"C:\Users\me\Downloads\oldsetup.exe", 100, AsOf - TimeSpan.FromDays(91)));

        var downloads = Find(Evaluate(root), "old-downloads");
        Assert.NotNull(downloads);
        // exe/msi belong to the old-installers rule, never to old-downloads (no double counting).
        Assert.Equal(["readme.txt", "boundary.pdf"], downloads!.Items.Select(i => i.Name()));

        var installers = Find(Evaluate(root), "old-installers");
        var installerItem = Assert.Single(installers!.Items);
        Assert.Equal("oldsetup.exe", installerItem.Name());
    }

    // --- folder subtree with file-level criteria -------------------------------------

    [Fact]
    public void FolderRule_RequiresEveryFileToMatchFileCriteria()
    {
        var rule = new CleanupRule(
            "txt-folders", "Test", "Folders of txt", SuggestionRisk.Safe, "why",
            new RuleCriteria(RuleTarget.Folders, ["**/Logs"], [], ["txt"], [], null, null, null));

        var allTxt = Dir(@"C:\Logs",
            File(@"C:\Logs\a.txt", 10), File(@"C:\Logs\b.txt", 20));
        var mixed = Dir(@"C:\Mixed",
            File(@"C:\Mixed\a.txt", 10), File(@"C:\Mixed\b.exe", 20));

        var suggestions = RuleEngine.Evaluate(
            Dir(@"C:\", allTxt, mixed), [rule], AsOf, []);

        var item = Assert.Single(Assert.Single(suggestions).Items);
        Assert.Equal(@"C:\Logs", item.FullPath);
        Assert.Equal(2, item.EvidenceCount);
    }

    // --- sizes -----------------------------------------------------------------------

    [Fact]
    public void SizeCriteria_AreInclusiveBounds()
    {
        var rule = new CleanupRule(
            "sized", "Test", "Sized files", SuggestionRisk.Safe, "why",
            new RuleCriteria(RuleTarget.Files, [], ["*.bin"], [], [], 100, 200, null));

        var suggestions = RuleEngine.Evaluate(
            Dir(@"C:\",
                File(@"C:\a.bin", 99), File(@"C:\b.bin", 100),
                File(@"C:\c.bin", 200), File(@"C:\d.bin", 201)),
            [rule], AsOf, []);

        Assert.Equal(["b.bin", "c.bin"], Assert.Single(suggestions).Items.Select(i => i.Name()));
    }

    // --- protected paths -------------------------------------------------------------

    [Fact]
    public void ProtectedRoots_AreDropped_ButDescendantsAreKept()
    {
        var root = Dir(@"C:\",
            Dir(@"C:\Windows",
                Dir(@"C:\Windows\Temp", File(@"C:\Windows\Temp\a.tmp", 100))));

        // "C:\Windows\Temp" is a descendant of the protected root — temp cleanup must still work.
        var unprotected = Evaluate(root);
        var item = Assert.Single(Find(unprotected, "temp-folders")!.Items);
        Assert.Equal(@"C:\Windows\Temp", item.FullPath);

        // The protected root itself is never suggested.
        var protectedRoot = Evaluate(Dir(@"C:\", Dir(@"C:\Windows", File(@"C:\Windows\x", 1))), @"C:\Windows");
        Assert.Empty(protectedRoot);
    }

    [Fact]
    public void ProtectedCheck_IsSegmentBoundaryAware_AndCaseInsensitive()
    {
        Assert.True(ProtectedPathCheck.IsProtected(@"C:\Windows", [@"C:\Windows"]));
        Assert.True(ProtectedPathCheck.IsProtected(@"C:\WINDOWS", [@"c:\windows"]));
        Assert.True(ProtectedPathCheck.IsProtected(@"C:\Users", [@"C:\Users\me"])); // ancestor
        Assert.False(ProtectedPathCheck.IsProtected(@"C:\WindowsEvil", [@"C:\Windows"])); // substring trap
        Assert.False(ProtectedPathCheck.IsProtected(@"C:\Users\me2", [@"C:\Users\me"]));
        Assert.False(ProtectedPathCheck.IsProtected(@"C:\Windows\Temp", [@"C:\Windows"])); // descendant is allowed
    }

    // --- reparse points --------------------------------------------------------------

    [Fact]
    public void ReparsePoints_AreNeverSuggested_AndNeverBlockSubtrees()
    {
        var temp = Dir(@"C:\Temp", File(@"C:\Temp\a.tmp", 100));
        temp.ChildrenList.Add(new SizeNode
        {
            Name = "junction",
            FullPath = @"C:\Temp\junction",
            IsDirectory = true,
            IsReparsePoint = true,
            TotalSize = 999,
            IsComplete = true,
            ModifiedUtc = AsOf,
        });

        var suggestions = Evaluate(Dir(@"C:\", temp));
        var suggestion = Find(suggestions, "temp-folders");
        var item = Assert.Single(suggestion!.Items);
        Assert.Equal(@"C:\Temp", item.FullPath);
        Assert.Equal(100, item.Bytes); // reparse point holds no scanned bytes
        Assert.DoesNotContain(item.Evidence, e => e.FilePath.Contains("junction", StringComparison.Ordinal));
    }

    [Fact]
    public void ErrorsInSubtree_BlockWholesaleFolderSuggestions()
    {
        var temp = Dir(@"C:\Temp", File(@"C:\Temp\a.tmp", 100));
        temp.ChildrenList.Add(new SizeNode
        {
            Name = "locked",
            FullPath = @"C:\Temp\locked",
            IsDirectory = true,
            IsComplete = true,
            HasErrors = true,
            ModifiedUtc = AsOf,
        });

        Assert.Null(Find(Evaluate(Dir(@"C:\", temp)), "temp-folders"));
    }
}

file static class SuggestionItemNameExtensions
{
    public static string Name(this Ballast.Core.Rules.SuggestionItem item) =>
        item.FullPath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)[^1];
}

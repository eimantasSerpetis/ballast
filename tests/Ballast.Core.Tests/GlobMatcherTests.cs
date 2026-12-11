using Ballast.Core.Rules;

namespace Ballast.Core.Tests;

public class GlobMatcherTests
{
    [Theory]
    [InlineData(@"**/Temp", @"C:\Windows\Temp", true)]
    [InlineData(@"**/Temp", @"C:\Users\me\AppData\Local\Temp", true)]
    [InlineData(@"**/Temp", @"Temp", true)]
    [InlineData(@"**/Temp", @"C:\Temp\sub", false)]
    [InlineData(@"**/Temp", @"C:\TempFiles", false)]
    [InlineData(@"**/Temp", @"C:\Windows\Temp\inside", false)]
    [InlineData(@"**/bin", @"C:\proj\bin", true)]
    [InlineData(@"**/bin", @"C:\proj\binary", false)]
    [InlineData(@"**/Downloads/**", @"C:\Users\me\Downloads\setup.exe", true)]
    [InlineData(@"**/Downloads/**", @"C:\Users\me\Downloads\sub\a.txt", true)]
    [InlineData(@"**/Downloads/**", @"C:\Users\me\Downloads", false)]
    [InlineData(@"**/Downloads/**", @"C:\Users\me\Documents\setup.exe", false)]
    [InlineData("**/Temp", "C:/mixed/slashes/Temp", true)]
    [InlineData(@"**/TEMP", @"c:\windows\temp", true)] // case-insensitive
    public void PathGlobs_AreAnchored_AndCaseInsensitive(string glob, string path, bool expected)
    {
        Assert.Equal(expected, GlobMatcher.MatchesPath(glob, path));
    }

    [Fact]
    public void Star_DoesNotCrossSeparators()
    {
        Assert.True(GlobMatcher.MatchesPath(@"**/Profiles/*/cache2", @"C:\Users\me\AppData\Local\Mozilla\Firefox\Profiles\abc.default\cache2"));
        Assert.False(GlobMatcher.MatchesPath(@"**/Profiles/*/cache2", @"C:\Profiles\a\b\cache2"));
    }

    [Fact]
    public void QuestionMark_MatchesExactlyOneCharacter()
    {
        Assert.True(GlobMatcher.MatchesName("file?.log", "file1.log"));
        Assert.False(GlobMatcher.MatchesName("file?.log", "file12.log"));
    }

    [Fact]
    public void NameGlobs_MatchExtensionPattern()
    {
        Assert.True(GlobMatcher.MatchesName("*.dmp", "app.dmp"));
        Assert.True(GlobMatcher.MatchesName("*.dmp", "APP.DMP"));
        Assert.False(GlobMatcher.MatchesName("*.dmp", "app.dmp1"));
        Assert.False(GlobMatcher.MatchesName("*.dmp", "app"));
    }

    [Fact]
    public void EmptyOrWhitespaceGlob_NeverMatches()
    {
        Assert.False(GlobMatcher.MatchesPath("  ", @"C:\Temp"));
        Assert.False(GlobMatcher.MatchesName("", "anything"));
    }
}

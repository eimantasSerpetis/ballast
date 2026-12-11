using Ballast.Core.Visualization;

namespace Ballast.Core.Tests;

public class ExtensionCategoryTests
{
    [Theory]
    [InlineData("report.pdf", ExtensionCategory.Documents)]
    [InlineData("MOVIE.MKV", ExtensionCategory.Media)]
    [InlineData("song.MP3", ExtensionCategory.Media)]
    [InlineData("Program.cs", ExtensionCategory.Code)]
    [InlineData("backup.7z", ExtensionCategory.Archives)]
    [InlineData("setup.EXE", ExtensionCategory.Executables)]
    [InlineData("vcruntime140.dll", ExtensionCategory.Executables)]
    [InlineData("noext", ExtensionCategory.Other)]
    [InlineData("unknown.xyz", ExtensionCategory.Other)]
    [InlineData("trailing.", ExtensionCategory.Other)]
    [InlineData("archive.tar.gz", ExtensionCategory.Archives)] // last extension wins
    public void Classification_CoversTheCategories(string fileName, ExtensionCategory expected)
    {
        Assert.Equal(expected, ExtensionCategoryClassifier.Classify(fileName));
    }

    [Fact]
    public void All_ContainsEveryCategory_InLegendOrder()
    {
        Assert.Equal(
            [ExtensionCategory.Documents, ExtensionCategory.Media, ExtensionCategory.Code,
             ExtensionCategory.Archives, ExtensionCategory.Executables, ExtensionCategory.Other],
            ExtensionCategoryClassifier.All);
    }
}

using Ballast.Core.Filters;

namespace Ballast.Core.Tests;

public class FilterParserTests
{
    [Fact]
    public void Size_ParsesUnits_AndBytes()
    {
        Assert.Equal(100, FilterParser.Parse("size>=100B").MinSize);
        Assert.Equal(100, FilterParser.Parse("size>=100").MinSize);
        Assert.Equal(1024, FilterParser.Parse("size>=1kb").MinSize);
        Assert.Equal(1024L * 1024, FilterParser.Parse("size>=1M").MinSize);
        Assert.Equal((long)(1.5 * 1024 * 1024 * 1024), FilterParser.Parse("size>=1.5GB").MinSize);
        Assert.Equal(1024L * 1024 * 1024 * 1024, FilterParser.Parse("SIZE >= 1TB").MinSize);
    }

    [Fact]
    public void Ext_Parses_AndStripsDot()
    {
        var filter = FilterParser.Parse("ext=mp4");
        Assert.Equal("mp4", filter.Extension);
        Assert.Equal("mp4", FilterParser.Parse("ext=.MP4").Extension);
        Assert.Equal("mp4", FilterParser.Parse("EXT = MP4").Extension);
    }

    [Fact]
    public void Age_ParsesUnits()
    {
        Assert.Equal(TimeSpan.FromDays(30), FilterParser.Parse("age>=30d").MinAge);
        Assert.Equal(TimeSpan.FromHours(12), FilterParser.Parse("age>=12h").MinAge);
        Assert.Equal(TimeSpan.FromMinutes(5), FilterParser.Parse("age>=5m").MinAge);
        Assert.Equal(TimeSpan.FromSeconds(90), FilterParser.Parse("age>=90s").MinAge);
        Assert.Equal(TimeSpan.FromDays(14), FilterParser.Parse("age>=2w").MinAge);
    }

    [Fact]
    public void Multiple_Expressions_And()
    {
        var filter = FilterParser.Parse(["size>=100MB", "ext=mp4", "age>=7d"]);
        Assert.Equal(100 * 1024 * 1024, filter.MinSize);
        Assert.Equal("mp4", filter.Extension);
        Assert.Equal(TimeSpan.FromDays(7), filter.MinAge);
    }

    [Fact]
    public void SameKey_Twice_LastWins()
    {
        var filter = FilterParser.Parse(["size>=100MB", "size>=1GB"]);
        Assert.Equal(1024L * 1024 * 1024, filter.MinSize);
    }

    [Fact]
    public void EmptyList_IsNoFilter()
    {
        Assert.True(FilterParser.Parse([]).IsEmpty);
    }

    [Theory]
    [InlineData("size>=abc")]
    [InlineData("size=1MB")]          // size needs >=
    [InlineData("ext>=mp4")]          // ext needs =
    [InlineData("age>=30")]           // missing unit
    [InlineData("foo=bar")]           // unknown key
    [InlineData("size")]              // no separator/value
    [InlineData("")]                  // empty
    public void Invalid_Expressions_Throw(string expression)
    {
        Assert.Throws<FormatException>(() => FilterParser.Parse(expression));
    }
}

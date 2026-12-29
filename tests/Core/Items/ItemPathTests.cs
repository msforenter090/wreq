using Wreq.Core.Items;

namespace Wreq.Core.Tests.Items;

public class ItemPathTests
{
    [Theory]
    [InlineData("~", "/", "~")]
    [InlineData("~/", "/", "~")]
    [InlineData("~/requirements/functional", "/requirements/functional", "~/requirements/functional")]
    [InlineData("~/a//b/", "/a/b", "~/a/b")]
    [InlineData("~/a/./b/../c", "/a/c", "~/a/c")]
    [InlineData("~/../..", "/", "~")]
    [InlineData("~/a/../../b", "/b", "~/b")]
    [InlineData("~/v1.2_x-y/.hidden/...", "/v1.2_x-y/.hidden/...", "~/v1.2_x-y/.hidden/...")]
    [InlineData("~/Docs", "/Docs", "~/Docs")]
    public void Valid_path_is_normalised(string text, string stored, string shown)
    {
        var path = ItemPath.Parse(text).Value!;

        Assert.Equal(stored, path.Value);
        Assert.Equal(shown, path.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("requirements")]
    [InlineData("/requirements")]
    [InlineData("~requirements")]
    [InlineData("~/-draft")]
    [InlineData("~/my docs")]
    [InlineData("~/ünits")]
    [InlineData("~/a:b")]
    public void Invalid_path_is_rejected_at_its_error_path(string? text)
    {
        var result = ItemPath.Parse(text, "filter.path");

        Assert.False(result.IsSuccess);
        Assert.Equal("filter.path", Assert.Single(result.Error!.Details!).Path);
    }

    [Fact]
    public void Length_limits_follow_linux()
    {
        Assert.True(ItemPath.Parse("~/" + new string('a', 255)).IsSuccess);
        Assert.False(ItemPath.Parse("~/" + new string('a', 256)).IsSuccess);
        Assert.False(ItemPath.Parse("~/" + string.Join('/', Enumerable.Repeat("abcdefg", 600))).IsSuccess);
    }

    [Fact]
    public void Paths_are_case_sensitive()
    {
        Assert.NotEqual(ItemPath.Parse("~/Docs").Value, ItemPath.Parse("~/docs").Value);
    }

    [Theory]
    [InlineData("~", "~/a/b", true)]
    [InlineData("~/req", "~/req", true)]
    [InlineData("~/req", "~/req/functional", true)]
    [InlineData("~/req", "~/requirements", false)]
    [InlineData("~/req/functional", "~/req", false)]
    public void Contains_matches_whole_segments(string parent, string child, bool expected)
    {
        Assert.Equal(expected, ItemPath.Parse(parent).Value!.Contains(ItemPath.Parse(child).Value!));
    }
}

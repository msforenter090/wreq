using Wreq.Core.Items;

namespace Wreq.Core.Tests.Items;

public sealed class ItemPathTests
{
    // AC-25
    [Theory]
    [InlineData("~", "~")]
    [InlineData("~/", "~")]
    [InlineData("~/requirements/functional", "~/requirements/functional")]
    [InlineData("~/requirements//functional/", "~/requirements/functional")]
    [InlineData("~/requirements/./functional", "~/requirements/functional")]
    [InlineData("~/requirements//draft/../functional/", "~/requirements/functional")]
    [InlineData("~/../..", "~")]
    [InlineData("~/../../a", "~/a")]
    [InlineData("~/A.b_c-1/.hidden/...", "~/A.b_c-1/.hidden/...")]
    public void A_path_is_stored_in_one_form(string given, string stored)
    {
        var problems = new Problems();

        Assert.Equal(stored, ItemPath.Read(given, "path", problems));
        Assert.False(problems.Any);
    }

    // AC-26
    [Theory]
    [InlineData("")]
    [InlineData("requirements")]
    [InlineData("/requirements")]
    [InlineData("~requirements")]
    [InlineData(" ~/requirements")]
    [InlineData("~/my requirements")]
    [InlineData("~/my requirements/../fine")]
    [InlineData("~/-r")]
    [InlineData("~/größe")]
    [InlineData("~/a\n")]
    [InlineData("~/a\\b")]
    public void A_path_that_is_not_valid_has_a_problem(string given)
    {
        var problems = new Problems();

        Assert.Null(ItemPath.Read(given, "path", problems));
        Assert.Equal(["path"], problems.ToError("x", "x").Problems!.Keys);
    }

    [Fact]
    public void A_part_and_the_whole_path_have_a_greatest_length()
    {
        var part = new string('a', 255);
        var longest = "~/" + string.Join('/', Enumerable.Repeat(part, 15)) + "/" + new string('b', 4096 - 2 - (15 * 256));

        Assert.Equal(longest, ItemPath.Read(longest, "path", new Problems()));
        Assert.Null(ItemPath.Read(longest + "b", "path", new Problems()));
        Assert.Equal("~/" + part, ItemPath.Read("~/" + part, "path", new Problems()));
        Assert.Null(ItemPath.Read("~/" + part + "a", "path", new Problems()));
    }
}

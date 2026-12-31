using NSubstitute;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Tests.Links;
using Wreq.Core.Tests.Users;
using Wreq.Core.Users;

namespace Wreq.Core.Tests.Items;

public sealed class ItemReaderTests
{
    private static readonly UserRef _ana = new(Guid.NewGuid(), "Ana");

    private readonly IItemRepository _items = Substitute.For<IItemRepository>();
    private readonly ILinkRepository _links = Substitute.For<ILinkRepository>();
    private readonly ItemReader _reader;
    private readonly Item _requirement = NewItem(30, "requirement", 7, version: 2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ItemReaderTests()
    {
        _reader = new ItemReader(LinkServiceTests.LoaderFor(LinkServiceTests.Workflow), _items, _links);
        _items.FindAsync(5, _requirement.PublicId, Arg.Any<CancellationToken>()).Returns(_requirement);
        _items.FindByNumberAsync(5, new ItemNumber("requirement", 7), Arg.Any<CancellationToken>()).Returns(_requirement);
        _links.ListAsync(default, default, default, default).ReturnsForAnyArgs([]);
    }

    // AC-117
    [Theory]
    [InlineData("REQ-7")]
    [InlineData("req-7")]
    public async Task An_item_is_found_by_its_number(string number)
    {
        var read = (await _reader.ReadAsync("SHOP", number, null, Ct)).Value;

        Assert.Equal(("REQ-7", _requirement), (read.Item.Number, read.Item.Item));
        await _items.Received(1).FindByNumberAsync(5, new ItemNumber("requirement", 7), Arg.Any<CancellationToken>());
        await _items.DidNotReceiveWithAnyArgs().FindAsync(default, default, default);
    }

    [Fact]
    public async Task An_item_is_found_by_its_id()
    {
        var read = (await _reader.ReadAsync("SHOP", $"{_requirement.PublicId}", null, Ct)).Value;

        Assert.Same(_requirement, read.Item.Item);
        await _items.Received(1).FindAsync(5, _requirement.PublicId, Arg.Any<CancellationToken>());
        await _items.DidNotReceiveWithAnyArgs().FindByNumberAsync(default, default!, default);
    }

    // AC-86
    [Theory]
    [InlineData("REQ-42")]
    [InlineData("STORY-7")]
    [InlineData("REQ-07")]
    [InlineData("7")]
    [InlineData("")]
    [InlineData("8f0c0a52-8f3c-4f0c-9d43-5d2c4b1f6a10")]
    public async Task What_is_not_there_is_not_found(string idOrNumber)
    {
        var error = (await _reader.ReadAsync("SHOP", idOrNumber, null, Ct)).Error!;

        Assert.Equal((ErrorKind.NotFound, "item.notFound"), (error.Kind, error.Code));
        Assert.Contains($"'{idOrNumber}'", error.Message);
        await _links.DidNotReceiveWithAnyArgs().ListAsync(default, default, default, default);
    }

    // AC-82
    [Fact]
    public async Task Items_that_cannot_exist_without_it_come_in_full()
    {
        var criterion = NewItem(20, "acceptanceCriterion", 5);
        TestLink("verifies", from: 20, to: 30);
        TestLink("verifies", from: 20, to: 30);
        TestLink("mentions", from: 31, to: 30);
        TestLink("derivesFrom", from: 30, to: 32);
        _items.ListAsync(default, default!, default).ReturnsForAnyArgs([criterion]);

        var read = (await _reader.ReadAsync("SHOP", "REQ-7", null, Ct)).Value;

        Assert.Equal(["AC-5"], read.Parts.Select(part => part.Number));
        Assert.Equal(["verifies", "verifies", "mentions", "derivesFrom"], read.Links.Select(link => link.Type.Name));
        await _links.Received(1).ListAsync(5, null, 30, Arg.Any<CancellationToken>());
        await _items.Received(1).ListAsync(
            5, Arg.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 20 })), Arg.Any<CancellationToken>());
    }

    // The criterion needs the requirement, and not the other way round.
    [Fact]
    public async Task What_an_item_needs_itself_is_only_a_link()
    {
        var criterion = NewItem(20, "acceptanceCriterion", 5);
        _items.FindByNumberAsync(5, new ItemNumber("acceptanceCriterion", 5), Arg.Any<CancellationToken>()).Returns(criterion);
        TestLink("verifies", from: 20, to: 30);

        var read = (await _reader.ReadAsync("SHOP", "AC-5", null, Ct)).Value;

        Assert.Single(read.Links);
        Assert.Empty(read.Parts);
        await _items.DidNotReceiveWithAnyArgs().ListAsync(default, default!, default);
    }

    // AC-85
    [Fact]
    public async Task An_older_version_comes_with_the_current_one_and_without_parts()
    {
        var first = new ItemVersion(1, "approved", IsOpen: false, TestUsers.Now, _ana);
        var fields = new Dictionary<string, FieldValue> { ["title"] = new TextValue("First") };
        _items.FindVersionAsync(30, 1, Arg.Any<CancellationToken>()).Returns((first, fields));
        TestLink("verifies", from: 20, to: 30);

        var read = (await _reader.ReadAsync("SHOP", "REQ-7", 1, Ct)).Value;

        Assert.Equal((first, fields), (read.Older!.Version, read.Older.Fields));
        Assert.Equal(2, read.Item.Item.Version.Version);
        Assert.Single(read.Links);
        Assert.Empty(read.Parts);
        await _items.Received(1).FindVersionAsync(30, 1, Arg.Any<CancellationToken>());
        await _items.DidNotReceiveWithAnyArgs().ListAsync(default, default!, default);
    }

    [Fact]
    public async Task The_current_version_can_be_asked_for_too()
    {
        Assert.Null((await _reader.ReadAsync("SHOP", "REQ-7", 2, Ct)).Value.Older);
        await _items.DidNotReceiveWithAnyArgs().FindVersionAsync(default, default, default);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_version_that_does_not_exist_is_refused_with_the_current_one(int version)
    {
        var error = (await _reader.ReadAsync("SHOP", "REQ-7", version, Ct)).Error!;

        Assert.Equal("item.versionNotFound", error.Code);
        Assert.Equal($"REQ-7 has no version {version}. Its current version is 2.", error.Message);
    }

    [Fact]
    public async Task The_paths_are_those_of_the_project()
    {
        _items.CountByPathAsync(5, Arg.Any<CancellationToken>()).Returns([new PathCount("~/orders", 3)]);

        Assert.Equal([new PathCount("~/orders", 3)], (await _reader.ListPathsAsync("SHOP", Ct)).Value);
        await _items.Received(1).CountByPathAsync(5, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_the_project_nothing_is_read()
    {
        Assert.Equal("project.notFound", (await _reader.ReadAsync("NONE", "REQ-7", null, Ct)).Error!.Code);
        Assert.Equal("project.notFound", (await _reader.ListPathsAsync("NONE", Ct)).Error!.Code);
        Assert.Empty(_items.ReceivedCalls());
    }

    private static Item NewItem(int id, string type, int number, int version = 1) => new(
        id,
        Guid.NewGuid(),
        type,
        number,
        "~",
        1,
        new ItemVersion(version, "draft", IsOpen: true, TestUsers.Now, _ana),
        new Dictionary<string, FieldValue> { ["title"] = new TextValue($"Title of {id}") },
        TestUsers.Now,
        _ana,
        TestUsers.Now,
        _ana);

    private void TestLink(string type, int from, int to)
    {
        var known = _links.ListAsync(default, default, default, default).Result;
        var link = new Link(
            known.Count + 1,
            Guid.NewGuid(),
            type,
            LinkServiceTests.End(from, type == "verifies" ? "acceptanceCriterion" : "requirement", from),
            LinkServiceTests.End(to, "requirement", to),
            1,
            TestUsers.Now,
            _ana,
            null,
            null);
        _links.ListAsync(default, default, default, default).ReturnsForAnyArgs([.. known, link]);
        _links.ClearReceivedCalls();
    }
}

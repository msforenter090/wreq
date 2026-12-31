using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Tests.Users;
using Wreq.Core.Users;

namespace Wreq.Core.Tests.Links;

/// <summary>The links that are given when an item is created.</summary>
public sealed class NewItemLinksTests
{
    private readonly IItemRepository _items = Substitute.For<IItemRepository>();
    private readonly ILinkRepository _links = Substitute.For<ILinkRepository>();
    private readonly User _ben = TestUsers.User();
    private readonly ItemService _service;
    private readonly LinkEnd _one = LinkServiceTests.End(30, "requirement", 1, version: 2);
    private readonly LinkEnd _two = LinkServiceTests.End(31, "requirement", 2);
    private readonly LinkEnd _criterion = LinkServiceTests.End(32, "acceptanceCriterion", 1);

    public NewItemLinksTests()
    {
        _service = new ItemService(
            LinkServiceTests.LoaderFor(LinkServiceTests.Workflow), _items, _links, new FakeTimeProvider(TestUsers.Now));
        _items.AddAsync(default!, default).ReturnsForAnyArgs(new StoredItem(40, 8));
        _links.FindEndsAsync(5, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
            call => new[] { _one, _two, _criterion }
                .Where(end => call.Arg<IReadOnlyCollection<Guid>>().Contains(end.PublicId)).ToList());
    }

    // AC-52
    [Fact]
    public async Task An_item_is_stored_together_with_its_links()
    {
        Assert.True((await CreateAsync("AC", ("verifies", [IdOf(_one), IdOf(_two)]))).IsSuccess);
        Assert.True((await CreateAsync("REQ", ("derivesFrom", [IdOf(_one)]), ("mentions", [IdOf(_one)]))).IsSuccess);

        await StoredWithAsync(("verifies", 30, 2), ("verifies", 31, 1));
        await StoredWithAsync(("derivesFrom", 30, 2), ("mentions", 30, 2));
    }

    // AC-53
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_required_link_cannot_be_left_out(bool isEmpty)
    {
        var error = (isEmpty ? await CreateAsync("AC", ("verifies", [])) : await CreateAsync("AC")).Error!;

        Assert.Equal((ErrorKind.Invalid, "item.invalid"), (error.Kind, error.Code));
        Assert.Equal(["links.verifies"], error.Problems!.Keys);
        Assert.StartsWith("Required.", Assert.Single(error.Problems["links.verifies"]));
        await _items.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task An_item_without_links_is_fine_when_none_is_required()
    {
        Assert.True((await CreateAsync("REQ")).IsSuccess);

        await StoredWithAsync();
        await _links.DidNotReceiveWithAnyArgs().FindEndsAsync(default, default!, default);
    }

    // AC-70
    [Fact]
    public async Task Each_wrong_link_is_reported_at_its_place()
    {
        var error = (await CreateAsync(
            "AC",
            ("verifies", [IdOf(_one), IdOf(_criterion), Guid.NewGuid().ToString(), "x", null, IdOf(_one).ToUpperInvariant()]),
            ("mentions", [IdOf(_one)]),
            ("nothing", [IdOf(_one)]))).Error!;

        Assert.Equal(
            [
                "links.mentions", "links.nothing", "links.verifies[1]", "links.verifies[2]", "links.verifies[3]",
                "links.verifies[4]", "links.verifies[5]",
            ],
            error.Problems!.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(
            "Has to be of the type 'requirement', but AC-1 is of the type 'acceptanceCriterion'.",
            Assert.Single(error.Problems["links.verifies[1]"]));
        Assert.Equal("Is there twice.", Assert.Single(error.Problems["links.verifies[5]"]));
        await _items.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Wrong_fields_and_wrong_links_are_reported_together()
    {
        var content = new ItemContent(null, new Dictionary<string, object?>());

        var error = (await _service.CreateAsync("SHOP", "AC", content, null, _ben, TestContext.Current.CancellationToken)).Error!;

        Assert.Equal(["fields.title", "links.verifies"], error.Problems!.Keys.Order());
    }

    private static string IdOf(LinkEnd end) => end.PublicId.ToString();

    private Task<Result<TypedItem>> CreateAsync(string type, params (string Type, string?[] Targets)[] links) => _service.CreateAsync(
        "SHOP",
        type,
        new ItemContent(null, new Dictionary<string, object?> { ["title"] = "x" }),
        links.ToDictionary(link => link.Type, IReadOnlyList<string?>? (link) => link.Targets),
        _ben,
        TestContext.Current.CancellationToken);

    private Task StoredWithAsync(params (string Type, int To, int Version)[] links) => _items.Received(1).AddAsync(
        Arg.Is<NewItem>(item => item.Links.Select(l => ValueTuple.Create(l.Type, l.ToItemId, l.ReviewedVersion)).SequenceEqual(links)),
        Arg.Any<CancellationToken>());
}

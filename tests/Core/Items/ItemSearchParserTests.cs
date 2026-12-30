using Wreq.Core.Items;
using Wreq.Core.Workflows;

namespace Wreq.Core.Tests.Items;

public class ItemSearchParserTests
{
    private static KeyValuePair<string, IReadOnlyList<string?>> Q(string key, params string?[] values) => KeyValuePair.Create(key, (IReadOnlyList<string?>)values);

    [Fact]
    public void No_parameters_search_everything()
    {
        var search = ItemSearchParser.Parse([]).Value!;

        Assert.Equal((null, null, null), (search.Type, search.Kind, search.Path));
        Assert.Empty(search.Fields);
    }

    [Fact]
    public void All_parameters_are_read()
    {
        var search = ItemSearchParser.Parse(
        [
            Q("type", "REQ"), Q("kind", "document"), Q("path", "~/requirements/"),
            Q("REQ:field.kind", "functional"), Q("REQ:field.estimate", "3"), Q("q", "delete project"), Q("status", "draft"),
        ]).Value!;

        Assert.Equal("REQ", search.Type);
        Assert.Equal(ItemKind.Document, search.Kind);
        Assert.Equal("/requirements", search.Path!.Value);
        Assert.Equal(("delete project", "draft"), (search.Text, search.Status));
        Assert.Equal([new FieldFilter("REQ", "kind", "functional"), new FieldFilter("REQ", "estimate", "3")], search.Fields);
    }

    [Fact]
    public void Star_prefix_means_every_type()
    {
        var search = ItemSearchParser.Parse([Q("*:field.kind", "functional")]).Value!;

        Assert.Equal(new FieldFilter(FieldFilter.AnyType, "kind", "functional"), Assert.Single(search.Fields));
    }

    [Theory]
    [InlineData("kind", "folder")]
    [InlineData("path", "requirements")]
    [InlineData("colour", "red")]
    [InlineData("REQ:kind", "functional")]
    [InlineData("req:field.kind", "functional")]
    [InlineData("REQ:field.Kind", "functional")]
    [InlineData("type", "")]
    [InlineData("q", "")]
    public void Invalid_parameter_is_reported_at_its_key(string key, string value)
    {
        var result = ItemSearchParser.Parse([Q(key, value)]);

        Assert.False(result.IsSuccess);
        Assert.Equal(key, Assert.Single(result.Error!.Details!).Path);
    }

    [Fact]
    public void Repeated_parameter_is_rejected()
    {
        var result = ItemSearchParser.Parse([Q("REQ:field.kind", "functional", "constraint")]);

        Assert.Equal("REQ:field.kind", Assert.Single(result.Error!.Details!).Path);
    }

    [Theory]
    [InlineData("AC:field.kind")]
    [InlineData("*:field.kind")]
    public void Field_conditions_with_different_prefixes_are_rejected(string second)
    {
        var result = ItemSearchParser.Parse([Q("REQ:field.title", "x"), Q(second, "y")]);

        Assert.Equal(second, Assert.Single(result.Error!.Details!).Path);
    }
}

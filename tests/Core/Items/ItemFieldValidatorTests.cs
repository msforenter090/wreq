using Wreq.Core.Common;
using Wreq.Core.Items;

namespace Wreq.Core.Tests.Items;

public class ItemFieldValidatorTests
{
    private static Dictionary<string, object?> Valid() => new()
    {
        ["title"] = "Pin a project",
        ["kind"] = "functional",
        ["estimate"] = 3L,
        ["text"] = "A project is pinned.",
    };

    private static (IReadOnlyDictionary<string, FieldValue> Values, List<ValidationError> Errors) Validate(Dictionary<string, object?> values)
    {
        var errors = new List<ValidationError>();
        return (ItemFieldValidator.Validate(TestProject.Type("requirement"), values, errors), errors);
    }

    [Fact]
    public void Valid_fields_are_stored_in_the_column_for_their_type()
    {
        var (values, errors) = Validate(Valid());

        Assert.Empty(errors);
        Assert.Equal(["title", "kind", "estimate", "text"], values.Keys);
        Assert.Equal(FieldValue.Text("Pin a project"), values["title"]);
        Assert.Equal(FieldValue.Text("functional"), values["kind"]);
        Assert.Equal(FieldValue.Integer(3), values["estimate"]);
        Assert.Equal(FieldValue.Markdown("A project is pinned."), values["text"]);
    }

    [Fact]
    public void Empty_optional_field_is_left_out()
    {
        var input = Valid();
        input["estimate"] = null;

        var (values, errors) = Validate(input);

        Assert.Empty(errors);
        Assert.False(values.ContainsKey("estimate"));
    }

    [Theory]
    [InlineData("title", null, "Required.")]
    [InlineData("title", "  ", "Required.")]
    [InlineData("title", 5L, "Must be a string.")]
    [InlineData("kind", "other", "Must be one of: functional, constraint.")]
    [InlineData("kind", 1L, "Must be one of: functional, constraint.")]
    [InlineData("estimate", "3", "Must be a whole number.")]
    [InlineData("estimate", 2.5, "Must be a whole number.")]
    [InlineData("estimate", true, "Must be a whole number.")]
    [InlineData("estimate", -1L, "Must be at least 0.")]
    [InlineData("estimate", 101L, "Must be at most 100.")]
    [InlineData("text", 7L, "Must be a string of Markdown.")]
    public void Invalid_value_is_reported_at_its_field(string field, object? value, string message)
    {
        var input = Valid();
        input[field] = value;

        var (_, errors) = Validate(input);

        Assert.Equal(new ValidationError($"fields.{field}", message), Assert.Single(errors));
    }

    [Fact]
    public void Missing_required_field_is_reported()
    {
        var input = Valid();
        input.Remove("text");

        var (_, errors) = Validate(input);

        Assert.Equal(new ValidationError("fields.text", "Required."), Assert.Single(errors));
    }

    [Fact]
    public void Unknown_field_is_reported()
    {
        var input = Valid();
        input["colour"] = "red";

        var (_, errors) = Validate(input);

        Assert.Equal("fields.colour", Assert.Single(errors).Path);
    }
}

A field is a string, Markdown, an enum with a list of allowed values, or a whole number with an optional minimum and maximum. A field can be required.

| Type | Holds | Settings |
|---|---|---|
| `string` | One line of text | |
| `markdown` | Text with formatting | |
| `enum` | One of a list of values | `values` (needed) |
| `integer` | A whole number, 64 bits | `min`, `max` (optional) |

## Rules

- `min` must not be larger than `max`.
- `values` is only allowed for an enum, `min` and `max` only for an integer.
- A `string` with a line break is refused.
- A text with only spaces counts as empty, so it does not fill a required field.

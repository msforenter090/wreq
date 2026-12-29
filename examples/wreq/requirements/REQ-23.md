Field values are stored as one database row per field, in a column for the type of the value, not as JSON.

Each row belongs to one field of one version of an item, and has three columns for the value:

| Field | Text | Integer | Markdown |
|---|---|---|---|
| `title` | Search items | | |
| `estimate` | | 5 | |
| `text` | | | Items can be **searched** |

The database itself refuses a row with a value in two of these columns. An empty optional field has no row.

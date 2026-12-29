The links of a project can be listed, optionally only those of one link type, those that start or end at one item, or those that are suspect.

| Request | Gives |
|---|---|
| `GET /projects/WREQ/links` | All links |
| `...?type=verifies` | Links of one type |
| `...?item=<id>` | Links that start or end at the item |
| `...?suspect=true` | Links to be reviewed |

The conditions can be combined. Each link says the type and the current version of both items.

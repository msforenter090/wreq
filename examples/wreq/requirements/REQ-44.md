An AI coding agent can find and read the requirements of a project through an MCP server, with the same rules as the API. It cannot change anything.

| Tool | Gives |
|---|---|
| `list_projects` | All projects with their key and workflow |
| `describe_project` | The item types with their fields, the link types, and the paths with their number of items |
| `search_items` | Items by words, type, path or status: one line each, with title, type, status, path and id, and at most 50 |
| `get_item` | One item in full, or an older version of it, with its links and acceptance criteria |
| `list_suspect_links` | Links in doubt after a change, with the version last reviewed and the current one |

- The MCP server is part of the API, at the address `/mcp`.
- It can only be reached from the same computer, as long as there are no users.
- Drafts are included. The status is always shown, so an agent can tell a draft from an approved text.

Changing items is a requirement of its own, for later.

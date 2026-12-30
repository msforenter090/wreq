An AI coding agent can also create and change items through the MCP server, with the same checks as the API. This comes after reading, because some things have to be solved first.

| Tool | Does |
|---|---|
| `create_item` | Creates an item together with its links |
| `update_item` | Changes only the fields it is given, and keeps all others |
| `set_status` | Changes the status |
| `add_link`, `remove_link` | Links two items, or removes a link |

- A change names the revision the agent has read. If the item was changed in the meantime, it is refused.
- A refused change says which field is wrong and why, so the agent can correct it.
- Creating and deleting projects, uploading workflows and confirming suspect links stay with people.

## To solve first

- A change is recorded with the user, also when an agent of theirs made it. It has to show that it was the agent.
- The tokens of agents can only read. Some would have to be allowed to write, and the user has to decide which.
- An edit of a draft replaces the text and keeps no old version, so an agent could overwrite what a person wrote.
- An agent could set an item to approved, because there are no roles yet.
- What is only in the database is lost when it is made again from the seed files. An export back to seed files would prevent that.

## Open questions

- Does an agent change items directly, or does it propose a change that a person accepts?

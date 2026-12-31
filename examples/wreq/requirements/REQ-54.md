Every item has a number, which is counted for each item type of a project and shown with the prefix of the type, such as `REQ-42`. People use it in conversations, tests and commits.

- A new item gets the number after the highest one its type has ever had in the project.
- A number is never used again and never changes.
- Seeding keeps the numbers of the seed file.
- The search finds an item by its number, and so does the MCP server.
- The number is no id: addresses, links and changes use the UUID.

Whoever sees a number can guess how many items there are. That is accepted.

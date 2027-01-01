Every address of the API starts with its version, such as `/v1/projects`. Without the version, the address does not exist, and the API answers 404.

- There is one version today, `/v1`. A second one would be there beside it.
- The MCP server (`/mcp`) has no version: an agent reads the list of tools each time it connects.
- The description of the API (`/openapi/v1.json`) and Swagger UI (`/swagger`) are outside of `/v1` too.

Where another requirement names an address, it leaves the version out.

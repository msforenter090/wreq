A program that works with the API today goes on working after an update of wreq. For that, every address starts with the version of the API, such as `/v1/projects`. Where another requirement names an address, it leaves the version out.

| Change | Needs a new version |
|---|---|
| New address, new field in an answer, new optional parameter or field in a request | No |
| New value where there is a list of values, such as a new type of field | No |
| Something is removed or renamed | Yes |
| Something has another type, or can be missing now | Yes |
| Something has to be sent now that was optional | Yes |
| A value means something else than before | Yes |

- A client ignores fields it does not know.
- Every version has an OpenAPI document of its own. The one of the current version is stored with the code, so each change of the API can be seen in the history.
- A change that needs a new version and does not have one is found before it is released, with the place where it breaks something. Only a change of meaning cannot be found that way.
- The MCP server has no version. An agent reads the list of tools each time it connects.

## Put off

While the web UI of wreq is the only client, the API may change in ways that break it, and the web UI is changed together with it. The addresses start with `/v1` already. The stored document and the check come before anybody else uses the API.

## Open questions

- How long does an old version go on working after a new one is there?

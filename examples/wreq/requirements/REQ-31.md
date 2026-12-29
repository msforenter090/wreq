The API reports expected failures as problem details (RFC 9457) with a stable error code. Validation failures list each problem with its path.

```json
{
  "title": "Not Found",
  "status": 404,
  "detail": "Project 'NONE' does not exist.",
  "code": "project.notFound"
}
```

| Status | Used for |
|---|---|
| 400 | Something in the request is wrong. `errors` lists the messages by path |
| 404 | The project, item, version, link or workflow does not exist |
| 409 | The request is fine, but does not fit the current state |
| 413 | The workflow file is too large |

A client can rely on `code`. The texts are for people, and can change.

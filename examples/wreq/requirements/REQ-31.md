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
| 401 | The request has no valid token, or a sign-in was refused |
| 403 | The token is valid, but not allowed to do this |
| 404 | The project, item, version, link or workflow does not exist, or the address itself |
| 405 | The address exists, but not for this method |
| 409 | The request is fine, but does not fit the current state |
| 413 | The request is too large, for example a workflow file |
| 415 | The content type is not the one the address needs |
| 429 | Too many wrong passwords |

The one answer without a code is the 400 for a foreign host name, because such a request is refused before anything looks at it.

A client can rely on `code`. The texts are for people, and can change.

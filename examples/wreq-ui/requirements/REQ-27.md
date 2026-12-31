The UI reads and changes data only through the wreq API, and never opens its database.

```
browser ── server of the UI ── wreq API ── database
```

The address of the API is set with `WreqApi__BaseUrl`. The browser never talks to the API itself.

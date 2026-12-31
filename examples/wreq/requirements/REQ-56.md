Every address that returns a list answers with an object that has the list in `items`, never with a bare list.

```json
{ "items": [ { "key": "WREQ", "name": "wreq" } ] }
```

Something can then be added beside the list, such as a total or where the next page starts, without breaking a client.

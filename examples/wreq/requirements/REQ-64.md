An update of wreq keeps everything that is stored: all versions of all items, links, users and tokens.

- When the data model has changed, the database is converted to the new one.
- Before that, a copy of the database is made.
- If converting fails, the database stays as it was, and wreq says why.

This comes before wreq runs on a server, or has data that is nowhere else. Until then, a database of another data model is made again from the seed files.

## Open questions

- Is the database converted when the new version starts, or only with a command?

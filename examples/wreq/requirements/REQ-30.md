All data is stored in a SQLite database. The database schema is brought up to date when the application starts.

- The file is `wreq.db` in the folder of the API, or what `ConnectionStrings__Wreq` says.
- Changes of the schema convert the data that is stored already.
- Times are stored as whole numbers: milliseconds since 1970.

Files, such as seeds and workflows, are only a way in. Once something is stored, the database is what counts.

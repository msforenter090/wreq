All data is stored in a SQLite database. Its tables are created when the application starts without a database.

- The file is `wreq.db` in the folder of the API, or what `ConnectionStrings__Wreq` says.
- Times are stored as whole numbers: milliseconds since 1970.

Files, such as seeds and workflows, are only a way in. Once something is stored, the database is what counts.

## While wreq is in development

The data model still changes often, and a database made from another data model is not converted. The application refuses to start with it and leaves it as it is; the database is then made again from the seed files.

So what was typed into the web UI has to be exported to the seed files before that. This ends before wreq runs on a server: that an update keeps the stored data is a planned requirement of its own.

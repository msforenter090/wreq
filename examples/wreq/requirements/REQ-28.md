The `seed-workflow` command uploads a workflow file to the database and exits without starting the web server.

```sh
dotnet run --project src/Wreq.Api -- seed-workflow ../../examples/wreq/workflow.yaml
```

- The file is checked like an upload through the API.
- The command says whether a version was created, and which database it used.
- It can be repeated: the same file changes nothing.

| Exit code | Means |
|---|---|
| 0 | Done |
| 1 | The file was refused |
| 2 | The command was used wrongly, or the file does not exist |

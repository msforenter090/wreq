A workflow file can be checked without storing it. The response holds the parsed definition, or the same errors an upload would give.

`POST /workflows/validate` takes the same file as an upload and has the same size limit.

| Response | Means |
|---|---|
| 200 | The file is valid. The body has its definition |
| 400 | The file has problems, listed by path |
| 413 | The file is too large |

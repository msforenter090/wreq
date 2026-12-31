All stored workflows can be listed with their versions, and the definition of each version can be read.

- `GET /workflows` lists every version of every workflow, ordered by name and version.
- `GET /workflows/{name}/{version}` gives the definition of one version, with its item types, fields, statuses and link types.

A definition from a file in schema version 1 is given in the newer form, with the statuses at each item type.

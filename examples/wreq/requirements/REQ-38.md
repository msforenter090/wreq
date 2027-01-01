All stored workflows can be listed with their versions, and the definition of each version can be read.

- `GET /workflows` lists every version of every workflow, ordered by name and version.
- `GET /workflows/{name}/{version}` gives the definition of one version, with its roles, its flow, its item types with their fields, and its link types.

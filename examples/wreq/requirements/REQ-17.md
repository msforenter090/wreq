The API lists the item types of a project with their fields and statuses, optionally only the ordinary items or only the documents.

`GET /projects/{key}/item-types` gives all of them, `?kind=item` only the ordinary items, and `?kind=document` only the documents.

The answer comes from the workflow version the project is pinned to, not from the latest one.

`GET /projects/{key}/workflow` has the same item types as a part of the whole definition, and the web UI uses only that. So this address could be removed, as long as no other client needs it.

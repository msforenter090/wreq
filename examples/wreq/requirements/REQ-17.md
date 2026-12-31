The API lists the item types of a project with their fields and statuses, optionally only the ordinary items or only the documents.

`GET /projects/{key}/item-types` gives all of them, `?kind=item` only the ordinary items, and `?kind=document` only the documents.

The answer comes from the workflow version the project is pinned to, not from the latest one.

Every item records when and by whom it was created and last updated. Times are in UTC with millisecond precision. The API gives the id and the name of the user, never the email address.

| Record | Of an item | Of a version | Of a link |
|---|---|---|---|
| Created, by whom | Yes | Yes | Yes |
| Last updated, by whom | Yes | | |
| Reviewed, by whom | | | Yes |
| Removed, by whom | Yes | | Yes |

A status change and a new path count as an update of the item. When and by whom something was removed is only in the database, because nothing shows it any more.

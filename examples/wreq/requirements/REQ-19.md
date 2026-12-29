An item can be read by its id and updated. An update replaces all fields and is checked like a new item. The path is kept when the update leaves it out.

- An update that leaves out an optional field removes its value.
- An update that leaves out a required field is refused.
- Changing the type of an item is not possible.
- Whether the change creates a new version is decided by the status the item has. The status itself is changed separately.

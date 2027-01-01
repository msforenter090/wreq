An item can be read by its id and updated. An update replaces all fields and is checked like a new item. The path is kept when the update leaves it out.

- An update that leaves out an optional field removes its value.
- An update that leaves out a required field is refused.
- Changing the type of an item is not possible.
- Only a draft can be edited. An item in review or an approved one is refused with the code `item.notDraft`, and has to become a draft first.
- An approved item can still be moved to another path, because a path says nothing about what was approved.

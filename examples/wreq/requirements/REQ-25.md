There is at most one active link of the same type between the same two items in the same direction.

- The same two items can have links of different types.
- For a link type within one item type, such as `derivesFrom`, the opposite direction is a different link.
- A link that was removed does not count: the same link can be made again.
- The database makes sure of this as well, so two requests at the same moment cannot create two links.

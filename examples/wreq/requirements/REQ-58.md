A whole project can be read fast enough to work with it, also when it is large.

The web UI reads all items and links of a project when it is opened, and again after each change. So this time is a part of every click on **Save**.

## How to measure

- The project with 5,000 items that is also used for reading a single item
- All its items and links, read as the web UI does it, 20 times one after the other
- The time from the first request to the end of the last response

## Open questions

- How long may it take?
- What makes it faster: pages, answers without the long texts, or only what has changed since the last time?
- Up to how many items can the map be used? It was made for a few hundred.

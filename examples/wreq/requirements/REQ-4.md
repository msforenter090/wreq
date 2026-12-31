Reading a single item responds within 200 ms at the 95th percentile for a project with 5,000 items.

## How to measure

- A project with 5,000 items, of which some have several versions
- 1,000 reads of single items, chosen at random, one after the other
- The API and its database on one computer, after a few reads to warm up

The time is what the client sees, from the request to the end of the response.

Items, links and users are identified by a UUID outside the server. The integer ids of the database are never shown.

```
GET /projects/WREQ/items/7f0c4e0e-6d0a-4b8e-9a53-0b9e2f0f5a11
```

- In the database an integer is the primary key, and the UUID is a second key.
- An item also has a number for people, such as `REQ-42`. It is no id: addresses, links and changes use the UUID.

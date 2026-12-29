A workflow file sent to the API is limited to 256 KB.

- A larger file is refused with 413 before it is read completely, also when the request does not say how large it is.
- The limit holds for uploading and for validating.
- It does not hold for the `seed-workflow` command, which reads a file of the author's own computer.

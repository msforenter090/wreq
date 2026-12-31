In a seed file, a field can take its text from a Markdown file next to it instead of having it in the YAML.

```yaml
- id: DD-1
  type: designDocument
  title: Architecture
  text: { file: docs/architecture.md }
```

## Rules

- The name is relative to the folder of the seed file and uses `/`.
- A file outside that folder is refused and not read.
- A file that does not exist is reported like every other problem, and nothing is stored.
- Line breaks at the end of the file do not become part of the text.

The file is read once, while seeding. A later change to it does not change the item.

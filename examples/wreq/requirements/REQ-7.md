An invalid workflow file is rejected with all problems found, each with the path of the offending element, e.g. `itemTypes.requirement.prefix`. A YAML syntax error is reported with its line and column.

## Rules

- All problems are reported at once, not only the first one.
- An unknown key is a problem too, so a typing mistake is not ignored silently.
- Nothing is stored when there is a problem.

## Example

```json
{
  "title": "The workflow file is not valid.",
  "status": 400,
  "code": "workflow.invalid",
  "errors": {
    "itemTypes.requirement.prefix": ["Required."]
  }
}
```

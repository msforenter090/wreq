An item with an obsolete status no longer counts when wreq looks for what is missing or in doubt.

The workflow file already names these statuses, such as `obsolete` or `superseded`. So far this only says which items can be removed. Until an obsolete item is removed, it counts like any other: a requirement whose only acceptance criterion is obsolete does not look as if one was missing, and a link to an obsolete requirement can turn suspect and be confirmed.

## Open questions

- Does a link still count when one of its items does not? This matters for links that the workflow requires, and for what is shown as missing.
- Can such a link be suspect?
- Are these items hidden in lists and on the map until somebody asks for them?

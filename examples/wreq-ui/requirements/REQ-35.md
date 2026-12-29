All suspect links of a project can be seen in one place. For each one the user sees what changed in the item it points to since the last review, and can confirm that the link is still valid.

## What the user does

1. Opens the list of suspect links of the project
2. Chooses one, and sees the item it points to as it was at the last review and as it is now
3. Reads the other item, and decides:
   - It still fits: confirms the link
   - It does not fit any more: edits it

## Limits that come from the API

- A link can only be confirmed at the current version of its target.
- The target must have left its initial status, because a draft can still change without a new version.

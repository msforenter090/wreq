All suspect links of a project can be seen in one place. For each one the user sees what changed in the item it points to since the last review, and can confirm that the link is still valid.

## What the user does

1. Opens **Review**, whose name says how many links are suspect
2. Chooses a changed item, and sees what is different since the last review
3. Reads each item that links to it, in the details beside, and decides:
   - It still fits: **Still valid** confirms the link
   - It does not fit any more: **Edit** opens it beside the change

## Rules

- The list is grouped by the item that changed, because one change can turn many links suspect.
- Each link is confirmed on its own. There is no button for all of them, because each one should be looked at.
- Editing the item that links does not confirm the link.
- After the last link of an item, the next changed item is shown.

## Limits that come from the API

- A link can only be confirmed at the current version of its target. If that changed in the meantime, nothing is confirmed and the new difference is shown.
- The target must not be in its initial status. Either it is still being written, or it was set back in order to be changed. The page says so, and the status can be changed in the details.

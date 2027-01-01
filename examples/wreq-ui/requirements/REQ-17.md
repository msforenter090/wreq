The status of an item can be changed right in its details. There is a button for each step that the workflow of the project allows, and it says what happens. The new status is saved at once.

| Status | Buttons |
|---|---|
| `draft` | **Send to review**, **Edit**, **Make obsolete** |
| `in-review` | **Approve**, **Send back to draft** |
| `approved` | **Move to draft as version 2**, **Change path**, **Make obsolete** |
| `obsolete` | **Remove** |

These are the buttons for the workflow of wreq-ui. A workflow without a review has **Approve** at a draft.

- Only **Make obsolete** asks first, because there is no way back: the item cannot be changed any more after that.
- The second click of a double click does nothing. It would meet the next step, which is then in the same place.
- The change is based on the revision that is shown. When the item was changed elsewhere in the meantime, nothing is stored, and the current state is shown with the reason.
- When the API refuses the change, the page says why.
- When the API does not answer, the status goes back to what it was.

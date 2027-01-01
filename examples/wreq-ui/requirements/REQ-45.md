The UI offers only what the user is allowed to do in the open project.

| What the role allows | Offered |
|---|---|
| Nothing but reading | All views, but no buttons to create, edit or link items |
| An action, such as `edit` or `link` | The buttons for it |
| A step of the flow | The button for this step. Without any step, only the status is shown |
| The administrator | Creating and deleting projects, and the page with the users |

The list of projects has only those in which the user has a role.

The rules are in the API, and the UI asks it what is allowed instead of having a list of its own. If the API refuses an action, because the role was changed in the meantime, the page says so and keeps what was typed.

Which roles there are, and what they allow, is in the workflow of the project. Which user has which role has to be in the API first.

## Open questions

- What does a reviewer see who has nothing to review?

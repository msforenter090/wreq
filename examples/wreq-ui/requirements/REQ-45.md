The UI offers only what the user is allowed to do in the open project.

| Role | Offered |
|---|---|
| Reviewer | All views, but no buttons to create, edit or link items. Later, commenting on and approving baselines |
| Author | Everything about items and links |
| Administrator | Creating and deleting projects, and the page with the users |

The list of projects has only those in which the user has a role.

The rules are in the API, and the UI asks it what is allowed instead of having a list of its own. If the API refuses an action, because the role was changed in the meantime, the page says so and keeps what was typed.

Needs roles in the API first.

## Open questions

- What does a reviewer see who has nothing to review?

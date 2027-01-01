The API checks for every request whether the role of the user allows it. What a role can do in a project is in the workflow file:

| Action | In the file |
|---|---|
| Read items, their versions and links | Every role |
| Create items | `can: [create]` |
| Change the fields and the path of an item | `can: [edit]` |
| Add and remove links | `can: [link]` |
| Review suspect links | `can: [review-links]` |
| Remove obsolete items | `can: [remove]` |
| Change the status of an item | The step in `flow` names the role |

Only an administrator can create and delete projects, upload workflows, let a project take over a workflow, and look after users. This is the same everywhere, so no workflow file has it.

- An action that is not allowed is refused with 403, and nothing is changed.
- The API decides. That a client such as the web UI does not offer an action is only a help for the user.
- An administrator who also writes requirements gets a role for that in the project.

Baselines and comments will be more actions, once they exist.

## Open questions

- Should an administrator be able to do everything, without a role in the project?
- Can everybody with a role read drafts, or some only what is approved or in a baseline?
- Can somebody approve what they wrote themselves?

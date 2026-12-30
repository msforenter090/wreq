The API checks for every request whether the role of the user allows it.

| Action | Reviewer | Author | Administrator |
|---|---|---|---|
| Read items, their versions and links | Yes | Yes | Yes |
| Create and change items, their path and status | | Yes | |
| Add and remove links, review suspect links | | Yes | |
| Delete items | | Yes | |
| Make a baseline | | Yes | |
| Comment on a baseline | Yes | Yes | |
| Approve or reject a baseline | Yes | | |
| Create and delete projects | | | Yes |
| Upload workflows | | | Yes |
| Add users, make them inactive, give them roles | | | Yes |

- An action that is not allowed is refused with 403, and nothing is changed.
- The API decides. That a client such as the web UI does not offer an action is only a help for the user.
- An administrator who also writes requirements gets the role of author in that project.

Some of these actions do not exist yet: deleting items, baselines and approvals are requirements of their own.

## Open questions

- Can an author approve as well, for example in a project without a client?
- Should an administrator be able to do everything, without a role in the project?
- Can a reviewer read drafts, or only what is in a baseline?
- Do reviewers see the comments of each other?

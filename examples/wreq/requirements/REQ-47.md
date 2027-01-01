A user has a role in a project, which says what they are there for. Which roles there are is in the workflow file of the project.

- A user can have different roles in different projects, such as author in one and reviewer in another.
- Several users can have the same role in a project. Whoever has a role that may approve can approve.
- Roles are given and taken away at any time. It counts from the next request on.
- A user without a role in a project does not see that it exists. The API answers 404, as for a project that is not there.

There is one role that no workflow file has: the administrator looks after wreq itself, which means its users, projects and workflows. There is always at least one active administrator.

What each role can do is a requirement of its own.

## Open questions

- Can one user have several roles in the same project?
- Who gives the roles of a project: only an administrator, or its authors too?
- What happens to a user whose role is gone after the project took over a changed workflow?

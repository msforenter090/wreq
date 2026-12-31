A role says what a user is there for. There are three.

| Role | For | Applies to |
|---|---|---|
| Reviewer | Clients, who read and approve the requirements | One project |
| Author | People who write the requirements | One project |
| Administrator | Whoever looks after wreq: users, projects and workflows | All of wreq |

- A user can have different roles in different projects, such as author in one and reviewer in another.
- A user without a role in a project does not see that it exists. The API answers 404, as for a project that is not there.
- Only an administrator gives and takes away roles. It counts from the next request on.
- There is always at least one active administrator.

What each role can do is a requirement of its own.

## Open questions

- Can one user be author and reviewer in the same project?
- Are three fixed roles enough, or does a workflow file need to declare its own?

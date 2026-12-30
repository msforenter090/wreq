Everyone who uses wreq has a user of their own and signs in with it. Every change is recorded with the user who made it, instead of one fixed name.

| A user has | For |
|---|---|
| Name | Shown wherever wreq says who did something |
| Email address | Signing in. No two users have the same one |
| Active or not | Only an active user can sign in |

- Without signing in, nothing can be read or changed. The API answers 401.
- A user is never deleted, only made inactive, because old versions, reviews and approvals still name them.
- The first administrator is made with a command when wreq is set up. All other users are added by an administrator.

## Open questions

- How do people sign in: with a password, or with an account they have already?
- How does an AI agent sign in: with a user of its own, or on behalf of a person?
- Can a client be invited by email?

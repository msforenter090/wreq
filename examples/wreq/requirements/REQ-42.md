Everyone who uses wreq has a user of their own and signs in with it. Every change is recorded with the user who made it.

| A user has | For |
|---|---|
| Name | Shown wherever wreq says who did something |
| Email address | Signing in. No two users have the same one, and the API shows it only to the user |
| Password | Signing in |
| Active or not | Only an active user can sign in |

- Without signing in, nothing can be read or changed. The API answers 401.
- A sign-in ends when the user signs out, or when it was not used for 14 days.
- Making a user inactive, or giving them a new password, ends all their sign-ins at once.
- A user is never deleted, only made inactive, because old versions, reviews and approvals still name them.
- Commands add users, set forgotten passwords, and make users inactive or active again. They ask for the password, so that it does not stay in the history of the shell.
- Users, their sign-ins and tokens are kept when the database is made again from the seed files. If the tables of the users themselves have changed, that is not possible, and the command says so.
- What comes from a seed file is recorded under a user named "Seed files". Nobody can sign in with it.

## Later

- Until users have roles, every user can do everything.
- An administrator adds users in the web UI. The first one is still made with a command.
- The name and the email address of a user can be changed. Today no command does that.
- A new user could be invited by email, and set the password themselves.

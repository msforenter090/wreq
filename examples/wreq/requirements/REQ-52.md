Whoever gets a copy of the database, or tries out passwords, does not get into wreq.

- A password has at least 12 characters. There are no other rules about which characters it needs.
- The database has only a hash of each password, made by the password hasher of ASP.NET Core.
- The database has only a hash of each token. Tokens are long random texts, so they cannot be guessed.
- A wrong password, an unknown email address and an inactive user get the same answer, in about the same time. So nobody can find out who has a user.
- After 5 wrong passwords in a row, the email address has to wait a minute. This counts for unknown addresses too.

## What it does not cover

Passwords and tokens can be read on their way when the connection is not encrypted. So wreq needs HTTPS before it is used over a network.

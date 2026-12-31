A user creates tokens for the AI agents that work for them. An agent sends its token with every request, and reads the requirements for that user.

- A token has a name that says what it is for, such as "Claude Code on my laptop".
- It can only read. The API refuses every change made with it, not only the MCP server.
- The token is shown once, when it is created. After that, nobody can see it again.
- It ends after 90 days. When creating it, the user can choose another number, from 1 to 365.
- The user sees all their tokens, with the day each was last used, and can withdraw each of them. This counts from the next request on.
- Making the user inactive stops their tokens too. A new password does not, so that the agents go on working.

A token cannot create other tokens, and cannot see or change the account of the user.

## Later

Agents that change items need a token that is allowed to, and a record that shows it was an agent.

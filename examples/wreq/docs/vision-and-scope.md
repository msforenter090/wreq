wreq keeps the requirements of a software project under control: what was agreed, how it changed, and what a change affects. It is a small, self-hosted alternative to tools such as Codebeamer.

## The problem

Requirements in Markdown files work until

- a client has to approve them, and nobody knows which text was approved,
- a change to one requirement quietly affects others,
- an AI coding agent needs to know what is required, and finds three versions of it.

## For whom

| Who | Wants |
|---|---|
| Author | Write requirements and their acceptance criteria, and see what a change affects |
| Client | Read the requirements, and approve a fixed state of them |
| AI coding agent | Find the requirement that belongs to the code it writes |

## In scope

- Requirements, acceptance criteria, tests, decisions and documents, as each project defines them in its workflow file
- Every version of every item
- Links between items, and marking those that a change puts in doubt
- Baselines that clients review and approve
- An API for everything, used by the web UI, and an MCP server through which AI agents read the requirements

## Out of scope

- Planning work: tasks, sprints and time
- Running tests. A test is described here, and its result can be written up as a report
- Word documents, PDFs and pictures, for now

## How we know it works

wreq is used for its own requirements. If something about it is annoying, we notice first.

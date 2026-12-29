# Plan: Requirements management backend (draft 5, frontend deferred)

## Goal
- A backend and API for functional and non-functional requirements, for multiple authors and their clients
- Roles: admin, author (edits items), reviewer/client (comments, approves); permissions per project
- Core features: traceability links, suspect-link impact analysis, baselines, review and approval records, change reports
- Frontend comes later; until then the API is tested with HTTP tests and a REST client

## Stack (decided)
- .NET (current LTS), ASP.NET Core Minimal APIs, built-in OpenAPI document generation
- Auth: ASP.NET Core Identity or JWT bearer tokens, with role and project policies
- Database is the source of truth: EF Core with SQLite to start, PostgreSQL later
- YamlDotNet plus a JSON Schema check for workflow files
- Blob storage behind an `IBlobStore` interface: local disk now, Amazon S3 later (attachments, baseline documents)
- Tests: xUnit with WebApplicationFactory and a fresh database per test run

## Workflow file (slim version for now)
- One YAML file per project, validated against a schema when it is uploaded
- Each workflow version is stored and never changed; editing the file creates version N+1
- A project is pinned to one workflow version when it is created and keeps it
- Fixed content for now: item types `requirement` (kind: functional / non-functional / constraint) and `acceptanceCriterion`
- Link types: `verifies` (acceptance criterion to requirement) and `derivesFrom` (requirement to requirement); both mark links suspect when the target changes
- Statuses: draft, in-review, approved, obsolete

## Data model
- Workflows (id, name, version, yaml, hash); Projects (pinned workflow version); Users and Memberships (role per project)
- Items (id like REQ-042, type, project) and ItemVersions (one row per edit, never overwritten; fields stored as JSON)
- Links (from, to, type, the version of the target the link was last reviewed against)
- Baselines (the version each item had at that point); Approvals (baseline, reviewer, decision, timestamp, comment)

## Phases
1. Scaffold: solution layout (Api, Core, Infrastructure, Tests), analyzers, xUnit, CLAUDE.md for the project
2. Workflow files: YAML parsing, schema check, versioned storage, pin a workflow version to a project
3. Auth and users: accounts, tokens, project membership and role checks
4. Items API: create and edit with version history, optimistic concurrency (409 on a stale version), status changes, search
5. Links and traceability: link API, upstream and downstream queries, suspect detection, "mark reviewed"
6. Baselines: snapshot, diff between two baselines as a change report, HTML/PDF export
7. Review and approval: clients modelled as users with the reviewer role (no external access yet); comments, approve or reject a baseline, audit log
8. Agent access: MCP server (official C# SDK) over the same core; optional Markdown export to Git

## Midpoint goals (later)
- User-defined item types, fields, link types and transitions; per-role transition permissions
- Process rules (for example, no approval without an acceptance criterion)
- Upgrading a project to a newer workflow version after checking that its data fits
- How approvals are recorded: a timestamp plus baseline hash, or a formal signature (decide later)
- Frontend, S3 storage, PostgreSQL, ReqIF import/export, Jira sync
- Client access: reviewer invitations (magic links or email), so clients can log in themselves
- Public deployment: HTTPS, secrets management, rate limiting, security review of auth and reviewer access

## Deployment
- For now: runs locally, for one user (you); SQLite file and local blob storage
- Keep it deployable from the start: configuration through appsettings and environment variables, no hard-coded paths
- Later: a public server, so clients can reach the review endpoints

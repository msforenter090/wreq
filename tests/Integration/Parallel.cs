using Xunit.Sdk;
using Xunit.v3;

// Every test has a database and a server of its own, so all of them can run at the same time.
[assembly: Parallelization(Mode = ParallelMode.All)]

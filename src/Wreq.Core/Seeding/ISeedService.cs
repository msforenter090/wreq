using Wreq.Core.Common;

namespace Wreq.Core.Seeding;

public interface ISeedService
{
    /// <summary>
    /// Creates the seed's project on its stored workflow, then its items, then its links, through the same services the API uses.
    /// A project that already exists is filled only when it is empty and pinned to the seed's workflow.
    /// Stops at the first failure; the caller runs it in a transaction so nothing is left half done.
    /// </summary>
    Task<Result<SeedResult>> SeedAsync(SeedDefinition seed, CancellationToken ct = default);
}

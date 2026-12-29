using Microsoft.EntityFrameworkCore;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Infrastructure.Repositories;

internal sealed class EfWorkflowRepository(WreqDbContext db) : IWorkflowRepository
{
    public async Task<StoredWorkflow?> GetLatestAsync(string name, CancellationToken ct = default)
    {
        var record = await db.Workflows.AsNoTracking()
            .Where(w => w.Name == name)
            .OrderByDescending(w => w.Version)
            .FirstOrDefaultAsync(ct);
        return record is null ? null : ToModel(record);
    }

    public async Task<StoredWorkflow?> GetAsync(string name, int version, CancellationToken ct = default)
    {
        var record = await db.Workflows.AsNoTracking().SingleOrDefaultAsync(w => w.Name == name && w.Version == version, ct);
        return record is null ? null : ToModel(record);
    }

    public async Task<IReadOnlyList<StoredWorkflow>> ListAsync(CancellationToken ct = default)
    {
        var records = await db.Workflows.AsNoTracking().OrderBy(w => w.Name).ThenBy(w => w.Version).ToListAsync(ct);
        return [.. records.Select(ToModel)];
    }

    public async Task<bool> TryAddAsync(StoredWorkflow workflow, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        var record = new WorkflowRecord
        {
            Name = workflow.Name,
            Version = workflow.Version,
            Yaml = workflow.Yaml,
            Hash = workflow.Hash,
            CreatedAtUtc = workflow.CreatedAtUtc,
        };
        db.Workflows.Add(record);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            // Unique index on (Name, Version): another upload got this version first.
            db.Entry(record).State = EntityState.Detached;
            return false;
        }
    }

    private static StoredWorkflow ToModel(WorkflowRecord r) => new(r.Name, r.Version, r.Yaml, r.Hash, r.CreatedAtUtc);
}

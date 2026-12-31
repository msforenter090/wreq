using Microsoft.EntityFrameworkCore;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Infrastructure.Workflows;

public sealed class WorkflowRepository(WreqDbContext db) : IWorkflowRepository
{
    public async Task<IReadOnlyList<WorkflowVersion>> ListAsync(CancellationToken ct) => await db.Workflows
        .OrderBy(w => w.Name).ThenBy(w => w.Version)
        .Select(w => new WorkflowVersion(
            w.Id, w.Name, w.Version, w.CreatedAtUtc, new UserRef(w.CreatedBy.PublicId, w.CreatedBy.Name)))
        .ToListAsync(ct);

    public Task<WorkflowFile?> FindAsync(string name, int? version, CancellationToken ct) => db.Workflows
        .Where(w => w.Name == name && (version == null || w.Version == version))
        .OrderByDescending(w => w.Version)
        .Select(w => new WorkflowFile(
            new WorkflowVersion(
                w.Id, w.Name, w.Version, w.CreatedAtUtc, new UserRef(w.CreatedBy.PublicId, w.CreatedBy.Name)),
            w.File))
        .FirstOrDefaultAsync(ct);

    public async Task<int?> AddAsync(NewWorkflow workflow, CancellationToken ct)
    {
        var row = new WorkflowRow
        {
            Name = workflow.Name,
            Version = workflow.Version,
            File = workflow.File,
            CreatedAtUtc = workflow.CreatedAtUtc,
            CreatedById = workflow.CreatedById,
        };
        db.Workflows.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
            return row.Id;
        }
        catch (DbUpdateException e) when (e.IsTaken(nameof(db.Workflows), nameof(WorkflowRow.Version)))
        {
            return null;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}

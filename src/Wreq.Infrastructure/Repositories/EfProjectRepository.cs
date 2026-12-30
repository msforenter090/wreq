using Microsoft.EntityFrameworkCore;
using Wreq.Core.Projects;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Infrastructure.Repositories;

internal sealed class EfProjectRepository(WreqDbContext db) : IProjectRepository
{
    public async Task<StoredProject?> GetAsync(string key, CancellationToken ct = default) =>
        await ToModel(db.Projects.Where(p => p.Key == key)).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<StoredProject>> ListAsync(CancellationToken ct = default) =>
        await ToModel(db.Projects.OrderBy(p => p.Key)).ToListAsync(ct);

    public Task<bool> ExistsAsync(string key, CancellationToken ct = default) =>
        db.Projects.AnyAsync(p => p.Key == key, ct);

    public async Task<bool> TryAddAsync(StoredProject project, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        var workflowId = await db.Workflows
            .Where(w => w.Name == project.WorkflowName && w.Version == project.WorkflowVersion)
            .Select(w => (int?)w.Id)
            .SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException(
                $"Workflow '{project.WorkflowName}' version {project.WorkflowVersion} does not exist.");

        var record = new ProjectRecord
        {
            Key = project.Key,
            Name = project.Name,
            WorkflowId = workflowId,
            CreatedAtUtc = project.CreatedAtUtc,
        };
        db.Projects.Add(record);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            // Unique index on Key: the key was taken between the service's check and this insert.
            db.Entry(record).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<bool> DeleteAsync(string key, CancellationToken ct = default)
    {
        // SQLite takes the write lock when the transaction starts, so nothing can be added to the project in between.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var id = await db.Projects.Where(p => p.Key == key).Select(p => (int?)p.Id).SingleOrDefaultAsync(ct);
        if (id is null)
        {
            return false;
        }

        // What refers to other rows goes first. Field values go with their version (ON DELETE CASCADE).
        var items = db.Items.Where(i => i.ProjectId == id);
        await db.Links.Where(l => l.ProjectId == id).ExecuteDeleteAsync(ct);
        await db.ItemVersions.Where(v => items.Any(i => i.Id == v.ItemId)).ExecuteDeleteAsync(ct);
        await items.ExecuteDeleteAsync(ct);
        await db.Projects.Where(p => p.Id == id).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    // Filter and sort on ProjectRecord first: EF Core cannot translate a Where or OrderBy after this projection.
    private static IQueryable<StoredProject> ToModel(IQueryable<ProjectRecord> projects) =>
        projects.AsNoTracking().Select(p =>
            new StoredProject(p.Key, p.Name, p.Workflow.Name, p.Workflow.Version, p.CreatedAtUtc));
}

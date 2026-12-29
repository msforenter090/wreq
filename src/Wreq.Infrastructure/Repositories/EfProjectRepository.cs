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

    // Filter and sort on ProjectRecord first: EF Core cannot translate a Where or OrderBy after this projection.
    private static IQueryable<StoredProject> ToModel(IQueryable<ProjectRecord> projects) =>
        projects.AsNoTracking().Select(p =>
            new StoredProject(p.Key, p.Name, p.Workflow.Name, p.Workflow.Version, p.CreatedAtUtc));
}

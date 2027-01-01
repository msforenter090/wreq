using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Infrastructure.Projects;

public sealed class ProjectRepository(WreqDbContext db) : IProjectRepository
{
    private static readonly Expression<Func<ProjectRow, Project>> _toProject = p => new Project(
        p.Id,
        p.Key,
        p.Name,
        new WorkflowVersion(
            p.Workflow.Id,
            p.Workflow.Name,
            p.Workflow.Version,
            p.Workflow.CreatedAtUtc,
            new UserRef(p.Workflow.CreatedBy.PublicId, p.Workflow.CreatedBy.Name)),
        p.CreatedAtUtc,
        new UserRef(p.CreatedBy.PublicId, p.CreatedBy.Name));

    public async Task<IReadOnlyList<Project>> ListAsync(CancellationToken ct) =>
        await db.Projects.OrderBy(p => p.Key).Select(_toProject).ToListAsync(ct);

    public Task<Project?> FindAsync(string key, CancellationToken ct) =>
        db.Projects.Where(p => p.Key == key).Select(_toProject).SingleOrDefaultAsync(ct);

    public async Task<int?> AddAsync(NewProject project, CancellationToken ct)
    {
        var row = ProjectRow.New(project);
        db.Projects.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
            return row.Id;
        }
        catch (DbUpdateException e) when (e.IsTaken(nameof(db.Projects), nameof(ProjectRow.Key)))
        {
            return null;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<bool> ChangeWorkflowAsync(int projectId, int fromId, int toId, CancellationToken ct) => await db.Projects
        .Where(p => p.Id == projectId && p.WorkflowId == fromId)
        .ExecuteUpdateAsync(project => project.SetProperty(p => p.WorkflowId, toId), ct) > 0;

    public async Task<bool> DeleteAsync(string key, CancellationToken ct) =>
        await db.Projects.Where(p => p.Key == key).ExecuteDeleteAsync(ct) > 0;
}

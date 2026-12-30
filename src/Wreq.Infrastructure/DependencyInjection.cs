using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Users;
using Wreq.Core.Workflows;
using Wreq.Infrastructure.Persistence;
using Wreq.Infrastructure.Repositories;

namespace Wreq.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers the database and the EF Core data providers behind the Core repository interfaces.</summary>
    public static IServiceCollection AddWreqInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<WreqDbContext>(o => o.UseSqlite(connectionString));
        services.AddScoped<IWorkflowRepository, EfWorkflowRepository>();
        services.AddScoped<IProjectRepository, EfProjectRepository>();
        services.AddScoped<IItemRepository, EfItemRepository>();
        services.AddScoped<ILinkRepository, EfLinkRepository>();
        services.AddScoped<IUserRepository, EfUserRepository>();
        services.AddScoped<ITokenRepository, EfTokenRepository>();
        return services;
    }
}

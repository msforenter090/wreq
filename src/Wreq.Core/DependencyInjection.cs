using Microsoft.Extensions.DependencyInjection;
using Wreq.Core.Projects;
using Wreq.Core.Workflows;

namespace Wreq.Core;

public static class DependencyInjection
{
    /// <summary>Registers the services. The data providers (repositories) come from the infrastructure layer.</summary>
    public static IServiceCollection AddWreqCore(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IWorkflowService, WorkflowService>();
        services.AddScoped<IProjectService, ProjectService>();
        return services;
    }
}

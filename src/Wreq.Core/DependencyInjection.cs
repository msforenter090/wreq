using Microsoft.Extensions.DependencyInjection;
using Wreq.Core.Items;
using Wreq.Core.Links;
using Wreq.Core.Projects;
using Wreq.Core.Seeding;
using Wreq.Core.Users;
using Wreq.Core.Workflows;

namespace Wreq.Core;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the services. The data providers (repositories) come from the infrastructure layer; <see cref="ICurrentUser"/>
    /// and <see cref="IPasswordHasher"/> from the program.
    /// </summary>
    public static IServiceCollection AddWreqCore(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IWorkflowService, WorkflowService>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IItemService, ItemService>();
        services.AddScoped<ILinkService, LinkService>();
        services.AddScoped<ISeedService, SeedService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddSingleton<SignInAttempts>();
        return services;
    }
}

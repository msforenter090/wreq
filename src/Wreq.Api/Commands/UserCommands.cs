using Wreq.Core.Common;
using Wreq.Core.Users;
using Wreq.Infrastructure.Persistence;

namespace Wreq.Api.Commands;

/// <summary>
/// Commands that look after the users, until there is a page for it:
/// <list type="bullet">
/// <item><c>add-user &lt;email&gt; &lt;name&gt;</c> and <c>set-password &lt;email&gt;</c> ask for the password.</item>
/// <item><c>deactivate-user &lt;email&gt;</c> and <c>activate-user &lt;email&gt;</c>.</item>
/// <item><c>copy-users &lt;older database&gt;</c>: for a database that was made again.</item>
/// </list>
/// </summary>
public static class UserCommands
{
    public const string Add = "add-user";
    public const string SetPassword = "set-password";
    public const string Deactivate = "deactivate-user";
    public const string Activate = "activate-user";
    public const string Copy = "copy-users";

    /// <summary>What to do when nobody can sign in yet.</summary>
    public const string AddFirst = $"There is no user yet. Add yourself: dotnet run --project src/Wreq.Api -- {Add} <email> \"<name>\"";

    /// <param name="args">The command name, then its arguments.</param>
    /// <param name="readPassword">Asks the given question and returns the answer; null when there is none.</param>
    /// <returns>The process exit code: 0 when done, 1 when the command failed. Null when this is not one of the commands here.</returns>
    public static async Task<int?> RunAsync(
        IServiceProvider services,
        IReadOnlyList<string> args,
        Func<string, string?> readPassword,
        TextWriter output,
        TextWriter error,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(readPassword);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserService>();
        Result<UserReference> result;
        string done;
        switch (args)
        {
            case [Add, var email, var name]:
                if (await AskForPasswordAsync(readPassword, error) is not { } first)
                {
                    return 1;
                }

                result = await users.AddAsync(new NewUser(email, name, first), ct);
                done = "can sign in now.";
                break;
            case [SetPassword, var email]:
                if (await AskForPasswordAsync(readPassword, error) is not { } changed)
                {
                    return 1;
                }

                result = await users.SetPasswordAsync(email, changed, ct);
                done = "has a new password. All earlier sign-ins have ended.";
                break;
            case [Deactivate, var email]:
                result = await users.SetActiveAsync(email, false, ct);
                done = "can no longer sign in. All sign-ins and tokens are gone.";
                break;
            case [Activate, var email]:
                result = await users.SetActiveAsync(email, true, ct);
                done = "can sign in again.";
                break;
            case [Copy, var file]:
                return await CopyAsync(scope.ServiceProvider, users, file, output, error, ct);
            default:
                return null;
        }

        if (!result.IsSuccess)
        {
            await SeedCommands.WriteAsync(error, result.Error!);
            return 1;
        }

        await output.WriteLineAsync($"{result.Value!.Name} {done}");
        return 0;
    }

    private static async Task<string?> AskForPasswordAsync(Func<string, string?> readPassword, TextWriter error)
    {
        var password = readPassword($"Password (at least {UserRules.MinPasswordLength} characters): ");
        if (password is not null && password == readPassword("The same password again: "))
        {
            return password;
        }

        await error.WriteLineAsync(password is null ? "Nothing was changed." : "The two passwords are not the same. Nothing was changed.");
        return null;
    }

    private static async Task<int> CopyAsync(
        IServiceProvider services, IUserService users, string file, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var path = Path.GetFullPath(file);
        if (!File.Exists(path))
        {
            await error.WriteLineAsync($"File not found: {path}");
            return 1;
        }

        if (await users.AnyAsync(ct))
        {
            await error.WriteLineAsync("This database has users already. Nothing was changed.");
            return 1;
        }

        await output.WriteLineAsync(await UserCopy.CopyAsync(services.GetRequiredService<WreqDbContext>(), path, ct) switch
        {
            null => $"No users copied: the older database has none, or stores them in another way.\n{AddFirst}",
            0 => AddFirst,
            1 => "Copied 1 user, with the sign-ins and tokens.",
            var count => $"Copied {count} users, with their sign-ins and tokens.",
        });
        return 0;
    }
}

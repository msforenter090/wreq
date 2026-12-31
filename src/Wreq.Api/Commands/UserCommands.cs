using Wreq.Core;
using Wreq.Core.Users;
using Wreq.Infrastructure;
using Wreq.Infrastructure.Users;

namespace Wreq.Api.Commands;

/// <summary>Each command returns what it has done, in words.</summary>
internal static class UserCommands
{
    public static async Task<Result<string>> AddAsync(
        IServiceProvider services, ITerminal terminal, string[] values, CancellationToken ct)
    {
        var users = services.GetRequiredService<IUserService>();
        var (email, name) = (values[0], values[1]);
        var check = await users.CheckNewAsync(email, name, ct);
        if (!check.IsSuccess)
        {
            return check.Error;
        }

        var password = AskNewPassword(terminal);
        if (!password.IsSuccess)
        {
            return password.Error;
        }

        var added = await users.AddAsync(email, name, password.Value, ct);
        return added.IsSuccess ? $"{added.Value.Name} was added, and can sign in now." : added.Error;
    }

    public static async Task<Result<string>> SetPasswordAsync(
        IServiceProvider services, ITerminal terminal, string[] values, CancellationToken ct)
    {
        var users = services.GetRequiredService<IUserService>();
        var user = await users.FindAsync(values[0], ct);
        if (!user.IsSuccess)
        {
            return user.Error;
        }

        var password = AskNewPassword(terminal);
        if (!password.IsSuccess)
        {
            return password.Error;
        }

        var changed = await users.SetPasswordAsync(values[0], password.Value, ct);
        return changed.IsSuccess
            ? $"{changed.Value.Name} has a new password, and has to sign in again. The tokens of their agents go on working."
            : changed.Error;
    }

    public static async Task<Result<string>> DeactivateAsync(
        IServiceProvider services, ITerminal terminal, string[] values, CancellationToken ct)
    {
        var user = await services.GetRequiredService<IUserService>().SetActiveAsync(values[0], isActive: false, ct);
        return user.IsSuccess ? $"{user.Value.Name} is inactive, and signed out everywhere." : user.Error;
    }

    public static async Task<Result<string>> ActivateAsync(
        IServiceProvider services, ITerminal terminal, string[] values, CancellationToken ct)
    {
        var user = await services.GetRequiredService<IUserService>().SetActiveAsync(values[0], isActive: true, ct);
        return user.IsSuccess
            ? $"{user.Value.Name} is active and can sign in. The tokens of their agents work again until their day."
            : user.Error;
    }

    public static async Task<Result<string>> CopyAsync(
        IServiceProvider services, ITerminal terminal, string[] values, CancellationToken ct)
    {
        var older = DatabaseFile.At(values[0]);
        var copied = await services.GetRequiredService<UserCopy>().CopyFromAsync(older, ct);
        return copied.IsSuccess
            ? $"{(copied.Value == 1 ? "1 user was" : $"{copied.Value} users were")} copied, with their tokens."
            : copied.Error;
    }

    private static Result<string> AskNewPassword(ITerminal terminal)
    {
        var password = terminal.AskPassword("Password: ");
        if (terminal.IsInteractive && terminal.AskPassword("The same password again: ") != password)
        {
            return new Error(ErrorKind.Invalid, "user.invalid", "The two passwords are not the same. Nothing was changed.");
        }

        return password ?? "";
    }
}

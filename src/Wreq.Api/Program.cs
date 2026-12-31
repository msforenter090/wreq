using Wreq.Api;
using Wreq.Api.Commands;

// A word at the beginning is a command, such as "add-user". Everything else is a setting for the web server.
return args is [var first, ..] && !first.StartsWith('-')
    ? await CommandLine.RunAsync(args, new SystemTerminal(), CancellationToken.None)
    : await WreqApp.RunAsync(args);

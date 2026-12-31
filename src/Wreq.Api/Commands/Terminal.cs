using System.Text;

namespace Wreq.Api.Commands;

/// <summary>What a command reads and writes. Tests have their own.</summary>
public interface ITerminal
{
    TextWriter Out { get; }

    TextWriter Error { get; }

    /// <summary>Asks for a password without showing it. Null when there is nobody to ask.</summary>
    string? AskPassword(string question);

    /// <summary>Whether a person types, who can make a typing mistake without seeing it.</summary>
    bool IsInteractive { get; }
}

public sealed class SystemTerminal : ITerminal
{
    public TextWriter Out => Console.Out;

    public TextWriter Error => Console.Error;

    public bool IsInteractive => !Console.IsInputRedirected;

    public string? AskPassword(string question)
    {
        if (!IsInteractive)
        {
            return Console.In.ReadLine();
        }

        // The first look at the keyboard takes a moment, in which the terminal still shows what is typed. So that comes before the
        // question, not after it.
        _ = Console.KeyAvailable;
        Console.Error.Write(question);
        var typed = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    Console.Error.WriteLine();
                    return typed.ToString();
                case ConsoleKey.Backspace when typed.Length > 0:
                    typed.Length--;
                    break;
                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        typed.Append(key.KeyChar);
                    }

                    break;
            }
        }
    }
}

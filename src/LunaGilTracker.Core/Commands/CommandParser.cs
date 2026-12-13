namespace LunaGilTracker.Core.Commands;

/// <summary>What a typed command asks for.</summary>
public enum CommandAction
{
    /// <summary>Show or hide the gil tracker front page.</summary>
    ToggleMain,

    /// <summary>Open the settings window.</summary>
    OpenConfig,

    /// <summary>Run a price check (the same as the Check prices button).</summary>
    Check,

    /// <summary>Show or hide the ledger window.</summary>
    Ledger,

    /// <summary>Show the help text.</summary>
    Help,

    /// <summary>Show or hide the Check prices window.</summary>
    Prices,
}

/// <summary>Turns the text after the command name into an action.</summary>
public static class CommandParser
{
    /// <summary>The command name.</summary>
    public const string CommandName = "/lgt";

    /// <summary>The help text, one chat line each.</summary>
    public static IReadOnlyList<string> HelpLines { get; } = new[]
    {
        "Luna Gil Tracker commands:",
        "/lgt - show or hide the gil tracker",
        "/lgt prices - show or hide the price watch list",
        "/lgt ledger - show or hide the ledger",
        "/lgt check - check prices now",
        "/lgt config - open the settings",
    };

    /// <summary>Parses the arguments typed after the command name. Case does not matter; anything but exactly one known word is help.</summary>
    /// <param name="args">The text after the command name, or null.</param>
    /// <returns>The action.</returns>
    public static CommandAction Parse(string? args)
    {
        var word = (args ?? string.Empty).Trim();
        if (word.Length == 0)
        {
            return CommandAction.ToggleMain;
        }

        if (word.Equals("prices", StringComparison.OrdinalIgnoreCase))
        {
            return CommandAction.Prices;
        }

        if (word.Equals("config", StringComparison.OrdinalIgnoreCase))
        {
            return CommandAction.OpenConfig;
        }

        if (word.Equals("check", StringComparison.OrdinalIgnoreCase))
        {
            return CommandAction.Check;
        }

        if (word.Equals("ledger", StringComparison.OrdinalIgnoreCase))
        {
            return CommandAction.Ledger;
        }

        return CommandAction.Help;
    }
}

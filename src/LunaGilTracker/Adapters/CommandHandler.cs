using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using LunaGilTracker.Core.Commands;
using LunaGilTracker.Core.Diagnostics;

namespace LunaGilTracker.Adapters;

/// <summary>Registers the /lgt command, parses what was typed with the Core parser and calls the matching action. No decisions are made here.</summary>
public sealed class CommandHandler : IDisposable
{
    private readonly ICommandManager _commands;
    private readonly IChatGui _chat;
    private readonly IPluginLog _log;
    private readonly Action _toggleMain;
    private readonly Action _openSettings;
    private readonly Action _runCheck;
    private readonly Action _toggleLedger;
    private readonly Action _togglePrices;
    private bool _registered;
    private bool _disposed;
    private bool _errorLogged;

    /// <summary>Registers the command. If /lgt is already taken a warning is logged once; registration is still attempted, and a refusal is logged.</summary>
    /// <param name="commands">The Dalamud command manager.</param>
    /// <param name="chat">Chat output for the help lines.</param>
    /// <param name="log">The plugin log.</param>
    /// <param name="toggleMain">Shows or hides the gil tracker front page.</param>
    /// <param name="openSettings">Opens the settings window.</param>
    /// <param name="runCheck">Runs a price check.</param>
    /// <param name="toggleLedger">Shows or hides the ledger window.</param>
    /// <param name="togglePrices">Shows or hides the price watch list; when null the main toggle is used.</param>
    public CommandHandler(ICommandManager commands, IChatGui chat, IPluginLog log, Action toggleMain, Action openSettings, Action runCheck, Action toggleLedger, Action? togglePrices = null)
    {
        _commands = commands;
        _chat = chat;
        _log = log;
        _toggleMain = toggleMain;
        _openSettings = openSettings;
        _runCheck = runCheck;
        _toggleLedger = toggleLedger;
        _togglePrices = togglePrices ?? toggleMain;

        if (_commands.Commands.ContainsKey(CommandParser.CommandName))
        {
            _log.Warning("[LGT] {0} is already registered by another plugin; ours may not take effect.", CommandParser.CommandName);
        }

        var info = new CommandInfo(OnCommand)
        {
            // One command per line in Dalamud's plugin list: the chat help's own lines, past its title and the bare command.
            HelpMessage = "Show or hide the gil tracker.\n" + string.Join("\n", CommandParser.HelpLines.Skip(2)),
        };
        _registered = _commands.AddHandler(CommandParser.CommandName, info);
        if (!_registered)
        {
            _log.Warning("[LGT] Could not register {0}.", CommandParser.CommandName);
        }
    }

    /// <summary>Removes the command if this instance registered it.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_registered)
        {
            _commands.RemoveHandler(CommandParser.CommandName);
            _registered = false;
        }
    }

    private void OnCommand(string command, string args)
    {
        try
        {
            switch (CommandParser.Parse(args))
            {
                case CommandAction.ToggleMain:
                    _toggleMain();
                    break;
                case CommandAction.OpenConfig:
                    _openSettings();
                    break;
                case CommandAction.Check:
                    _runCheck();
                    break;
                case CommandAction.Prices:
                    _togglePrices();
                    break;
                case CommandAction.Ledger:
                    _toggleLedger();
                    break;
                default:
                    foreach (var line in CommandParser.HelpLines)
                    {
                        _chat.Print(line);
                    }

                    break;
            }
        }
        catch (Exception ex)
        {
            if (!_errorLogged)
            {
                _errorLogged = true;
                _log.Error("[LGT] The {Command} command failed: {Error}", CommandParser.CommandName, LogScrub.Error(ex));
            }
        }
    }
}

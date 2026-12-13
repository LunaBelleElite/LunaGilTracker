namespace LunaGilTracker.Core.Ledger.Model;

/// <summary>Which timing setting of <see cref="LedgerSettings"/> a settings control edits.</summary>
public enum LedgerWindowSetting
{
    /// <summary><see cref="LedgerSettings.PairWindow"/>.</summary>
    PairWindow,

    /// <summary><see cref="LedgerSettings.ExplainWindow"/>.</summary>
    ExplainWindow,

    /// <summary><see cref="LedgerSettings.DuplicateWindow"/>.</summary>
    DuplicateWindow,

    /// <summary><see cref="LedgerSettings.TransferWindow"/>.</summary>
    TransferWindow,

    /// <summary><see cref="LedgerSettings.RetainerVisitGap"/>.</summary>
    RetainerVisitGap,
}

/// <summary>One on/off switch of <see cref="LedgerSettings"/>, with the wording the settings window shows.</summary>
/// <param name="Label">The checkbox label.</param>
/// <param name="Explanation">One plain sentence saying what the switch does.</param>
/// <param name="Get">Reads the switch.</param>
/// <param name="With">Returns a copy of the settings with the switch set.</param>
public sealed record LedgerSwitch(
    string Label, string Explanation, Func<LedgerSettings, bool> Get, Func<LedgerSettings, bool, LedgerSettings> With);

/// <summary>
/// The pure part of the ledger section of the settings window: switch wording, the allowed range of each number, and
/// range repair. Every method returns a new <see cref="LedgerSettings"/>; none mutates.
/// </summary>
public static class LedgerSettingsUi
{
    /// <summary>The fewest days of retainer snapshots that may be kept.</summary>
    public const int MinKeepDays = 1;

    /// <summary>The most days of retainer snapshots that may be kept.</summary>
    public const int MaxKeepDays = 365;

    /// <summary>Every on/off switch, in display order.</summary>
    public static IReadOnlyList<LedgerSwitch> Switches { get; } = new[]
    {
        new LedgerSwitch("Capture automatically",
            "Turns all automatic recording on or off; adding entries by hand works either way.",
            s => s.Enabled, (s, v) => s with { Enabled = v }),
        new LedgerSwitch("Record unexplained gil changes",
            "Keeps a line for gil that moved and nothing else explains (rewards, mail, repairs, teleports).",
            s => s.RecordUnexplainedGilChanges, (s, v) => s with { RecordUnexplainedGilChanges = v }),
        new LedgerSwitch("Label changes from game messages",
            "Names an unexplained change from the game's own log message when it sent one.",
            s => s.LabelFromGameMessages, (s, v) => s with { LabelFromGameMessages = v }),
        new LedgerSwitch("Label changes from context",
            // 2026-12-12 (v0.6.0): was "Guesses a cause (teleport, repair, melding) from what you were doing; marked as probable."
            "Guesses a cause from what you were doing (a teleport or zone change, a chocobo taxi, melding materia, housing or the summoning bell); marked as probable.",
            s => s.LabelFromContext, (s, v) => s with { LabelFromContext = v }),
        new LedgerSwitch("Record vendor trades",
            "Records items bought from and sold to NPC shops.",
            s => s.RecordVendorTrades, (s, v) => s with { RecordVendorTrades = v }),
        new LedgerSwitch("Detect retainer sales from messages",
            "Records a retainer sale when the game announces it.",
            s => s.DetectRetainerSalesFromMessages, (s, v) => s with { DetectRetainerSalesFromMessages = v }),
        new LedgerSwitch("Infer retainer sales from inventory",
            "Cross-checks retainer sales by comparing what each retainer holds between visits.",
            s => s.InferRetainerSalesFromInventory, (s, v) => s with { InferRetainerSalesFromInventory = v }),
    };

    /// <summary>The label, wording and unit of one timing setting.</summary>
    /// <param name="setting">The timing setting.</param>
    /// <returns>The label, a one-line explanation and the allowed range in seconds.</returns>
    public static (string Label, string Explanation, int MinSeconds, int MaxSeconds) Describe(LedgerWindowSetting setting) => setting switch
    {
        LedgerWindowSetting.PairWindow => ("Wait for a purchase confirmation (seconds)", "How long a purchase request waits for its confirmation.", 1, 120),
        LedgerWindowSetting.ExplainWindow => ("Wait to explain a gil change (seconds)", "How long a gil change waits for something to explain it.", 1, 120),
        LedgerWindowSetting.DuplicateWindow => ("Treat repeat confirmations as one within (seconds)", "Two identical confirmations this close count as one event.", 1, 30),
        LedgerWindowSetting.TransferWindow => ("Match opposite gil changes within (seconds)", "Two opposite gil changes this close count as a transfer.", 1, 30),
        LedgerWindowSetting.RetainerVisitGap => ("End a retainer visit after this long quiet (seconds)", "A retainer visit ends when you leave the summoning bell, or after this long with no sign of the retainer.", 5, 600),
        _ => throw new ArgumentOutOfRangeException(nameof(setting)),
    };

    /// <summary>
    /// The text a timing setting's widget id was built from before its label was reworded; kept so the id does not
    /// change when the label does. Never shown.
    /// </summary>
    /// <param name="setting">The timing setting.</param>
    /// <returns>The old label text.</returns>
    public static string IdKey(LedgerWindowSetting setting) => setting switch
    {
        LedgerWindowSetting.PairWindow => "Purchase pairing window (seconds)",
        LedgerWindowSetting.ExplainWindow => "Explain window (seconds)",
        LedgerWindowSetting.DuplicateWindow => "Duplicate window (seconds)",
        LedgerWindowSetting.TransferWindow => "Transfer window (seconds)",
        LedgerWindowSetting.RetainerVisitGap => "Retainer visit gap (seconds)",
        _ => throw new ArgumentOutOfRangeException(nameof(setting)),
    };

    /// <summary>Reads a timing setting as whole seconds.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="setting">Which timing setting.</param>
    /// <returns>The value in whole seconds.</returns>
    public static int SecondsOf(LedgerSettings settings, LedgerWindowSetting setting) => (int)Math.Round(Get(settings, setting).TotalSeconds);

    /// <summary>Sets a timing setting from seconds, clamped to that setting's range.</summary>
    /// <param name="settings">The settings to copy.</param>
    /// <param name="setting">Which timing setting.</param>
    /// <param name="seconds">The wanted value.</param>
    /// <returns>A copy with the clamped value.</returns>
    public static LedgerSettings WithSeconds(LedgerSettings settings, LedgerWindowSetting setting, int seconds)
    {
        var (_, _, min, max) = Describe(setting);
        var value = TimeSpan.FromSeconds(Math.Clamp(seconds, min, max));
        return setting switch
        {
            LedgerWindowSetting.PairWindow => settings with { PairWindow = value },
            LedgerWindowSetting.ExplainWindow => settings with { ExplainWindow = value },
            LedgerWindowSetting.DuplicateWindow => settings with { DuplicateWindow = value },
            LedgerWindowSetting.TransferWindow => settings with { TransferWindow = value },
            _ => settings with { RetainerVisitGap = value },
        };
    }

    /// <summary>Sets the retainer snapshot retention, clamped to <see cref="MinKeepDays"/> to <see cref="MaxKeepDays"/>.</summary>
    /// <param name="settings">The settings to copy.</param>
    /// <param name="days">The wanted number of days.</param>
    /// <returns>A copy with the clamped value.</returns>
    public static LedgerSettings WithKeepDays(LedgerSettings settings, int days) =>
        settings with { RetainerSnapshotKeepDays = Math.Clamp(days, MinKeepDays, MaxKeepDays) };

    /// <summary>
    /// Replaces a null settings object with the defaults and clamps every number into its range, so a hand-edited or
    /// damaged configuration file still yields usable values.
    /// </summary>
    /// <param name="settings">The loaded settings, possibly null.</param>
    /// <returns>Settings with every number in range.</returns>
    public static LedgerSettings Repair(LedgerSettings? settings)
    {
        var s = settings ?? LedgerSettings.Default;
        foreach (var w in Enum.GetValues<LedgerWindowSetting>())
        {
            s = WithSeconds(s, w, SecondsOf(s, w));
        }

        return WithKeepDays(s, s.RetainerSnapshotKeepDays);
    }

    private static TimeSpan Get(LedgerSettings s, LedgerWindowSetting setting) => setting switch
    {
        LedgerWindowSetting.PairWindow => s.PairWindow,
        LedgerWindowSetting.ExplainWindow => s.ExplainWindow,
        LedgerWindowSetting.DuplicateWindow => s.DuplicateWindow,
        LedgerWindowSetting.TransferWindow => s.TransferWindow,
        _ => s.RetainerVisitGap,
    };
}

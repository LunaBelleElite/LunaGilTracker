namespace LunaGilTracker.Core.Models;

/// <summary>The global rule, retention, cache and capture settings, with the defaults the user accepted.</summary>
public sealed record RuleSettings
{
    /// <summary>UTC days before the current day that feed the median.</summary>
    public int MedianWindowDays { get; init; } = 14;

    /// <summary>Minimum days with a value before the below-typical rule runs.</summary>
    public int MinDays { get; init; } = 5;

    /// <summary>Fraction below typical that fires the rule (0.10 is ten percent).</summary>
    public double PercentBelow { get; init; } = 0.10;

    /// <summary>Sales per day under which the thin-sales note appears.</summary>
    public double ThinSalesPerDay { get; init; } = 1.0;

    /// <summary>Data older than this carries the stale note.</summary>
    public TimeSpan StaleAfter { get; init; } = TimeSpan.FromHours(24);

    /// <summary>Whether thin sales suppress the flag rather than only add a note.</summary>
    public bool SuppressOnThinSales { get; init; }

    /// <summary>Days of history kept at full resolution before rolling up.</summary>
    public int FullResolutionDays { get; init; } = 30;

    /// <summary>Days of daily rollups kept; 0 means forever.</summary>
    public int RollupKeepDays { get; init; }

    /// <summary>How long a Universalis snapshot satisfies the per-item cache.</summary>
    public TimeSpan CacheWindow { get; init; } = TimeSpan.FromHours(1);

    /// <summary>In-game capture events for the same key within this window are merged.</summary>
    public TimeSpan CaptureCoalesce { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>A new in-game snapshot within this window of the previous one replaces it.</summary>
    public TimeSpan CaptureReplace { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Whether passive capture records only watched items.</summary>
    public bool OnlyRecordWatched { get; init; }

    /// <summary>Which figure flags are judged against: the entry's own scope figure (default) or the data-center figure.</summary>
    public Settings.JudgeBy JudgeBy { get; init; } = Settings.JudgeBy.OwnScope;
}

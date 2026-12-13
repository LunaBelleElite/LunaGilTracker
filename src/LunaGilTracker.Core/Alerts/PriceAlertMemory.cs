namespace LunaGilTracker.Core.Alerts;

/// <summary>
/// Remembers what was alerted, so one hit is said once. A series is said again when its price drops below the lowest
/// price alerted, its target changes, or a check saw it above target since. Held in memory only: a plugin reload forgets
/// everything. Safe to call from any thread.
/// </summary>
public sealed class PriceAlertMemory
{
    private readonly object _gate = new();
    private readonly Dictionary<PriceAlertKey, (long Price, long Target)> _said = new();

    /// <summary>Picks the hits to alert now and records them; forgets the series that re-armed.</summary>
    /// <param name="findings">What one check found. Series it does not mention are left as they are.</param>
    /// <returns>The alerts to send, in the order found.</returns>
    public IReadOnlyList<PriceAlert> Filter(PriceAlertFindings findings)
    {
        lock (_gate)
        {
            foreach (var key in findings.Rearm)
            {
                _said.Remove(key);
            }

            var send = new List<PriceAlert>();
            foreach (var hit in findings.Hits)
            {
                if (_said.TryGetValue(hit.Key, out var last) && hit.Price >= last.Price && hit.Target == last.Target)
                {
                    continue;
                }

                _said[hit.Key] = (hit.Price, hit.Target);
                send.Add(hit);
            }

            return send;
        }
    }
}

using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Balance;

/// <summary>One observation of a character's gil balance.</summary>
/// <param name="Character">Whose gil it is.</param>
/// <param name="At">When the balance was observed (compared as an instant).</param>
/// <param name="Gil">The balance at that instant.</param>
public sealed record GilSnapshot(CharacterKey Character, DateTimeOffset At, long Gil);

using LunaGilTracker.Core.Ledger.Model;

namespace LunaGilTracker.Core.Ledger.Inference;

/// <summary>What a gil-related game message says happened.</summary>
public enum GilCause : byte
{
    /// <summary>A retainer sold a listing.</summary>
    RetainerSale,

    /// <summary>A mannequin item sold.</summary>
    MannequinSale,

    /// <summary>Market proceeds were entrusted to a retainer (no amount).</summary>
    SalesEntrusted,

    /// <summary>An NPC vendor purchase.</summary>
    VendorBuy,

    /// <summary>An NPC vendor sale.</summary>
    VendorSell,

    /// <summary>An NPC buy-back.</summary>
    VendorBuyBack,

    /// <summary>A mannequin purchase of several items.</summary>
    MannequinPurchase,

    /// <summary>An item donated for gil.</summary>
    Donation,

    /// <summary>Gil spent for an unnamed fee.</summary>
    SpentGeneric,

    /// <summary>A repair cost.</summary>
    Repair,

    /// <summary>Gil received for repairs made.</summary>
    RepairIncome,

    /// <summary>A gil reward.</summary>
    Reward,

    /// <summary>A duty gil bonus.</summary>
    DutyReward,

    /// <summary>Gil taken from a mail.</summary>
    Mail,

    /// <summary>Gil attached to a mail.</summary>
    MailAttach,

    /// <summary>Gil recovered from a mail.</summary>
    MailRecover,

    /// <summary>Gil placed into the company chest.</summary>
    CompanyChestIn,

    /// <summary>Gil removed from the company chest.</summary>
    CompanyChestOut,

    /// <summary>Gil handed over in a trade.</summary>
    HandOver,

    /// <summary>Gil received in a trade.</summary>
    Receive,

    /// <summary>Gil entrusted to a retainer (no amount).</summary>
    RetainerEntrust,

    /// <summary>Gil withdrawn from a retainer (no amount).</summary>
    RetainerWithdraw,
}

/// <summary>How far a row's message can be trusted to name the cause of an inexact gil change.</summary>
public enum CauseStrength : byte
{
    /// <summary>The message only ever fires for this cause.</summary>
    High,

    /// <summary>The message may fire without the gil moving; only an exact amount may be claimed.</summary>
    Medium,
}

/// <summary>One gil-related log message row and where each of its values sits.</summary>
/// <param name="LogMessageId">The log message row id.</param>
/// <param name="Cause">What the message means.</param>
/// <param name="Sign">+1 gil gained, -1 gil spent, 0 no amount.</param>
/// <param name="AmountIndex">0-based parameter index of the gil amount, or null when there is none.</param>
/// <param name="ItemIndex">0-based index of the item parameter, or null.</param>
/// <param name="QuantityIndex">0-based index of the quantity parameter, or null.</param>
/// <param name="TownIndex">0-based index of the town parameter, or null.</param>
/// <param name="ListedPriceIndex">0-based index of the listed unit price, or null.</param>
/// <param name="RequiresGilItem">When true the row maps only when the item parameter is 1 (gil).</param>
/// <param name="Strength">How far the row can be trusted.</param>
/// <param name="Verified">True once an in-game check has confirmed the row.</param>
public sealed record GilCauseRow(
    uint LogMessageId,
    GilCause Cause,
    int Sign,
    int? AmountIndex,
    int? ItemIndex,
    int? QuantityIndex,
    int? TownIndex,
    int? ListedPriceIndex,
    bool RequiresGilItem,
    CauseStrength Strength,
    bool Verified);

/// <summary>A log message read through its row.</summary>
/// <param name="Row">The row that matched.</param>
/// <param name="Amount">The gil amount, never negative; null when the row has no amount.</param>
/// <param name="ItemId">The base item id after HQ normalisation, or null.</param>
/// <param name="IsHq">True when the item id carried the HQ offset.</param>
/// <param name="Quantity">The quantity, or null.</param>
/// <param name="TownId">The town id, or null.</param>
/// <param name="ListedUnitPrice">The listed unit price, or null.</param>
/// <param name="At">When the message arrived.</param>
public sealed record MappedGilCause(
    GilCauseRow Row,
    long? Amount,
    uint? ItemId,
    bool IsHq,
    int? Quantity,
    uint? TownId,
    long? ListedUnitPrice,
    DateTimeOffset At);

/// <summary>
/// The table from a game log message to a typed gil cause. Pure data and reading rules. Every row ships unverified until
/// an in-game check confirms it; flipping a row to verified is a one-line change here. Each row's sheet text is summarised
/// in the comment beside it. Indexes are 0-based (the sheet's placeholders are 1-based).
/// </summary>
public static class GilCauseMap
{
    private const uint HqOffset = 1_000_000;

    private static GilCauseRow Row(
        uint id, GilCause cause, int sign, int? amount, CauseStrength strength,
        int? item = null, int? quantity = null, int? town = null, int? listed = null, bool gilItem = false) =>
        new(id, cause, sign, amount, item, quantity, town, listed, gilItem, strength, Verified: false);

    private static readonly GilCauseRow[] AllRows =
    {
        // Retainer sales: single item / stack sold in the town's markets for n gil after fees.
        Row(748, GilCause.RetainerSale, 1, 4, CauseStrength.High, item: 1, quantity: 2, town: 0, listed: 3),
        Row(745, GilCause.RetainerSale, 1, 4, CauseStrength.High, item: 1, quantity: 2, town: 0, listed: 3),

        // Mannequin sales: one item sold / several items sold.
        Row(6081, GilCause.MannequinSale, 1, 1, CauseStrength.High, item: 0),
        Row(6082, GilCause.MannequinSale, 1, 0, CauseStrength.High),

        // Gil earned from market sales was entrusted to the retainer (no amount; a hint only).
        Row(4578, GilCause.SalesEntrusted, 0, null, CauseStrength.High),

        // NPC shops: you purchase / you sell / buy back; item 0, quantity 1, gil 2.
        Row(1687, GilCause.VendorBuy, -1, 2, CauseStrength.High, item: 0, quantity: 1),
        Row(1688, GilCause.VendorSell, 1, 2, CauseStrength.High, item: 0, quantity: 1),
        Row(1689, GilCause.VendorBuyBack, -1, 2, CauseStrength.High, item: 0, quantity: 1),

        // Mannequin purchase of several items, grand total.
        Row(6080, GilCause.MannequinPurchase, -1, 0, CauseStrength.High),

        // Donate an item and receive gil.
        Row(7993, GilCause.Donation, 1, 2, CauseStrength.High, item: 0, quantity: 1),

        // You spent n gil (teleport fees among others).
        Row(4590, GilCause.SpentGeneric, -1, 0, CauseStrength.Medium),

        // Repairs: cost n gil (may show without being paid) / you receive gil for repairs made.
        Row(1396, GilCause.Repair, -1, 0, CauseStrength.Medium),
        Row(10106, GilCause.RepairIncome, 1, 0, CauseStrength.High),

        // Rewards: you obtain n gil / you receive n gil / Preferred+ World bonus.
        Row(1258, GilCause.Reward, 1, 0, CauseStrength.High),
        Row(1605, GilCause.Reward, 1, 0, CauseStrength.High),
        Row(1798, GilCause.Reward, 1, 0, CauseStrength.High),
        Row(1417, GilCause.Reward, 1, 0, CauseStrength.High),

        // Duty bonus: parameter 0 is experience, parameter 1 is gil.
        Row(2163, GilCause.DutyReward, 1, 1, CauseStrength.High),
        Row(2244, GilCause.DutyReward, 1, 1, CauseStrength.High),
        Row(2246, GilCause.DutyReward, 1, 1, CauseStrength.High),

        // You obtain n item: gil only when the item parameter is 1.
        Row(657, GilCause.Reward, 1, 0, CauseStrength.Medium, item: 1, gilItem: true),
        Row(3538, GilCause.Reward, 1, 0, CauseStrength.Medium, item: 1, gilItem: true),
        Row(3599, GilCause.Reward, 1, 0, CauseStrength.Medium, item: 1, gilItem: true),
        Row(4592, GilCause.Reward, 1, 0, CauseStrength.Medium, item: 1, gilItem: true),
        Row(4593, GilCause.Reward, 1, 0, CauseStrength.Medium, item: 1, gilItem: true),

        // Mail: gil taken from a message / attached to a message / recovered from a message.
        Row(28, GilCause.Mail, 1, 0, CauseStrength.High),
        Row(673, GilCause.MailAttach, -1, 0, CauseStrength.High),
        Row(675, GilCause.MailRecover, 1, 0, CauseStrength.High),

        // Company chest: gil placed into / removed from it.
        Row(1853, GilCause.CompanyChestIn, -1, 0, CauseStrength.High),
        Row(1856, GilCause.CompanyChestOut, 1, 0, CauseStrength.High),

        // Hand over / receive gil (the event is not known).
        Row(10921, GilCause.HandOver, -1, 0, CauseStrength.Medium),
        Row(10923, GilCause.Receive, 1, 0, CauseStrength.Medium),

        // Gil entrusted to / withdrawn from a retainer (no amount; a transfer marker).
        Row(737, GilCause.RetainerEntrust, -1, null, CauseStrength.High),
        Row(736, GilCause.RetainerWithdraw, 1, null, CauseStrength.High),
    };

    private static readonly Dictionary<uint, GilCauseRow> ById = AllRows.ToDictionary(r => r.LogMessageId);

    /// <summary>Every row, in table order.</summary>
    public static IReadOnlyList<GilCauseRow> Rows { get; } = AllRows;

    /// <summary>The ids of every row, for the adapter's filter.</summary>
    public static IReadOnlySet<uint> KnownIds { get; } = new HashSet<uint>(ById.Keys);

    /// <summary>
    /// Reads a message through its row. The amount comes from the row's own amount index; a missing, null or negative
    /// amount, or a gil-item row whose item parameter is not 1, gives null rather than a guess. Never throws.
    /// </summary>
    /// <param name="message">The copied message.</param>
    /// <returns>The mapped cause, or null for an unknown id or an unreadable amount.</returns>
    public static MappedGilCause? TryMap(CapturedLogMessage message)
    {
        if (message is null || !ById.TryGetValue(message.LogMessageId, out var row))
        {
            return null;
        }

        var ints = message.IntParams ?? Array.Empty<int?>();

        long? amount = null;
        if (row.AmountIndex is { } amountIndex)
        {
            var raw = At(ints, amountIndex);
            if (raw is null or < 0)
            {
                return null;
            }

            amount = raw.Value;
        }

        if (row.RequiresGilItem && (row.ItemIndex is not { } gilIndex || At(ints, gilIndex) != 1))
        {
            return null;
        }

        uint? itemId = null;
        var isHq = false;
        if (row.ItemIndex is { } itemIndex && !row.RequiresGilItem && At(ints, itemIndex) is { } item and >= 0)
        {
            isHq = (uint)item >= HqOffset;
            itemId = isHq ? (uint)item - HqOffset : (uint)item;
        }

        int? quantity = row.QuantityIndex is { } qi && At(ints, qi) is { } q and >= 0 ? q : null;
        uint? town = row.TownIndex is { } ti && At(ints, ti) is { } t and >= 0 ? (uint)t : null;
        long? listed = row.ListedPriceIndex is { } li && At(ints, li) is { } l and >= 0 ? l : null;

        return new MappedGilCause(row, amount, itemId, isHq, quantity, town, listed, message.At);
    }

    private static int? At(IReadOnlyList<int?> values, int index) =>
        index >= 0 && index < values.Count ? values[index] : null;
}

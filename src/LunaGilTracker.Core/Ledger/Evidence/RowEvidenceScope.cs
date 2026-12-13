using LunaGilTracker.Core.Ledger.Inference;

namespace LunaGilTracker.Core.Ledger.Evidence;

/// <summary>
/// Which message rows row evidence is about: only those whose amount is compared with the gil change seen, the shop and
/// mannequin purchase rows and the rows that label a gil change. Retainer and mannequin sale rows (748, 745, 6081, 6082)
/// carry no gil check and would count falsely as exact; the retainer transfer and sales-entrusted rows have no amount.
/// A cause added later counts only once it is listed here.
/// </summary>
public static class RowEvidenceScope
{
    private static readonly HashSet<uint> Ids = GilCauseMap.Rows.Where(r => Counts(r.Cause)).Select(r => r.LogMessageId).ToHashSet();

    /// <summary>Whether evidence is counted, and used, for a cause.</summary>
    /// <param name="cause">The cause.</param>
    /// <returns>True for a row whose amount is compared with gil.</returns>
    public static bool Counts(GilCause cause) => cause is
        GilCause.VendorBuy or GilCause.VendorSell or GilCause.VendorBuyBack or GilCause.MannequinPurchase or GilCause.Donation
        or GilCause.SpentGeneric or GilCause.Repair or GilCause.RepairIncome or GilCause.Reward or GilCause.DutyReward
        or GilCause.Mail or GilCause.MailAttach or GilCause.MailRecover or GilCause.CompanyChestIn
        or GilCause.CompanyChestOut or GilCause.HandOver or GilCause.Receive;

    /// <summary>Whether evidence is counted, and used, for a row id of the cause map; false for an id the map does not have.</summary>
    /// <param name="logMessageId">The log message row id.</param>
    /// <returns>True for a row whose amount is compared with gil.</returns>
    public static bool Counts(uint logMessageId) => Ids.Contains(logMessageId);
}

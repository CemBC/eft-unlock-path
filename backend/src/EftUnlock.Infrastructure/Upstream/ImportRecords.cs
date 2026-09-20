namespace EftUnlock.Infrastructure.Upstream;

public enum DiagnosticSeverity { Warning, Error }
public sealed record ImportDiagnostic(DiagnosticSeverity Severity, string Code, string Path, string Message);
public sealed record ImportResult(ImportData? Data, IReadOnlyList<ImportDiagnostic> Diagnostics)
{
    public bool IsValid => Data is not null;
}

// All IDs below are external IDs. Phase 4 resolves internal relational keys.
public sealed record ImportItem(string TarkovId, string Name, string? ShortName, string? IconUrl);
public sealed record ImportTrader(string TarkovId, string Name, string? ImageUrl);
public sealed record ImportTask(string TarkovId, string Name, string? TraderId, int? MinPlayerLevel, string? Faction, string? WikiUrl);
public sealed record ImportPrerequisite(string TaskId, string RequiredTaskId, IReadOnlyList<string> RequiredStatuses);
public sealed record ImportTraderRequirement(string TaskId, string? SourceRequirementId, string TraderId, string RequirementType, string CompareMethod, decimal Value);
public sealed record ImportGlobalVariableRequirement(string TaskId, string SourceConditionId, string VariableId, string CompareMethod, decimal Value);
public sealed record ImportDialogueRequirement(string TaskId, string SourceConditionId);
public sealed record ImportDialogueTrader(string TaskId, string SourceConditionId, string TraderId);
public enum ImportOfferType { MoneySale, Barter }
public sealed record MoneySaleKey(string GameMode, string OfferedItemId, string TraderId, int MinTraderLevel, string TaskUnlockId, string CurrencyItemId);
public sealed record ImportOffer(string GameMode, ImportOfferType SourceType, string? ExternalOfferId,
    string OfferedItemId, string TraderId, int MinTraderLevel, string TaskUnlockId, string? CurrencyItemId, int? BuyLimit)
{
    public MoneySaleKey? MoneyKey => SourceType == ImportOfferType.MoneySale && CurrencyItemId is not null
        ? new(GameMode, OfferedItemId, TraderId, MinTraderLevel, TaskUnlockId, CurrencyItemId) : null;
}

public sealed record ImportData(string GameMode,
    IReadOnlyList<ImportItem> Items,
    IReadOnlyList<ImportTrader> Traders,
    IReadOnlyList<ImportTask> Tasks,
    IReadOnlyList<ImportPrerequisite> TaskPrerequisites,
    IReadOnlyList<ImportTraderRequirement> TaskTraderRequirements,
    IReadOnlyList<ImportGlobalVariableRequirement> TaskGlobalVariableRequirements,
    IReadOnlyList<ImportDialogueRequirement> TaskDialogueRequirements,
    IReadOnlyList<ImportDialogueTrader> TaskDialogueRequirementTraders,
    IReadOnlyList<ImportOffer> TraderOffers);

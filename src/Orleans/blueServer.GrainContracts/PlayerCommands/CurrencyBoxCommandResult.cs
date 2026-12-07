namespace blueServer.GrainContracts.PlayerCommands;

public enum CurrencyBoxCommandStatus
{
    Used = 0,
    PlayerNotFound = 1,
    BoxNotFound = 2,
    InsufficientQuantity = 3,
    ItemTemplateNotFound = 4,
    ItemTemplateInactive = 5,
    IdempotencyConflict = 6,
    ConcurrencyConflict = 7
}

public enum CurrencyBoxCommandCurrency
{
    Gold = 1,
    Gem = 2
}

[GenerateSerializer]
public sealed record CurrencyBoxCommandResult(
    [property: Id(0)] CurrencyBoxCommandStatus Status,
    [property: Id(1)] CurrencyBoxCommandSnapshot? Snapshot);

[GenerateSerializer]
public sealed record CurrencyBoxCommandSnapshot
{
    [Id(0)]
    public required Guid RequestId { get; init; }

    [Id(1)]
    public required int ItemTemplateId { get; init; }

    [Id(2)]
    public required int UsedQuantity { get; init; }

    [Id(3)]
    public required int QuantityAfter { get; init; }

    [Id(4)]
    public required CurrencyBoxCommandCurrency CurrencyType { get; init; }

    [Id(5)]
    public required int GrantedAmount { get; init; }

    [Id(6)]
    public required int CurrentGold { get; init; }

    [Id(7)]
    public required int CurrentGem { get; init; }

    [Id(8)]
    public required DateTime ProcessedAt { get; init; }
}

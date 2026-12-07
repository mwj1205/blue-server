namespace blueServer.GrainContracts.PlayerCommands;

public interface IPlayerCommandGrain : IGrainWithIntegerKey
{
    Task<CurrencyBoxCommandResult> UseCurrencyBoxAsync(
        int itemTemplateId,
        int quantity,
        Guid requestId,
        CancellationToken cancellationToken = default);
}

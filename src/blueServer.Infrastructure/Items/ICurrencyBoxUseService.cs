namespace blueServer.Infrastructure.Items;

public interface ICurrencyBoxUseService
{
    Task<CurrencyBoxUseResult> UseAsync(
        long playerId,
        CurrencyBoxUseRequest request,
        CancellationToken cancellationToken = default);
}

using blueServer.Domain.Currencies;
using blueServer.GrainContracts.PlayerCommands;
using blueServer.Infrastructure.Items;
using Orleans;

namespace blueServer.OrleansClient.PlayerCommands;

public sealed class OrleansCurrencyBoxUseService(IGrainFactory grainFactory) : ICurrencyBoxUseService
{
    public async Task<CurrencyBoxUseResult> UseAsync(
        long playerId,
        CurrencyBoxUseRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerId);
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var grain = grainFactory.GetGrain<IPlayerCommandGrain>(playerId);
        // 실패 시 직접 DB 호출로 우회하지 않는다. Silo에서 이미 커밋했을 수 있다.
        var result = await grain.UseCurrencyBoxAsync(
            request.ItemTemplateId,
            request.Quantity,
            request.RequestId,
            cancellationToken);

        return ToServiceResult(result);
    }

    private static CurrencyBoxUseResult ToServiceResult(CurrencyBoxCommandResult result)
    {
        var status = result.Status switch
        {
            CurrencyBoxCommandStatus.Used => CurrencyBoxUseStatus.Used,
            CurrencyBoxCommandStatus.PlayerNotFound => CurrencyBoxUseStatus.PlayerNotFound,
            CurrencyBoxCommandStatus.BoxNotFound => CurrencyBoxUseStatus.BoxNotFound,
            CurrencyBoxCommandStatus.InsufficientQuantity => CurrencyBoxUseStatus.InsufficientQuantity,
            CurrencyBoxCommandStatus.ItemTemplateNotFound => CurrencyBoxUseStatus.ItemTemplateNotFound,
            CurrencyBoxCommandStatus.ItemTemplateInactive => CurrencyBoxUseStatus.ItemTemplateInactive,
            CurrencyBoxCommandStatus.IdempotencyConflict => CurrencyBoxUseStatus.IdempotencyConflict,
            CurrencyBoxCommandStatus.ConcurrencyConflict => CurrencyBoxUseStatus.ConcurrencyConflict,
            _ => throw new InvalidOperationException($"Unknown currency box command status: {result.Status}.")
        };

        if (result.Snapshot is not { } snapshot)
        {
            return new CurrencyBoxUseResult(status, null);
        }

        var currency = snapshot.CurrencyType switch
        {
            CurrencyBoxCommandCurrency.Gold => CurrencyType.Gold,
            CurrencyBoxCommandCurrency.Gem => CurrencyType.Gem,
            _ => throw new InvalidOperationException($"Unknown currency type: {snapshot.CurrencyType}.")
        };
        return new CurrencyBoxUseResult(
            status,
            new CurrencyBoxUseSnapshot(
                RequestId: snapshot.RequestId,
                ItemTemplateId: snapshot.ItemTemplateId,
                UsedQuantity: snapshot.UsedQuantity,
                QuantityAfter: snapshot.QuantityAfter,
                CurrencyType: currency,
                GrantedAmount: snapshot.GrantedAmount,
                CurrentGold: snapshot.CurrentGold,
                CurrentGem: snapshot.CurrentGem,
                ProcessedAt: snapshot.ProcessedAt));
    }
}

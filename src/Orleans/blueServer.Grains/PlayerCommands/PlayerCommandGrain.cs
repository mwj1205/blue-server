using blueServer.Domain.Currencies;
using blueServer.GrainContracts.PlayerCommands;
using blueServer.Infrastructure.Items;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace blueServer.Grains.PlayerCommands;

public sealed class PlayerCommandGrain : Grain, IPlayerCommandGrain
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostApplicationLifetime _applicationLifetime;

    public PlayerCommandGrain(
        IServiceScopeFactory scopeFactory,
        IHostApplicationLifetime applicationLifetime)
    {
        _scopeFactory = scopeFactory;
        _applicationLifetime = applicationLifetime;
    }

    public async Task<CurrencyBoxCommandResult> UseCurrencyBoxAsync(
        int itemTemplateId,
        int quantity,
        Guid requestId,
        CancellationToken cancellationToken)
    {
        var playerId = this.GetPrimaryKeyLong();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerId);
        var request = new CurrencyBoxUseRequest(itemTemplateId, quantity, requestId);

        using var operationCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _applicationLifetime.ApplicationStopping);
        operationCancellation.Token.ThrowIfCancellationRequested();

        // 같은 작업의 서비스들은 하나의 Scoped GameDbContext를 공유한다.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CurrencyBoxUseService>();
        var result = await service.UseAsync(
            playerId,
            request,
            DateTime.UtcNow,
            operationCancellation.Token);

        return ToContract(result);
    }

    private static CurrencyBoxCommandResult ToContract(CurrencyBoxUseResult result)
    {
        var status = result.Status switch
        {
            CurrencyBoxUseStatus.Used => CurrencyBoxCommandStatus.Used,
            CurrencyBoxUseStatus.PlayerNotFound => CurrencyBoxCommandStatus.PlayerNotFound,
            CurrencyBoxUseStatus.BoxNotFound => CurrencyBoxCommandStatus.BoxNotFound,
            CurrencyBoxUseStatus.InsufficientQuantity => CurrencyBoxCommandStatus.InsufficientQuantity,
            CurrencyBoxUseStatus.ItemTemplateNotFound => CurrencyBoxCommandStatus.ItemTemplateNotFound,
            CurrencyBoxUseStatus.ItemTemplateInactive => CurrencyBoxCommandStatus.ItemTemplateInactive,
            CurrencyBoxUseStatus.IdempotencyConflict => CurrencyBoxCommandStatus.IdempotencyConflict,
            CurrencyBoxUseStatus.ConcurrencyConflict => CurrencyBoxCommandStatus.ConcurrencyConflict,
            _ => throw new InvalidOperationException($"Unknown currency box use status: {result.Status}.")
        };

        if (result.Snapshot is not { } snapshot)
        {
            return new CurrencyBoxCommandResult(status, null);
        }

        var currency = snapshot.CurrencyType switch
        {
            CurrencyType.Gold => CurrencyBoxCommandCurrency.Gold,
            CurrencyType.Gem => CurrencyBoxCommandCurrency.Gem,
            _ => throw new InvalidOperationException($"Unknown currency type: {snapshot.CurrencyType}.")
        };
        return new CurrencyBoxCommandResult(
            status,
            new CurrencyBoxCommandSnapshot
            {
                RequestId = snapshot.RequestId,
                ItemTemplateId = snapshot.ItemTemplateId,
                UsedQuantity = snapshot.UsedQuantity,
                QuantityAfter = snapshot.QuantityAfter,
                CurrencyType = currency,
                GrantedAmount = snapshot.GrantedAmount,
                CurrentGold = snapshot.CurrentGold,
                CurrentGem = snapshot.CurrentGem,
                ProcessedAt = snapshot.ProcessedAt
            });
    }
}

using blueServer.Domain.Entities;
using blueServer.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace blueServer.Game.IntegrationTests.Services;

public sealed partial class CharacterGachaServiceIntegrationTests
{
    [PostgreSqlIntegrationFact]
    public Task Draw_ConcurrentSameRequestRestoresOneWinningResult() => VerifyConcurrentAsync(true);

    [PostgreSqlIntegrationFact]
    public Task Draw_ConcurrentDifferentRequestsDoNotKeepLosingCharacterOrCost() => VerifyConcurrentAsync(false);

    private static async Task VerifyConcurrentAsync(bool sameRequest)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = timeout.Token;
        var options = CreateOptions();
        long playerId;
        await using (var arrange = new GameDbContext(options))
        {
            var player = Player.Create($"gacha-concurrent-{Guid.NewGuid():N}");
            arrange.Players.Add(player);
            arrange.CharacterTemplates.Add(new CharacterTemplate { Name = "Concurrency fixture", Rarity = 3, Role = "test" });
            await arrange.SaveChangesAsync(ct);
            playerId = player.Id;
        }
        var gate = new ConcurrentSaveInterceptor();
        var concurrentOptions = new DbContextOptionsBuilder<GameDbContext>(options).AddInterceptors(gate).Options;
        var firstId = Guid.NewGuid();
        var secondId = sameRequest ? firstId : Guid.NewGuid();
        await using (var first = new GameDbContext(concurrentOptions))
        await using (var second = new GameDbContext(concurrentOptions))
        {
            var results = await Task.WhenAll(
                CreateService(first).DrawAsync(playerId, firstId, ct),
                CreateService(second).DrawAsync(playerId, secondId, ct));
            Assert.True(gate.ConflictCount > 0);
            if (sameRequest)
            {
                Assert.All(results, result => Assert.True(result.IsSuccess));
                Assert.Equal(results[0], results[1]);
            }
            else
            {
                Assert.Single(results, result => result.IsSuccess);
                Assert.Single(results, result => !result.IsSuccess);
            }
            Assert.DoesNotContain(first.ChangeTracker.Entries(), entry => entry.State is EntityState.Added or EntityState.Modified);
            Assert.DoesNotContain(second.ChangeTracker.Entries(), entry => entry.State is EntityState.Added or EntityState.Modified);
        }
        await using var verify = new GameDbContext(options);
        var saved = Assert.Single(await verify.CharacterGachaRecords.Where(record => record.PlayerId == playerId).ToArrayAsync(ct));
        Assert.Equal(400, saved.RemainingGem);
        Assert.Equal(400, await verify.Players.Where(player => player.Id == playerId).Select(player => player.Gem).SingleAsync(ct));
        var character = Assert.Single(await verify.OwnedCharacters.Where(character => character.PlayerId == playerId).ToArrayAsync(ct));
        Assert.Equal(saved.OwnedCharacterId, character.Id);
        var cost = Assert.Single(await verify.CurrencyChangeLogs.Where(change => change.PlayerId == playerId).ToArrayAsync(ct));
        Assert.Equal(-100, cost.Delta);
        Assert.Equal(saved.RequestId, cost.RequestId);
    }
}

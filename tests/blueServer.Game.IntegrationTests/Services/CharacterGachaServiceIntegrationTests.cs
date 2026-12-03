using blueServer.Domain.Currencies;
using blueServer.Domain.Entities;
using blueServer.Game.Repositories;
using blueServer.Game.Services;
using blueServer.Infrastructure;
using blueServer.Infrastructure.Currencies;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace blueServer.Game.IntegrationTests.Services;

public sealed partial class CharacterGachaServiceIntegrationTests
{
    [PostgreSqlIntegrationFact]
    public async Task DrawAsync_PersistsCharacterGemCostAndCurrencyHistory()
    {
        var options = CreateOptions();
        var requestId = Guid.NewGuid();
        long playerId;

        await using (var arrangeDb = new GameDbContext(options))
        {
            arrangeDb.CharacterTemplates.Add(new CharacterTemplate
            {
                Name = $"gacha-template-{Guid.NewGuid():N}",
                Rarity = 3,
                Role = "Dealer"
            });

            var player = Player.Create(
                $"gacha-success-{Guid.NewGuid():N}",
                "integration-test");
            arrangeDb.Players.Add(player);
            await arrangeDb.SaveChangesAsync();
            playerId = player.Id;
        }

        CharacterGachaResult result;

        await using (var gachaDb = new GameDbContext(options))
        {
            var service = CreateService(gachaDb);
            result = await service.DrawAsync(playerId, requestId, CancellationToken.None);
        }

        Assert.True(result.IsSuccess);
        Assert.Equal(
            Player.InitialGem - CharacterGachaService.GachaCost,
            result.RemainingGem);

        await using (var assertDb = new GameDbContext(options))
        {
            var player = await assertDb.Players
                .AsNoTracking()
                .SingleAsync(player => player.Id == playerId);
            var ownedCharacter = await assertDb.OwnedCharacters
                .AsNoTracking()
                .SingleAsync(character => character.PlayerId == playerId);
            var currencyChange = await assertDb.CurrencyChangeLogs
                .AsNoTracking()
                .SingleAsync(change => change.PlayerId == playerId);

            Assert.Equal(result.OwnedCharacterId, ownedCharacter.Id);
            Assert.Equal(
                result.CharacterTemplateId,
                ownedCharacter.CharacterTemplateId);
            Assert.Equal(
                Player.InitialGem - CharacterGachaService.GachaCost,
                player.Gem);
            Assert.Equal(CurrencyType.Gem, currencyChange.CurrencyType);
            Assert.Equal(
                -CharacterGachaService.GachaCost,
                currencyChange.Delta);
            Assert.Equal(Player.InitialGem, currencyChange.BalanceBefore);
            Assert.Equal(player.Gem, currencyChange.BalanceAfter);
            Assert.Equal(
                CurrencyChangeReasonType.GachaCost,
                currencyChange.ReasonType);
            Assert.StartsWith("gacha:", currencyChange.SourceId);
            Assert.NotEqual(Guid.Empty, currencyChange.RequestId);
            Assert.Null(currencyChange.RewardGrantRecordId);
            Assert.Equal(requestId, currencyChange.RequestId);
            var record = await assertDb.CharacterGachaRecords.SingleAsync(record => record.PlayerId == playerId);
            Assert.Equal(requestId, record.RequestId);
            Assert.Equal(result.OwnedCharacterId, record.OwnedCharacterId);
            Assert.Equal(result.CharacterName, record.CharacterName);
            Assert.Equal(result.Rarity, record.Rarity);
            Assert.Equal(result.RemainingGem, record.RemainingGem);
            // 테스트 Player만 변경해 현재 잔액이 부족해도 최초 성공 결과를 복원하는지 확인한다.
            assertDb.Attach(player);
            player.Gem = 0;
            await assertDb.SaveChangesAsync();
        }
        await using (var replayDb = new GameDbContext(options))
        {
            var replay = await CreateService(replayDb).DrawAsync(playerId, requestId, CancellationToken.None);
            Assert.Equal(result, replay);
            Assert.Equal(0, await replayDb.Players.Where(player => player.Id == playerId).Select(player => player.Gem).SingleAsync());
            Assert.Equal(1, await replayDb.OwnedCharacters.CountAsync(character => character.PlayerId == playerId));
            Assert.Equal(1, await replayDb.CurrencyChangeLogs.CountAsync(change => change.PlayerId == playerId));
            Assert.Equal(1, await replayDb.CharacterGachaRecords.CountAsync(record => record.PlayerId == playerId));
        }
    }

    [PostgreSqlIntegrationFact]
    public async Task DrawAsync_DoesNotPersistCharacterOrHistory_WhenGemIsInsufficient()
    {
        var options = CreateOptions();
        long playerId;

        await using (var arrangeDb = new GameDbContext(options))
        {
            if (!await arrangeDb.CharacterTemplates.AnyAsync())
            {
                arrangeDb.CharacterTemplates.Add(new CharacterTemplate
                {
                    Name = $"gacha-template-{Guid.NewGuid():N}",
                    Rarity = 3,
                    Role = "Dealer"
                });
            }

            var player = Player.Create(
                $"gacha-insufficient-{Guid.NewGuid():N}",
                "integration-test");
            player.Gem = CharacterGachaService.GachaCost - 1;
            arrangeDb.Players.Add(player);
            await arrangeDb.SaveChangesAsync();
            playerId = player.Id;
        }

        CharacterGachaResult result;

        await using (var gachaDb = new GameDbContext(options))
        {
            var service = CreateService(gachaDb);
            result = await service.DrawAsync(playerId, CancellationToken.None);
        }

        Assert.False(result.IsSuccess);
        Assert.Equal(
            CharacterGachaService.GachaCost - 1,
            result.RemainingGem);

        await using (var assertDb = new GameDbContext(options))
        {
            var player = await assertDb.Players
                .AsNoTracking()
                .SingleAsync(player => player.Id == playerId);

            Assert.Equal(
                CharacterGachaService.GachaCost - 1,
                player.Gem);
            Assert.False(await assertDb.OwnedCharacters
                .AnyAsync(character => character.PlayerId == playerId));
            Assert.False(await assertDb.CurrencyChangeLogs
                .AnyAsync(change => change.PlayerId == playerId));
            Assert.False(await assertDb.CharacterGachaRecords.AnyAsync(record => record.PlayerId == playerId));
        }
    }

    private static CharacterGachaService CreateService(GameDbContext db)
    {
        return new CharacterGachaService(
            db,
            new PlayerRepository(db),
            new OwnedCharacterRepository(db),
            new CharacterTemplateRepository(db),
            new CurrencyChangeService(db));
    }

    private static DbContextOptions<GameDbContext> CreateOptions()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            PostgreSqlIntegrationFactAttribute.ConnectionStringEnvironmentVariable)!;

        return new DbContextOptionsBuilder<GameDbContext>()
            .UseNpgsql(connectionString)
            .Options;
    }
}

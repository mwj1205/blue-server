using blueServer.Game.Repositories;
using blueServer.Game.Services;
using blueServer.Infrastructure;
using blueServer.Infrastructure.Currencies;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace blueServer.Game.Tests.Services;

public sealed class CharacterGachaServiceTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Draw_RejectsInvalidPlayerBeforeDatabaseAccess(long playerId)
    {
        using var db = new GameDbContext(new DbContextOptionsBuilder<GameDbContext>().Options);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Service(db).DrawAsync(playerId, Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Draw_RejectsEmptyRequestIdBeforeDatabaseAccess()
    {
        using var db = new GameDbContext(new DbContextOptionsBuilder<GameDbContext>().Options);
        await Assert.ThrowsAsync<ArgumentException>(() => Service(db).DrawAsync(1, Guid.Empty, CancellationToken.None));
    }

    [Fact]
    public async Task Draw_ObservesCancellationBeforeDatabaseAccess()
    {
        using var db = new GameDbContext(new DbContextOptionsBuilder<GameDbContext>().Options);
        await Assert.ThrowsAsync<OperationCanceledException>(() => Service(db).DrawAsync(1, Guid.NewGuid(), new CancellationToken(true)));
    }

    private static CharacterGachaService Service(GameDbContext db) => new(
        db, new PlayerRepository(db), new OwnedCharacterRepository(db), new CharacterTemplateRepository(db), new CurrencyChangeService(db));
}

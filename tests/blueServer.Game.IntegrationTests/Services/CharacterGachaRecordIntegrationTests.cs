using blueServer.Domain.Entities;
using blueServer.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace blueServer.Game.IntegrationTests.Services;

public sealed class CharacterGachaRecordIntegrationTests
{
    [PostgreSqlIntegrationFact]
    public async Task Save_LinksGeneratedCharacterIdAndPreservesConfirmedSnapshot()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var fixture = await ArrangeAsync(ct);
        var requestId = Guid.NewGuid();
        long characterId;
        await using (var db = new GameDbContext(Options()))
        {
            var player = await db.Players.SingleAsync(player => player.Id == fixture.PlayerId, ct);
            var template = await db.CharacterTemplates.SingleAsync(template => template.Id == fixture.TemplateId, ct);
            var character = OwnedCharacter.Create(player.Id, template);
            var record = CharacterGachaRecord.Create(player.Id, requestId, character, template, 100, 400, fixture.Time);
            player.Gem -= 100;
            db.CharacterGachaRecords.Add(record);
            // 기록·신규 캐릭터·잔액을 한 번의 저장으로 확정한다.
            await db.SaveChangesAsync(ct);
            characterId = character.Id;
            Assert.True(characterId > 0);
            Assert.Equal(characterId, record.OwnedCharacterId);
            template.Name = "Changed definition";
            template.Rarity = 1;
            await db.SaveChangesAsync(ct);
        }
        await using var read = new GameDbContext(Options());
        var saved = await read.CharacterGachaRecords.AsNoTracking()
            .SingleAsync(record => record.PlayerId == fixture.PlayerId && record.RequestId == requestId, ct);
        Assert.Equal(characterId, saved.OwnedCharacterId);
        Assert.Equal(fixture.TemplateId, saved.CharacterTemplateId);
        Assert.Equal(fixture.Name, saved.CharacterName);
        Assert.Equal(3, saved.Rarity);
        Assert.Equal(100, saved.CostGem);
        Assert.Equal(400, saved.RemainingGem);
        Assert.Equal(fixture.Time, saved.ProcessedAt);
        Assert.Equal(400, await read.Players.Where(player => player.Id == fixture.PlayerId).Select(player => player.Gem).SingleAsync(ct));
    }

    [PostgreSqlIntegrationFact]
    public async Task Save_DuplicateRequestOrGrantedCharacterRejectsWholeSave()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var fixture = await ArrangeAsync(ct);
        var requestId = Guid.NewGuid();
        await using (var db = new GameDbContext(Options()))
        {
            var player = await db.Players.SingleAsync(player => player.Id == fixture.PlayerId, ct);
            var template = await db.CharacterTemplates.SingleAsync(template => template.Id == fixture.TemplateId, ct);
            player.Gem -= 100;
            db.CharacterGachaRecords.Add(CharacterGachaRecord.Create(
                player.Id, requestId, OwnedCharacter.Create(player.Id, template), template, 100, 400, fixture.Time));
            await db.SaveChangesAsync(ct);
        }
        foreach (var duplicateRequest in new[] { true, false })
        {
            await using var db = new GameDbContext(Options());
            var player = await db.Players.SingleAsync(player => player.Id == fixture.PlayerId, ct);
            var template = await db.CharacterTemplates.SingleAsync(template => template.Id == fixture.TemplateId, ct);
            var character = duplicateRequest ? OwnedCharacter.Create(player.Id, template) :
                await db.OwnedCharacters.SingleAsync(character => character.PlayerId == player.Id, ct);
            player.Gem -= 100;
            db.CharacterGachaRecords.Add(CharacterGachaRecord.Create(
                player.Id, duplicateRequest ? requestId : Guid.NewGuid(), character, template, 100, 300, fixture.Time));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
            var postgres = Assert.IsType<PostgresException>(error.InnerException);
            Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
            Assert.Equal(duplicateRequest ? "IX_CharacterGachaRecords_PlayerId_RequestId" :
                "IX_CharacterGachaRecords_OwnedCharacterId", postgres.ConstraintName);
        }
        await using var verify = new GameDbContext(Options());
        Assert.Equal(1, await verify.CharacterGachaRecords.CountAsync(record => record.PlayerId == fixture.PlayerId, ct));
        Assert.Equal(1, await verify.OwnedCharacters.CountAsync(character => character.PlayerId == fixture.PlayerId, ct));
        Assert.Equal(400, await verify.Players.Where(player => player.Id == fixture.PlayerId).Select(player => player.Gem).SingleAsync(ct));
    }

    [PostgreSqlIntegrationFact]
    public async Task Rollback_RemovesCharacterAndResultAndRestoresBalance()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var fixture = await ArrangeAsync(ct);
        await using (var db = new GameDbContext(Options()))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var player = await db.Players.SingleAsync(player => player.Id == fixture.PlayerId, ct);
            var template = await db.CharacterTemplates.SingleAsync(template => template.Id == fixture.TemplateId, ct);
            player.Gem -= 100;
            db.CharacterGachaRecords.Add(CharacterGachaRecord.Create(
                player.Id, Guid.NewGuid(), OwnedCharacter.Create(player.Id, template), template, 100, 400, fixture.Time));
            await db.SaveChangesAsync(ct);
            Assert.Equal(1, await db.CharacterGachaRecords.CountAsync(record => record.PlayerId == fixture.PlayerId, ct));
            await transaction.RollbackAsync(ct);
        }
        await using var verify = new GameDbContext(Options());
        Assert.False(await verify.CharacterGachaRecords.AnyAsync(record => record.PlayerId == fixture.PlayerId, ct));
        Assert.False(await verify.OwnedCharacters.AnyAsync(character => character.PlayerId == fixture.PlayerId, ct));
        Assert.Equal(Player.InitialGem, await verify.Players.Where(player => player.Id == fixture.PlayerId).Select(player => player.Gem).SingleAsync(ct));
    }

    [PostgreSqlIntegrationFact]
    public async Task CheckConstraints_RejectEmptyRequestInvalidCostAndBalanceOverflow()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var fixture = await ArrangeAsync(ct);
        long recordId;
        await using (var db = new GameDbContext(Options()))
        {
            var player = await db.Players.SingleAsync(player => player.Id == fixture.PlayerId, ct);
            player.Gem -= 100;
            var template = await db.CharacterTemplates.SingleAsync(template => template.Id == fixture.TemplateId, ct);
            var record = CharacterGachaRecord.Create(fixture.PlayerId, Guid.NewGuid(),
                OwnedCharacter.Create(fixture.PlayerId, template), template, 100, 400, fixture.Time);
            db.CharacterGachaRecords.Add(record);
            await db.SaveChangesAsync(ct);
            recordId = record.Id;
        }
        await using var verify = new GameDbContext(Options());
        var request = await Assert.ThrowsAsync<PostgresException>(() => verify.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"CharacterGachaRecords\" SET \"RequestId\" = {Guid.Empty} WHERE \"Id\" = {recordId}", ct));
        Assert.Equal("CK_CharacterGachaRecords_RequestId_NotEmpty", request.ConstraintName);
        var cost = await Assert.ThrowsAsync<PostgresException>(() => verify.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"CharacterGachaRecords\" SET \"CostGem\" = {0} WHERE \"Id\" = {recordId}", ct));
        Assert.Equal("CK_CharacterGachaRecords_CostGem_Positive", cost.ConstraintName);
        var balance = await Assert.ThrowsAsync<PostgresException>(() => verify.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"CharacterGachaRecords\" SET \"RemainingGem\" = {int.MaxValue} WHERE \"Id\" = {recordId}", ct));
        Assert.Equal("CK_CharacterGachaRecords_BalanceBefore_Range", balance.ConstraintName);
        var saved = await verify.CharacterGachaRecords.AsNoTracking().SingleAsync(record => record.Id == recordId, ct);
        Assert.NotEqual(Guid.Empty, saved.RequestId);
        Assert.Equal(100, saved.CostGem);
        Assert.Equal(400, saved.RemainingGem);
    }

    private static async Task<(long PlayerId, int TemplateId, string Name, DateTime Time)> ArrangeAsync(CancellationToken ct)
    {
        await using var db = new GameDbContext(Options());
        var player = Player.Create($"gacha-record-{Guid.NewGuid():N}");
        var template = new CharacterTemplate { Name = $"gacha-record-{Guid.NewGuid():N}", Rarity = 3, Role = "test" };
        db.AddRange(player, template);
        await db.SaveChangesAsync(ct);
        // PostgreSQL의 마이크로초 정밀도에 맞춘다.
        var time = new DateTime(DateTime.UtcNow.Ticks / 10 * 10, DateTimeKind.Utc);
        return (player.Id, template.Id, template.Name, time);
    }

    private static DbContextOptions<GameDbContext> Options() => new DbContextOptionsBuilder<GameDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable(PostgreSqlIntegrationFactAttribute.ConnectionStringEnvironmentVariable)!)
        .Options;
}

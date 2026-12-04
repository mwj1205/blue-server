using blueServer.Domain.Currencies;
using blueServer.Domain.Entities;
using blueServer.Game.Repositories;
using blueServer.Infrastructure;
using blueServer.Infrastructure.Currencies;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace blueServer.Game.Services;

public sealed class CharacterGachaService
{
    public const int GachaCost = 100;

    private readonly GameDbContext _db;
    private readonly PlayerRepository _players;
    private readonly OwnedCharacterRepository _ownedCharacters;
    private readonly CharacterTemplateRepository _characterTemplates;
    private readonly CurrencyChangeService _currencyChangeService;

    public CharacterGachaService(
        GameDbContext db,
        PlayerRepository players,
        OwnedCharacterRepository ownedCharacters,
        CharacterTemplateRepository characterTemplates,
        CurrencyChangeService currencyChangeService)
    {
        _db = db;
        _players = players;
        _ownedCharacters = ownedCharacters;
        _characterTemplates = characterTemplates;
        _currencyChangeService = currencyChangeService;
    }

    // 기존 TCP 요청에는 RequestId가 없다. 패킷 확장 전까지 호출 호환만 유지한다.
    public Task<CharacterGachaResult> DrawAsync(
        long playerId,
        CancellationToken cancellationToken) =>
        DrawAsync(playerId, Guid.NewGuid(), cancellationToken);

    public async Task<CharacterGachaResult> DrawAsync(
        long playerId,
        Guid requestId,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerId);
        if (requestId == Guid.Empty)
        {
            throw new ArgumentException("Request id must not be empty.", nameof(requestId));
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (_db.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("Character gacha must own its transaction.");
        }
        var existing = await FindResultAsync(playerId, requestId, cancellationToken);
        if (existing is not null) return existing;

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var player = await _players.FindByIdAsync(playerId, cancellationToken);
            if (player is null)
            {
                return await RejectAsync(transaction, playerId, requestId, "Player not found");
            }
            var templates = await _characterTemplates.GetAllAsync(cancellationToken);
            if (templates.Count == 0)
            {
                return await RejectAsync(transaction, playerId, requestId, "No character templates available", player.Gem);
            }
            var processedAt = DateTime.UtcNow;
            processedAt = new DateTime(processedAt.Ticks - processedAt.Ticks % 10, DateTimeKind.Utc);
            var currencyChangeResult =
                _currencyChangeService.ChangeWithinCurrentTransaction(
                    player,
                    new CurrencyChangeRequest(
                        CurrencyType.Gem,
                        -GachaCost,
                        CurrencyChangeReasonType.GachaCost,
                        $"gacha:{requestId:N}",
                        requestId,
                        processedAt));

            if (!currencyChangeResult.IsSuccess)
            {
                return await RejectAsync(transaction, playerId, requestId, "Not enough gems", player.Gem);
            }

            // 완료 재요청과 잔액 부족은 여기까지 오지 않으므로 재추첨하지 않는다.
            var template = templates[Random.Shared.Next(templates.Count)];
            var ownedCharacter = OwnedCharacter.Create(player.Id, template);
            _ownedCharacters.Add(ownedCharacter);
            var record = CharacterGachaRecord.Create(
                playerId,
                requestId,
                ownedCharacter,
                template,
                GachaCost,
                player.Gem,
                processedAt);
            _db.CharacterGachaRecords.Add(record);

            // 생성 ID는 EF 관계 연결로 채운다. 차감·이력·캐릭터·결과를 한 번에 저장한다.
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return FromRecord(record);
        }
        catch (DbUpdateException exception) when (IsExpectedCollision(exception))
        {
            await RollbackAsync(transaction);
            return await FindResultAsync(playerId, requestId, cancellationToken)
                ?? CharacterGachaResult.Fail("Another request changed the player data. Retry with the same request id.");
        }
        catch
        {
            await RollbackAsync(transaction);
            throw;
        }
    }

    private async Task<CharacterGachaResult?> FindResultAsync(
        long playerId,
        Guid requestId,
        CancellationToken cancellationToken)
    {
        var record = await _db.CharacterGachaRecords.AsNoTracking().SingleOrDefaultAsync(
            record => record.PlayerId == playerId && record.RequestId == requestId,
            cancellationToken);
        return record is null ? null : FromRecord(record);
    }

    private async Task<CharacterGachaResult> RejectAsync(
        IDbContextTransaction transaction,
        long playerId,
        Guid requestId,
        string message,
        int remainingGem = 0)
    {
        await RollbackAsync(transaction);
        return await FindResultAsync(playerId, requestId, CancellationToken.None)
            ?? CharacterGachaResult.Fail(message, remainingGem);
    }

    private async Task RollbackAsync(IDbContextTransaction transaction)
    {
        await transaction.RollbackAsync(CancellationToken.None);
        _db.ChangeTracker.Clear();
    }

    private static bool IsExpectedCollision(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException ||
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_CharacterGachaRecords_PlayerId_RequestId" or
                "IX_CurrencyChangeLogs_PlayerId_RequestId_CurrencyType"
        };

    private static CharacterGachaResult FromRecord(CharacterGachaRecord record) => CharacterGachaResult.Success(
        record.OwnedCharacterId,
        record.CharacterTemplateId,
        record.CharacterName,
        record.Rarity,
        record.RemainingGem);
}

public sealed record CharacterGachaResult(
    bool IsSuccess,
    string Message,
    long OwnedCharacterId,
    int CharacterTemplateId,
    string CharacterName,
    int Rarity,
    int RemainingGem)
{
    public static CharacterGachaResult Success(
        long ownedCharacterId,
        int characterTemplateId,
        string characterName,
        int rarity,
        int remainingGem)
    {
        return new CharacterGachaResult(
            true,
            "Gacha success",
            ownedCharacterId,
            characterTemplateId,
            characterName,
            rarity,
            remainingGem);
    }

    public static CharacterGachaResult Fail(string message, int remainingGem = 0)
    {
        return new CharacterGachaResult(
            false,
            message,
            0,
            0,
            string.Empty,
            0,
            remainingGem);
    }
}

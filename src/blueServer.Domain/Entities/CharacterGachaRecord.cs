namespace blueServer.Domain.Entities;

/// <summary>확정된 단일 뽑기 결과. 재요청 시 재추첨하거나 현재 캐릭터 정의로 응답을 바꾸지 않는다.</summary>
public sealed class CharacterGachaRecord
{
    public long Id { get; private set; }
    public long PlayerId { get; private set; }
    public Guid RequestId { get; private set; }
    public long OwnedCharacterId { get; private set; }
    public int CharacterTemplateId { get; private set; }
    public string CharacterName { get; private set; } = string.Empty;
    public int Rarity { get; private set; }
    public int CostGem { get; private set; }
    public int RemainingGem { get; private set; }
    public DateTime ProcessedAt { get; private set; }

    public Player? Player { get; private set; }
    public OwnedCharacter? OwnedCharacter { get; private set; }

    private CharacterGachaRecord()
    {
    }

    public static CharacterGachaRecord Create(
        long playerId,
        Guid requestId,
        OwnedCharacter ownedCharacter,
        CharacterTemplate characterTemplate,
        int costGem,
        int remainingGem,
        DateTime processedAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerId);
        ArgumentNullException.ThrowIfNull(ownedCharacter);
        ArgumentNullException.ThrowIfNull(characterTemplate);
        if (requestId == Guid.Empty)
        {
            throw new ArgumentException("Request id must not be empty.", nameof(requestId));
        }
        if (ownedCharacter.PlayerId != playerId || characterTemplate.Id <= 0 ||
            ownedCharacter.CharacterTemplateId != characterTemplate.Id)
        {
            throw new ArgumentException("Granted character does not match its player or template.", nameof(ownedCharacter));
        }
        if (string.IsNullOrWhiteSpace(characterTemplate.Name) || characterTemplate.Rarity <= 0)
        {
            throw new ArgumentException("Character name and positive rarity are required.", nameof(characterTemplate));
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(costGem);
        ArgumentOutOfRangeException.ThrowIfNegative(remainingGem);
        if ((long)remainingGem + costGem > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(remainingGem), "Balance before gacha must fit the currency range.");
        }
        if (processedAt.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Processing time must use UTC.", nameof(processedAt));
        }

        return new CharacterGachaRecord
        {
            PlayerId = playerId,
            RequestId = requestId,
            // 신규 캐릭터 ID는 저장 전 0일 수 있다. 이후 EF 관계 매핑으로 생성된 ID를 연결한다.
            OwnedCharacterId = ownedCharacter.Id,
            OwnedCharacter = ownedCharacter,
            CharacterTemplateId = characterTemplate.Id,
            CharacterName = characterTemplate.Name,
            Rarity = characterTemplate.Rarity,
            CostGem = costGem,
            RemainingGem = remainingGem,
            ProcessedAt = processedAt
        };
    }
}

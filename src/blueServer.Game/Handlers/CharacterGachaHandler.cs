using blueServer.Game.Packets;
using blueServer.Game.Services;

namespace blueServer.Game.Handlers;

public sealed class CharacterGachaHandler : IPacketHandler
{
    private readonly CharacterGachaService _gachaService;

    public CharacterGachaHandler(CharacterGachaService gachaService)
    {
        _gachaService = gachaService;
    }

    public async Task HandleAsync(
        Session session,
        PacketReader reader,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var playerId = session.PlayerId ??
            throw new InvalidOperationException("Character gacha handler requires authenticated session.");

        var request = CharacterGachaRequestPacket.Read(reader);
        var result = request.RequestId is { } requestId
            ? await _gachaService.DrawAsync(playerId, requestId, cancellationToken)
            : await _gachaService.DrawAsync(playerId, cancellationToken);
        await SendResultAsync(session, result, request.RequestId, cancellationToken);
    }

    private static Task SendResultAsync(
        Session session,
        CharacterGachaResult result,
        Guid? requestId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var packet = new CharacterGachaResultPacket
        {
            Success = result.IsSuccess,
            Message = result.Message,
            OwnedCharacterId = result.OwnedCharacterId,
            CharacterTemplateId = result.CharacterTemplateId,
            CharacterName = result.CharacterName,
            Rarity = result.Rarity,
            RemainingGem = result.RemainingGem,
            RequestId = requestId
        };

        return session.SendAsync(packet.Serialize(), cancellationToken);
    }
}

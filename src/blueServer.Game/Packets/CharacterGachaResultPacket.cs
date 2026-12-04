using System.Text;

namespace blueServer.Game.Packets;

public sealed class CharacterGachaResultPacket
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public long OwnedCharacterId { get; init; }
    public int CharacterTemplateId { get; init; }
    public string CharacterName { get; init; } = string.Empty;
    public int Rarity { get; init; }
    public int RemainingGem { get; init; }
    public Guid? RequestId { get; init; }

    public byte[] Serialize()
    {
        if (RequestId == Guid.Empty)
        {
            throw new InvalidOperationException("Gacha result request id must not be empty.");
        }

        var bodyWriter = new PacketWriter();

        bodyWriter.WriteUShort((ushort)Opcode.CharacterGachaResult);
        bodyWriter.WriteBool(Success);
        bodyWriter.WriteString(Message);
        bodyWriter.WriteLong(OwnedCharacterId);
        bodyWriter.WriteInt(CharacterTemplateId);
        bodyWriter.WriteString(CharacterName);
        bodyWriter.WriteInt(Rarity);
        bodyWriter.WriteInt(RemainingGem);
        // 기존 요청의 응답은 그대로 유지하고 확장 요청에만 식별자를 덧붙인다.
        if (RequestId is { } requestId)
        {
            bodyWriter.WriteString(requestId.ToString("D"));
        }

        var body = bodyWriter.ToArray();
        var finalWriter = new PacketWriter();

        finalWriter.WriteUShort(checked((ushort)(body.Length + 2)));
        finalWriter.WriteBytes(body);

        return finalWriter.ToArray();
    }
}

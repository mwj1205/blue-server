namespace blueServer.Game.Packets;

public sealed class CharacterGachaRequestPacket
{
    public Guid? RequestId { get; init; }

    public static CharacterGachaRequestPacket Read(PacketReader reader)
    {
        if (reader.Opcode != Opcode.CharacterGacha)
        {
            throw new PacketProtocolException("Invalid character gacha opcode.");
        }
        if (reader.RemainingBytes == 0)
        {
            return new CharacterGachaRequestPacket();
        }
        if (reader.RemainingBytes != 38 ||
            !Guid.TryParseExact(reader.ReadString(), "D", out var requestId) || requestId == Guid.Empty)
        {
            throw new PacketProtocolException("Gacha request id must be a non-empty D-format GUID.");
        }
        reader.EnsureFullyRead();
        return new CharacterGachaRequestPacket { RequestId = requestId };
    }

    public byte[] Serialize()
    {
        if (RequestId == Guid.Empty)
        {
            throw new InvalidOperationException("Gacha request id must not be empty.");
        }
        var writer = new PacketWriter();
        writer.WriteUShort((ushort)(RequestId.HasValue ? 42 : PacketReader.HeaderSize));
        writer.WriteUShort((ushort)Opcode.CharacterGacha);
        if (RequestId is { } requestId)
        {
            writer.WriteString(requestId.ToString("D"));
        }
        return writer.ToArray();
    }
}

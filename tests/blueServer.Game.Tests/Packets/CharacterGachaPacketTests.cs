using blueServer.Game.Packets;
using Xunit;

namespace blueServer.Game.Tests.Packets;

public sealed class CharacterGachaPacketTests
{
    [Fact]
    public void Request_RoundTripRestoresNonEmptyRequestId()
    {
        var id = Guid.NewGuid();
        var bytes = new CharacterGachaRequestPacket { RequestId = id }.Serialize();
        Assert.Equal(42, bytes.Length);
        Assert.Equal(id, CharacterGachaRequestPacket.Read(new PacketReader(bytes)).RequestId);
    }

    [Fact]
    public void Request_PreservesEmptyLegacyPacket()
    {
        var bytes = new CharacterGachaRequestPacket().Serialize();
        Assert.Equal(4, bytes.Length);
        Assert.Null(CharacterGachaRequestPacket.Read(new PacketReader(bytes)).RequestId);
    }

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("123456789012345678901234567890123456")]
    [InlineData("12345678901234567890123456789012")]
    public void Request_RejectsInvalidGuidOrLength(string text)
    {
        var writer = new PacketWriter();
        writer.WriteUShort(checked((ushort)(6 + text.Length)));
        writer.WriteUShort((ushort)Opcode.CharacterGacha);
        writer.WriteString(text);
        Assert.Throws<PacketProtocolException>(() => CharacterGachaRequestPacket.Read(new PacketReader(writer.ToArray())));
    }

    [Fact]
    public void Request_RejectsWrongOpcodeTrailingBytesAndEmptyIdSerialization()
    {
        Assert.Throws<InvalidOperationException>(() => new CharacterGachaRequestPacket { RequestId = Guid.Empty }.Serialize());
        var bytes = new CharacterGachaRequestPacket { RequestId = Guid.NewGuid() }.Serialize();
        var wrongOpcode = (byte[])bytes.Clone();
        wrongOpcode[2] = (byte)Opcode.Ping;
        Assert.Throws<PacketProtocolException>(() => CharacterGachaRequestPacket.Read(new PacketReader(wrongOpcode)));
        var trailing = bytes.Concat(new byte[] { 0 }).ToArray();
        BitConverter.GetBytes((ushort)trailing.Length).CopyTo(trailing, 0);
        Assert.Throws<PacketProtocolException>(() => CharacterGachaRequestPacket.Read(new PacketReader(trailing)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Result_AppendsRequestIdAfterOriginalPayloadForSuccessAndFailure(bool success)
    {
        var id = Guid.NewGuid();
        var bytes = new CharacterGachaResultPacket
        {
            RequestId = id, Success = success, Message = success ? "Gacha success" : "Not enough gems",
            OwnedCharacterId = success ? 12 : 0, CharacterTemplateId = success ? 1001 : 0,
            CharacterName = success ? "캐릭터" : "", Rarity = success ? 3 : 0, RemainingGem = 0
        }.Serialize();
        var reader = new PacketReader(bytes);
        Assert.Equal(Opcode.CharacterGachaResult, reader.Opcode);
        Assert.Equal(success, reader.ReadBool());
        Assert.Equal(success ? "Gacha success" : "Not enough gems", reader.ReadString());
        Assert.Equal(success ? 12 : 0, reader.ReadLong());
        Assert.Equal(success ? 1001 : 0, reader.ReadInt());
        Assert.Equal(success ? "캐릭터" : "", reader.ReadString());
        Assert.Equal(success ? 3 : 0, reader.ReadInt());
        Assert.Equal(0, reader.ReadInt());
        Assert.Equal(id.ToString("D"), reader.ReadString());
        reader.EnsureFullyRead();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Result_EnforcesUtf8FrameLimitForLegacyAndExtendedFormat(bool extended)
    {
        var id = extended ? Guid.NewGuid() : (Guid?)null;
        var length = 4096 - 29 - 3 - (extended ? 38 : 0);
        Assert.Equal(4096, new CharacterGachaResultPacket
        {
            RequestId = id, Message = new string('a', length), CharacterName = "가"
        }.Serialize().Length);
        Assert.Throws<InvalidOperationException>(() => new CharacterGachaResultPacket
        {
            RequestId = id, Message = new string('a', length + 1), CharacterName = "가"
        }.Serialize());
        Assert.Throws<InvalidOperationException>(() => new CharacterGachaResultPacket { RequestId = Guid.Empty }.Serialize());
    }
}

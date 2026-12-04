using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using blueServer.Domain.Entities;
using blueServer.Game.Packets;
using blueServer.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace blueServer.Game.IntegrationTests.Tcp;

public sealed class CharacterGachaTcpIntegrationTests
{
    [GameTcpPostgreSqlIntegrationFact]
    public async Task Gacha_ReplaysAcrossReconnectWithoutDuplicateCostOrCharacter()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        using var http = new HttpClient
        {
            BaseAddress = new Uri(Environment.GetEnvironmentVariable(
                ApiPostgreSqlIntegrationFactAttribute.ApiBaseAddressEnvironmentVariable)!)
        };
        var firstAccount = await RegisterAsync(http, ct);
        var otherAccount = await RegisterAsync(http, ct);
        await using (var arrange = new GameDbContext(Options()))
        {
            arrange.CharacterTemplates.Add(new CharacterTemplate
            {
                Name = $"gacha-tcp-{Guid.NewGuid():N}", Rarity = 3, Role = "test"
            });
            await arrange.SaveChangesAsync(ct);
        }

        var firstId = Guid.NewGuid();
        byte[] firstFrame;
        Response firstResult;
        using (var client = await ConnectAndLoginAsync(firstAccount.Token, true, ct))
        {
            var stream = client.GetStream();
            var first = await DrawAsync(stream, firstId, ct, splitRequest: true);
            firstFrame = first.Frame;
            firstResult = first.Result;
            Assert.True(firstResult.Success);
            Assert.True(firstResult.OwnedCharacterId > 0);
            Assert.True(firstResult.TemplateId > 0);
            Assert.False(string.IsNullOrWhiteSpace(firstResult.Name));
            Assert.True(firstResult.Rarity > 0);
            Assert.Equal(400, firstResult.Gem);
            Assert.Equal(firstFrame, (await DrawAsync(stream, firstId, ct)).Frame);

            var second = await DrawAsync(stream, Guid.NewGuid(), ct);
            Assert.True(second.Result.Success);
            Assert.Equal(300, second.Result.Gem);
            Assert.NotEqual(firstResult.OwnedCharacterId, second.Result.OwnedCharacterId);
            // 다른 요청으로 잔액이 바뀌어도 같은 요청은 최초 응답을 복원한다.
            Assert.Equal(firstFrame, (await DrawAsync(stream, firstId, ct)).Frame);
        }

        using var reconnected = await ConnectAndLoginAsync(firstAccount.Token, false, ct);
        var reconnectedStream = reconnected.GetStream();
        Assert.Equal(firstFrame, (await DrawAsync(reconnectedStream, firstId, ct)).Frame);

        using (var other = await ConnectAndLoginAsync(otherAccount.Token, false, ct))
        {
            // 같은 GUID라도 Player가 다르면 별도 요청으로 처리한다.
            var response = await DrawAsync(other.GetStream(), firstId, ct);
            Assert.True(response.Result.Success);
            Assert.Equal(400, response.Result.Gem);
            Assert.NotEqual(firstResult.OwnedCharacterId, response.Result.OwnedCharacterId);
        }

        // 기존 빈 요청은 매번 별도로 뽑으며 응답에 RequestId를 추가하지 않는다.
        for (var index = 0; index < 3; index++)
        {
            var legacy = await DrawAsync(reconnectedStream, null, ct);
            Assert.True(legacy.Result.Success);
            Assert.Equal(200 - index * 100, legacy.Result.Gem);
        }
        var failedId = Guid.NewGuid();
        var insufficient = await DrawAsync(reconnectedStream, failedId, ct);
        Assert.False(insufficient.Result.Success);
        Assert.Equal("Not enough gems", insufficient.Result.Message);
        Assert.Equal(0, insufficient.Result.Gem);
        Assert.Equal(firstFrame, (await DrawAsync(reconnectedStream, firstId, ct)).Frame);

        // 정상 로그인 연결에서 빈 GUID를 직접 전송해 파싱 거절과 연결 종료를 확인한다.
        var invalid = new PacketWriter();
        invalid.WriteUShort(42);
        invalid.WriteUShort((ushort)Opcode.CharacterGacha);
        invalid.WriteString(Guid.Empty.ToString("D"));
        await reconnectedStream.WriteAsync(invalid.ToArray(), ct);
        try
        {
            Assert.Equal(0, await reconnectedStream.ReadAsync(new byte[1], ct));
        }
        catch (IOException exception) when (exception.InnerException is SocketException
            { SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted })
        {
            // 운영체제에 따라 정상 EOF 대신 연결 재설정으로 전달될 수 있다.
        }

        await VerifyAsync(firstAccount.PlayerId, 5, 0, ct);
        await VerifyAsync(otherAccount.PlayerId, 1, 400, ct);
        await using var read = new GameDbContext(Options());
        Assert.False(await read.CharacterGachaRecords.AnyAsync(record => record.PlayerId == firstAccount.PlayerId && record.RequestId == failedId, ct));
        var saved = await read.CharacterGachaRecords.AsNoTracking().SingleAsync(
            record => record.PlayerId == firstAccount.PlayerId && record.RequestId == firstId, ct);
        Assert.Equal(firstResult.OwnedCharacterId, saved.OwnedCharacterId);
        Assert.Equal(firstResult.TemplateId, saved.CharacterTemplateId);
        Assert.Equal(firstResult.Name, saved.CharacterName);
        Assert.Equal(firstResult.Rarity, saved.Rarity);
        Assert.Equal(firstResult.Gem, saved.RemainingGem);
    }

    private static async Task VerifyAsync(long playerId, int count, int gem, CancellationToken ct)
    {
        await using var db = new GameDbContext(Options());
        var records = await db.CharacterGachaRecords.Where(record => record.PlayerId == playerId).ToArrayAsync(ct);
        var costs = await db.CurrencyChangeLogs.Where(change => change.PlayerId == playerId).ToArrayAsync(ct);
        Assert.Equal(count, records.Length);
        Assert.Equal(count, costs.Length);
        Assert.Equal(count, await db.OwnedCharacters.CountAsync(character => character.PlayerId == playerId, ct));
        Assert.Equal(records.Select(record => record.RequestId).OrderBy(id => id), costs.Select(cost => cost.RequestId).OrderBy(id => id));
        Assert.All(costs, cost => Assert.Equal(-100, cost.Delta));
        var player = await db.Players.SingleAsync(player => player.Id == playerId, ct);
        Assert.Equal(gem, player.Gem);
        Assert.Equal(Player.InitialGold, player.Gold);
    }

    private static async Task<(string Token, long PlayerId)> RegisterAsync(HttpClient http, CancellationToken ct)
    {
        var nickname = $"gacha-tcp-{Guid.NewGuid():N}";
        var body = new { nickname, password = "integration-test-password" };
        using var register = await http.PostAsJsonAsync("/register", body, ct);
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        using var login = await http.PostAsJsonAsync("/login", body, ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var json = JsonDocument.Parse(await login.Content.ReadAsStringAsync(ct));
        await using var db = new GameDbContext(Options());
        var playerId = await db.Players.Where(player => player.Nickname == nickname).Select(player => player.Id).SingleAsync(ct);
        return (json.RootElement.GetProperty("accessToken").GetString()!, playerId);
    }

    private static async Task<TcpClient> ConnectAndLoginAsync(string token, bool verifyUnauthenticated, CancellationToken ct)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(
                Environment.GetEnvironmentVariable(GameTcpPostgreSqlIntegrationFactAttribute.GameHostEnvironmentVariable) ?? "127.0.0.1",
                int.Parse(Environment.GetEnvironmentVariable(GameTcpPostgreSqlIntegrationFactAttribute.GamePortEnvironmentVariable)!), ct);
            var stream = client.GetStream();
            if (verifyUnauthenticated)
            {
                await stream.WriteAsync(new CharacterGachaRequestPacket { RequestId = Guid.NewGuid() }.Serialize(), ct);
                var ping = new PacketWriter();
                ping.WriteUShort(4);
                ping.WriteUShort((ushort)Opcode.Ping);
                await stream.WriteAsync(ping.ToArray(), ct);
                Assert.Equal(Opcode.Pong, new PacketReader(await ReadFrameAsync(stream, ct)).Opcode);
            }
            await stream.WriteAsync(new LoginRequestPacket { AccessToken = token }.Serialize(), ct);
            var reader = new PacketReader(await ReadFrameAsync(stream, ct));
            Assert.Equal(Opcode.LoginResult, reader.Opcode);
            Assert.True(reader.ReadBool(), reader.ReadString());
            reader.EnsureFullyRead();
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static async Task<(byte[] Frame, Response Result)> DrawAsync(NetworkStream stream, Guid? requestId, CancellationToken ct, bool splitRequest = false)
    {
        var request = new CharacterGachaRequestPacket { RequestId = requestId }.Serialize();
        if (splitRequest)
        {
            // Write를 나누지만 실제 TCP 수신 경계까지 보장하는 것은 아니다.
            await stream.WriteAsync(request.AsMemory(0, 3), ct);
            await stream.WriteAsync(request.AsMemory(3), ct);
        }
        else await stream.WriteAsync(request, ct);
        var frame = await ReadFrameAsync(stream, ct);
        var reader = new PacketReader(frame);
        Assert.Equal(Opcode.CharacterGachaResult, reader.Opcode);
        var result = new Response(reader.ReadBool(), reader.ReadString(), reader.ReadLong(), reader.ReadInt(), reader.ReadString(), reader.ReadInt(), reader.ReadInt());
        if (requestId.HasValue) Assert.Equal(requestId.Value.ToString("D"), reader.ReadString());
        reader.EnsureFullyRead();
        return (frame, result);
    }

    private static async Task<byte[]> ReadFrameAsync(NetworkStream stream, CancellationToken ct)
    {
        var header = new byte[2];
        await stream.ReadExactlyAsync(header, ct);
        var size = BinaryPrimitives.ReadUInt16LittleEndian(header);
        Assert.InRange((int)size, 4, 4096);
        var frame = new byte[size];
        header.CopyTo(frame, 0);
        await stream.ReadExactlyAsync(frame.AsMemory(2), ct);
        return frame;
    }

    private static DbContextOptions<GameDbContext> Options() => new DbContextOptionsBuilder<GameDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable(PostgreSqlIntegrationFactAttribute.ConnectionStringEnvironmentVariable)!).Options;

    private sealed record Response(bool Success, string Message, long OwnedCharacterId, int TemplateId, string Name, int Rarity, int Gem);
}

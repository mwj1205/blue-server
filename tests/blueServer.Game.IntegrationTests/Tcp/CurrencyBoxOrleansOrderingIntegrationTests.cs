using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using blueServer.Api.Endpoints;
using blueServer.Api.Extensions;
using blueServer.Api.Services;
using blueServer.Domain.Entities;
using blueServer.Game.Handlers;
using blueServer.Game.Packets;
using blueServer.Game.Services;
using blueServer.GrainContracts.PlayerCommands;
using blueServer.Infrastructure;
using blueServer.Infrastructure.Currencies;
using blueServer.Infrastructure.GameData;
using blueServer.Infrastructure.Items;
using blueServer.Infrastructure.Rewards;
using blueServer.OrleansClient.PlayerCommands;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Orleans;
using Orleans.Configuration;
using Orleans.Hosting;
using Xunit;
using static blueServer.Game.IntegrationTests.Tcp.CurrencyBoxTcpIntegrationTests;

namespace blueServer.Game.IntegrationTests.Tcp;

public sealed class CurrencyBoxOrleansOrderingIntegrationTests
{
    private const int BoxId = 3101;

    [PostgreSqlIntegrationFact]
    public async Task HttpAndTcp_QueueOnSamePlayerUntilFirstRequestCommits()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = timeout.Token;
        var connection = Environment.GetEnvironmentVariable(
            PostgreSqlIntegrationFactAttribute.ConnectionStringEnvironmentVariable)!;
        var player = await ArrangePlayerAsync(connection, ct);
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var gate = new FirstSaveGate(firstId);
        var order = new CommitOrderProbe(secondId);
        var queue = new QueueLogProbe();
        var clusterId = $"box-order-{Guid.NewGuid():N}";
        var (siloPort, gatewayPort) = GetFreePorts();
        using var silo = await BuildSiloAsync(connection, gate, order, clusterId, siloPort, gatewayPort, ct);
        await silo.StartAsync(ct);
        try
        {
            await using var app = BuildFrontends(clusterId, gatewayPort, queue);
            await app.StartAsync(ct);
            try
            {
                await using var scope = app.Services.CreateAsyncScope();
                var token = scope.ServiceProvider.GetRequiredService<JwtService>().GenerateToken(player);
                using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

                using var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                using var tcp = new TcpClient();
                await tcp.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, ct);
                using var accepted = await listener.AcceptTcpClientAsync(ct);
                using var session = app.Services.GetRequiredService<SessionFactory>().Create(accepted);
                var sessionTask = session.StartAsync(ct);
                try
                {
                    var stream = tcp.GetStream();
                    await stream.WriteAsync(new LoginRequestPacket { AccessToken = token }.Serialize(), ct);
                    var login = new PacketReader(await ReadFrameAsync(stream, ct));
                    Assert.Equal(Opcode.LoginResult, login.Opcode);
                    Assert.True(login.ReadBool(), login.ReadString());
                    login.EnsureFullyRead();

                    using var firstResponse = await UseConcurrentlyAsync(
                        http, stream, firstId, secondId, gate, order, queue, ct);
                    Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
                }
                finally
                {
                    session.Disconnect();
                    await sessionTask.WaitAsync(TimeSpan.FromSeconds(5));
                }
            }
            finally
            {
                await app.StopAsync();
            }
        }
        finally
        {
            await silo.StopAsync();
        }

        await VerifyAsync(connection, player.Id, firstId, ct);
    }

    private static async Task<HttpResponseMessage> UseConcurrentlyAsync(
        HttpClient http,
        NetworkStream stream,
        Guid firstId,
        Guid secondId,
        FirstSaveGate gate,
        CommitOrderProbe order,
        QueueLogProbe queue,
        CancellationToken ct)
    {
        var first = http.PostAsJsonAsync(
            $"/players/me/currency-boxes/{BoxId}/use",
            new { quantity = 1, requestId = firstId }, ct);
        try
        {
            try
            {
                await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
                await stream.WriteAsync(Request(BoxId, 1, secondId), ct);
                // 실제 Silo의 대기 진단을 기다린다. 단순 지연이나 차감 결과로 대기열 도착을 추정하지 않는다.
                var observed = await Task.WhenAny(queue.Queued.Task, order.SecondStarted.Task)
                    .WaitAsync(TimeSpan.FromSeconds(10), ct);
                Assert.Same(queue.Queued.Task, observed);
                Assert.False(order.SecondStarted.Task.IsCompleted);
            }
            finally
            {
                gate.Release.TrySetResult();
            }

            Assert.True(await order.SecondStarted.Task.WaitAsync(ct),
                "TCP 요청이 첫 HTTP 요청의 DB 커밋 전에 Grain 실행을 시작했습니다.");
            Assert.Null(ReadResult(
                await ReadFrameAsync(stream, ct), secondId, CurrencyBoxUsePacketStatus.InsufficientQuantity));
            return await first;
        }
        catch
        {
            // 첫 HTTP 호출을 취소·정리하지 않은 채 테스트 호스트를 내리지 않는다.
            try
            {
                using var response = await first.WaitAsync(TimeSpan.FromSeconds(5), ct);
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or TimeoutException)
            {
                // 정리 중 발생한 통신 실패보다 최초 테스트 실패를 보존한다.
            }
            throw;
        }
    }

    private static async Task<IHost> BuildSiloAsync(
        string connection, FirstSaveGate gate, CommitOrderProbe order, string clusterId,
        int siloPort, int gatewayPort, CancellationToken ct)
    {
        var catalog = await new EmbeddedGameDataLoader().LoadAsync(ct);
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddPooledDbContextFactory<GameDbContext>(options =>
            options.UseNpgsql(connection).AddInterceptors(gate, order));
        builder.Services.AddSingleton(catalog.CurrencyBoxCatalog);
        builder.Services.AddSingleton<ICurrencyBoxRandom, CryptographicCurrencyBoxRandom>();
        builder.Services.AddSingleton<CurrencyBoxRewardCalculator>();
        builder.Services.AddScoped<CurrencyChangeService>();
        builder.Services.AddScoped<InventoryChangeService>();
        builder.Services.AddScoped<RewardGrantService>();
        builder.Services.AddScoped<CurrencyBoxUseService>();
        builder.UseOrleans(silo =>
        {
            silo.UseLocalhostClustering(siloPort, gatewayPort, serviceId: clusterId, clusterId: clusterId);
            silo.Configure<SiloMessagingOptions>(options =>
            {
                options.GrainWorkloadAnalysisPeriod = TimeSpan.FromMilliseconds(200);
                options.RequestQueueDelayWarningTime = TimeSpan.FromMilliseconds(200);
            });
            silo.AddIncomingGrainCallFilter(order);
        });
        return builder.Build();
    }

    private static WebApplication BuildFrontends(string clusterId, int gatewayPort, QueueLogProbe queue)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Orleans:Enabled"] = "true",
            ["Orleans:PlayerCommandsEnabled"] = "true",
            ["Orleans:ClusteringMode"] = "Development",
            ["Orleans:ClusterId"] = clusterId,
            ["Orleans:ServiceId"] = clusterId,
            ["Orleans:GatewayHosts:0"] = "127.0.0.1",
            ["Orleans:GatewayPort"] = gatewayPort.ToString(),
            ["Jwt:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Jwt:Issuer"] = clusterId,
            ["Jwt:Audience"] = clusterId
        });
        builder.Logging.AddProvider(queue);
        builder.AddConfiguredOrleansClient();
        builder.Services.AddJwt(builder.Configuration);
        builder.Services.AddAuthorization();
        builder.Services.AddCurrencyBoxUseRouting(builder.Configuration);
        builder.Services.AddScoped<GameJwtValidator>();
        builder.Services.AddKeyedScoped<IPacketHandler, LoginHandler>(Opcode.Login);
        builder.Services.AddKeyedScoped<IPacketHandler, CurrencyBoxUseHandler>(Opcode.CurrencyBoxUse);
        builder.Services.AddSingleton<PacketDispatcher>();
        builder.Services.AddSingleton<SessionFactory>();
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapCurrencyBoxEndpoints();
        return app;
    }

    private static (int Silo, int Gateway) GetFreePorts()
    {
        using var silo = new TcpListener(IPAddress.Loopback, 0);
        using var gateway = new TcpListener(IPAddress.Loopback, 0);
        silo.Start();
        gateway.Start();
        return (((IPEndPoint)silo.LocalEndpoint).Port, ((IPEndPoint)gateway.LocalEndpoint).Port);
    }

    private static async Task<Player> ArrangePlayerAsync(string connection, CancellationToken ct)
    {
        await using var db = CreateDb(connection);
        var player = new Player
        {
            Nickname = $"box-order-{Guid.NewGuid():N}",
            Gold = Player.InitialGold,
            Gem = Player.InitialGem
        };
        db.Players.Add(player);
        await db.SaveChangesAsync(ct);
        var template = await db.ItemTemplates.SingleAsync(item => item.Id == BoxId && item.IsActive, ct);
        db.PlayerItems.Add(PlayerItem.Create(player.Id, template, 1));
        await db.SaveChangesAsync(ct);
        return player;
    }

    private static async Task VerifyAsync(string connection, long playerId, Guid firstId, CancellationToken ct)
    {
        await using var db = CreateDb(connection);
        var player = await db.Players.SingleAsync(item => item.Id == playerId, ct);
        Assert.Equal(Player.InitialGold + 100, player.Gold);
        Assert.Equal(Player.InitialGem, player.Gem);
        var inventory = await db.PlayerItems.SingleAsync(item => item.PlayerId == playerId, ct);
        Assert.Equal(0, inventory.Quantity);
        var use = await db.CurrencyBoxUseRecords.SingleAsync(record => record.PlayerId == playerId, ct);
        Assert.Equal(firstId, use.RequestId);
        var consumption = await db.InventoryItemChangeLogs.SingleAsync(log => log.PlayerId == playerId, ct);
        Assert.Equal(firstId, consumption.RequestId);
        Assert.Equal(-1, consumption.Delta);
        var currency = await db.CurrencyChangeLogs.SingleAsync(log => log.PlayerId == playerId, ct);
        Assert.Equal(100, currency.Delta);
        var grant = await db.RewardGrantRecords.SingleAsync(record => record.PlayerId == playerId, ct);
        Assert.Equal(use.RewardRequestId, grant.RequestId);
        Assert.Equal(grant.Id, currency.RewardGrantRecordId);
    }

    private static GameDbContext CreateDb(string connection) =>
        new(new DbContextOptionsBuilder<GameDbContext>().UseNpgsql(connection).Options);

    private sealed class FirstSaveGate(Guid firstId) : SaveChangesInterceptor
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<CurrencyBoxUseRecord>()
                .Any(entry => entry.State == EntityState.Added && entry.Entity.RequestId == firstId))
            {
                Reached.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }

    private sealed class CommitOrderProbe(Guid secondId) : DbTransactionInterceptor, IIncomingGrainCallFilter
    {
        private int _committed;
        public TaskCompletionSource<bool> SecondStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Volatile.Write(ref _committed, 1);
            return Task.CompletedTask;
        }

        public Task Invoke(IIncomingGrainCallContext context)
        {
            if (context.InterfaceMethod.DeclaringType == typeof(IPlayerCommandGrain) &&
                context.Request.GetArgument(2) is Guid id && id == secondId)
            {
                SecondStarted.TrySetResult(Volatile.Read(ref _committed) == 1);
            }
            return context.Invoke();
        }
    }

    private sealed class QueueLogProbe : ILoggerProvider, ILogger
    {
        public TaskCompletionSource Queued { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ILogger CreateLogger(string categoryName) => categoryName.EndsWith(".OutsideRuntimeClient", StringComparison.Ordinal)
            ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Information;
        public void Dispose() { }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            // 격리된 클러스터에서 Orleans 10.2.1의 pending request 진단으로 대기열 도착을 확인한다.
            if (IsEnabled(logLevel) && formatter(state, exception)
                .Contains("in queue for processing.", StringComparison.Ordinal))
            {
                Queued.TrySetResult();
            }
        }
    }
}

using blueServer.Game;
using blueServer.Game.Configuration;
using blueServer.Game.Extensions;
using blueServer.Game.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using blueServer.Infrastructure;
using Microsoft.EntityFrameworkCore;
using blueServer.Game.Repositories;
using blueServer.Game.Packets;
using blueServer.Game.Services;
using Microsoft.Extensions.Configuration;
using blueServer.Infrastructure.Security;
using blueServer.Infrastructure.Currencies;
using blueServer.Infrastructure.GameData;
using blueServer.Infrastructure.Items;
using blueServer.Infrastructure.Mails;
using blueServer.Infrastructure.Rewards;
using blueServer.OrleansClient.PlayerCommands;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using Elastic.Apm.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

var orleansEnabled = builder.Configuration.GetValue<bool>(
    "Orleans:Enabled");
builder.AddConfiguredOrleansClient();

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    options.UseUtcTimestamp = true;
    options.JsonWriterOptions = new JsonWriterOptions
    {
        Indented = false
    };
});

if (builder.Configuration.GetValue<bool>(
        "Observability:ElasticApmEnabled"))
{
    builder.Services.AddElasticApm(
        new EfCoreDiagnosticsSubscriber());
}

builder.Services.Configure<JwtOptions>(
    builder.Configuration.GetSection(JwtOptions.SectionName));

builder.Services
    .AddOptions<GameServerOptions>()
    .BindConfiguration(GameServerOptions.SectionName)
    .Validate(
        options => options.Port is >= 1 and <= 65_535,
        "GameServer:Port must be between 1 and 65535.")
    .ValidateOnStart();

builder.Services.AddDbContext<GameDbContext>(options =>
{
    var connectionString = builder.Configuration.GetConnectionString("Default");
    options.UseNpgsql(connectionString);
});
builder.Services.AddScoped<PlayerRepository>();
builder.Services.AddScoped<OwnedCharacterRepository>();
builder.Services.AddScoped<CharacterTemplateRepository>();
builder.Services.AddScoped<CharacterGachaService>();
builder.Services.AddScoped<OwnedCharacterListService>();
builder.Services.AddScoped<PartyService>();
builder.Services.AddScoped<StageClearService>();
builder.Services.AddScoped<CurrencyChangeService>();
builder.Services.AddScoped<InventoryChangeService>();
builder.Services.AddScoped<InventoryListQueryService>();
builder.Services.AddScoped<InventoryGrantService>();
builder.Services.AddScoped<RewardGrantService>();
builder.Services.AddScoped<MailDeliveryService>();
builder.Services.AddScoped<MailClaimService>();
builder.Services.AddScoped<MailClaimAllService>();
builder.Services.AddScoped<MailListQueryService>();
builder.Services.AddScoped<MailDetailQueryService>();
builder.Services.AddScoped<MailReadService>();
builder.Services.AddScoped<GameJwtValidator>();

// API와 같은 배포 Catalog를 사용하되 DB 동기화는 Migration Job에서만 수행한다.
var gameData = await new EmbeddedGameDataLoader().LoadAsync();
builder.Services.AddSingleton(gameData.CurrencyBoxCatalog);
builder.Services.AddSingleton<ICurrencyBoxRandom, CryptographicCurrencyBoxRandom>();
builder.Services.AddSingleton<CurrencyBoxRewardCalculator>();
builder.Services.AddCurrencyBoxUseRouting(builder.Configuration);

if (orleansEnabled)
{
    builder.Services.AddScoped<
        IPlayerProfileService,
        OrleansPlayerProfileService>();
}
else
{
    builder.Services.AddScoped<
        IPlayerProfileService,
        DatabasePlayerProfileService>();
}

builder.Services.AddKeyedScoped<IPacketHandler, LoginHandler>(Opcode.Login);
builder.Services.AddKeyedScoped<IPacketHandler, ChatHandler>(Opcode.Chat);
builder.Services.AddKeyedScoped<IPacketHandler, PingHandler>(Opcode.Ping);
builder.Services.AddKeyedScoped<IPacketHandler, CharacterGachaHandler>(Opcode.CharacterGacha);
builder.Services.AddKeyedScoped<IPacketHandler, OwnedCharacterListHandler>(Opcode.OwnedCharacterList);
builder.Services.AddKeyedScoped<IPacketHandler, PartyGetHandler>(Opcode.PartyGet);
builder.Services.AddKeyedScoped<IPacketHandler, PartySaveHandler>(Opcode.PartySave);
builder.Services.AddKeyedScoped<IPacketHandler, StageClearHandler>(Opcode.StageClear);
builder.Services.AddKeyedScoped<IPacketHandler, PlayerProfileHandler>(Opcode.PlayerProfile);
builder.Services.AddKeyedScoped<IPacketHandler, MailListHandler>(Opcode.MailList);
builder.Services.AddKeyedScoped<IPacketHandler, MailDetailHandler>(Opcode.MailDetail);
builder.Services.AddKeyedScoped<IPacketHandler, MailClaimHandler>(Opcode.MailClaim);
builder.Services.AddKeyedScoped<IPacketHandler, MailClaimAllHandler>(Opcode.MailClaimAll);
builder.Services.AddKeyedScoped<IPacketHandler, MailReadHandler>(Opcode.MailRead);
builder.Services.AddKeyedScoped<IPacketHandler, CurrencyBoxUseHandler>(Opcode.CurrencyBoxUse);
builder.Services.AddKeyedScoped<IPacketHandler, InventoryListHandler>(Opcode.InventoryList);

builder.Services.AddSingleton<PacketDispatcher>();
builder.Services.AddSingleton<SessionFactory>();
builder.Services.AddSingleton<SessionTaskTracker>();
builder.Services.AddSingleton<SessionManager>();
builder.Services.AddSingleton<SessionMonitor>();

builder.Services.AddHostedService<TcpListenerService>();

var host = builder.Build();
await host.RunAsync();

using blueServer.Api.Endpoints;
using blueServer.Api.Extensions;
using blueServer.Api.Middlewares;
using blueServer.Api.Services;
using blueServer.Infrastructure.Currencies;
using blueServer.Infrastructure.GameData;
using blueServer.Infrastructure.Items;
using blueServer.Infrastructure.Mails;
using blueServer.Infrastructure.Rewards;
using blueServer.Infrastructure.Security;
using blueServer.OrleansClient.PlayerCommands;
using Elastic.Apm.EntityFrameworkCore;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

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

builder.Services.AddOpenApi();

if (builder.Configuration.GetValue<bool>(
        "Observability:ElasticApmEnabled"))
{
    builder.Services.AddElasticApmForAspNetCore(
        new EfCoreDiagnosticsSubscriber());
}

builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddRedis(builder.Configuration);
builder.Services.AddJwt(builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddValidation();
builder.Services.AddScoped<PlayerService>();
builder.Services.AddScoped<PartyService>();
builder.Services.AddScoped<PasswordService>();
builder.Services.AddScoped<RefreshTokenService>();
builder.Services.AddScoped<MailListQueryService>();
builder.Services.AddScoped<MailDetailQueryService>();
builder.Services.AddScoped<MailReadService>();
builder.Services.AddScoped<MailDeliveryService>();
builder.Services.AddScoped<CurrencyChangeService>();
builder.Services.AddScoped<InventoryChangeService>();
builder.Services.AddScoped<InventoryListQueryService>();
builder.Services.AddScoped<InventoryGrantService>();
builder.Services.AddScoped<RewardGrantService>();
builder.Services.AddScoped<MailClaimService>();
builder.Services.AddScoped<MailClaimAllService>();

// 배포된 어셈블리의 정의를 시작 시 검증한다. DB 동기화는 Migration Job의 책임이다.
var gameData = await new EmbeddedGameDataLoader().LoadAsync();

builder.Services.AddSingleton(gameData.CurrencyBoxCatalog);
builder.Services.AddSingleton<ICurrencyBoxRandom, CryptographicCurrencyBoxRandom>();
builder.Services.AddSingleton<CurrencyBoxRewardCalculator>();
builder.Services.AddCurrencyBoxUseRouting(builder.Configuration);

if (orleansEnabled)
{
    builder.Services.AddScoped<
        IPlayerProfileQueryService,
        OrleansPlayerProfileQueryService>();
}
else
{
    builder.Services.AddScoped<
        IPlayerProfileQueryService,
        DatabasePlayerProfileQueryService>();
}

var app = builder.Build();

app.UseMiddleware<RequestLoggingMiddleware>();
app.UseMiddleware<ExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapPlayerEndpoints();
app.MapAuthEndpoints();
app.MapMailEndpoints();
app.MapCurrencyBoxEndpoints();
app.MapInventoryEndpoints();

app.Run();

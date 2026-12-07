using blueServer.Infrastructure.Items;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace blueServer.OrleansClient.PlayerCommands;

public static class PlayerCommandServiceCollectionExtensions
{
    public static IServiceCollection AddCurrencyBoxUseRouting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        if (!configuration.GetValue<bool>("Orleans:PlayerCommandsEnabled"))
        {
            return services.AddScoped<ICurrencyBoxUseService, CurrencyBoxUseService>();
        }

        if (!configuration.GetValue<bool>("Orleans:Enabled"))
        {
            throw new InvalidOperationException(
                "Orleans:PlayerCommandsEnabled requires Orleans:Enabled.");
        }

        return services.AddScoped<ICurrencyBoxUseService, OrleansCurrencyBoxUseService>();
    }
}

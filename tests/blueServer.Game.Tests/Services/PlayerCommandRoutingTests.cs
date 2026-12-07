using blueServer.Infrastructure.Items;
using blueServer.OrleansClient.PlayerCommands;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace blueServer.Game.Tests.Services;

public sealed class PlayerCommandRoutingTests
{
    [Theory]
    [InlineData(false, null, typeof(CurrencyBoxUseService))]
    [InlineData(true, null, typeof(CurrencyBoxUseService))]
    [InlineData(true, false, typeof(CurrencyBoxUseService))]
    [InlineData(true, true, typeof(OrleansCurrencyBoxUseService))]
    public void AddCurrencyBoxUseRouting_RegistersExactlyOneScopedPath(
        bool orleansEnabled,
        bool? playerCommandsEnabled,
        Type implementationType)
    {
        var services = new ServiceCollection();

        services.AddCurrencyBoxUseRouting(BuildConfiguration(orleansEnabled, playerCommandsEnabled));

        var registration = Assert.Single(services, item => item.ServiceType == typeof(ICurrencyBoxUseService));
        Assert.Equal(implementationType, registration.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
    }

    [Fact]
    public void AddCurrencyBoxUseRouting_RejectsPlayerCommandsWithoutOrleans()
    {
        var services = new ServiceCollection();

        Assert.Throws<InvalidOperationException>(() =>
            services.AddCurrencyBoxUseRouting(BuildConfiguration(false, true)));

        Assert.Empty(services);
    }

    private static IConfiguration BuildConfiguration(bool orleansEnabled, bool? playerCommandsEnabled)
    {
        var values = new Dictionary<string, string?>
        {
            ["Orleans:Enabled"] = orleansEnabled.ToString()
        };
        if (playerCommandsEnabled.HasValue)
        {
            values["Orleans:PlayerCommandsEnabled"] = playerCommandsEnabled.Value.ToString();
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}

using Compass.Application;
using Compass.Dbn.Extensions;
using Compass.Infrastructure.Extensions;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Compass.Tests;

public class DependencyInjectionTests
{
    [Fact]
    public void Registrations_Resolve()
    {
        var configuration = new ConfigurationBuilder().Build();

        // AddLogging mirrors what the web host always registers.
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddInfrastructure(configuration)
            .AddDbn(configuration)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(provider.GetRequiredService<IMediator>());
    }
}

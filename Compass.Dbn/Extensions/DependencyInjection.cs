using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Compass.Dbn.Extensions;

public static class DependencyInjection
{
    public static IServiceCollection AddDbn(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        return services;
    }
}

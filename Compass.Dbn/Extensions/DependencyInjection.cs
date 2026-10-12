using System.Net;
using Compass.Dbn.Discovery;
using Compass.Dbn.Discovery.Sml;
using Compass.Dbn.Discovery.Smp;
using Compass.Dbn.Documents.CoreInvoice;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Compass.Dbn.Extensions;

public static class DependencyInjection
{
    public static IServiceCollection AddDbn(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<DbnDiscoveryOptions>()
            .Bind(configuration.GetSection(DbnDiscoveryOptions.SectionName))
            .Validate(o => o.SmpTimeoutSeconds > 0, "DbnDiscovery:SmpTimeoutSeconds must be greater than 0.")
            .Validate(o => o.MaxSmpResponseBytes > 0, "DbnDiscovery:MaxSmpResponseBytes must be greater than 0.")
            .Validate(o => o.DnsTimeoutSeconds > 0, "DbnDiscovery:DnsTimeoutSeconds must be greater than 0.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        // DBN forbids following HTTP 3xx between SMPs. Request logging is removed because SMP URLs contain participant identifiers.
        services.AddHttpClient(DbnSmpClient.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            })
            .RemoveAllLoggers();

        services.AddSingleton<IDnsNaptrClient, DnsNaptrClient>();
        services.AddSingleton<IDbnSmlResolver, DbnSmlResolver>();
        services.AddSingleton<IDbnSmpClient, DbnSmpClient>();
        services.AddSingleton<IDbnParticipantDiscoveryService, DbnParticipantDiscoveryService>();

        // Stateless; the UBL 2.3 schema set is compiled once, lazily, on first use.
        services.AddSingleton<IDbnCoreInvoiceService, DbnCoreInvoiceService>();

        return services;
    }
}

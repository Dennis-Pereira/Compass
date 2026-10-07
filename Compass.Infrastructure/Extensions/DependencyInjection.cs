using Compass.Application.Abstractions.Persistence;
using Compass.Infrastructure.Persistence;
using Compass.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace Compass.Infrastructure.Extensions;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Sinks, levels and enrichers are driven by the "Serilog" configuration section.
        services.AddSerilog((provider, logger) => logger
            .ReadFrom.Configuration(configuration)
            .ReadFrom.Services(provider));

        // Registration only: no connection is opened and no migrations are applied at startup.
        services.AddDbContext<CompassDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("CompassDatabase")));

        services.AddScoped<IClientApplicationRepository, ClientApplicationRepository>();
        services.AddScoped<IParticipantRepository, ParticipantRepository>();
        services.AddScoped<ICertificateRepository, CertificateRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IMessageRepository, MessageRepository>();
        services.AddScoped<IAuditEventRepository, AuditEventRepository>();

        // The same scoped context the repositories use, so one SaveChanges covers everything they added.
        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<CompassDbContext>());

        return services;
    }
}

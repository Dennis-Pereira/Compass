using Compass.Application.Abstractions.Persistence;
using Compass.Infrastructure.BackgroundProcessing;
using Compass.Infrastructure.Persistence;
using Compass.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

        services.AddOptions<MessageProcessingOptions>()
            .Bind(configuration.GetSection(MessageProcessingOptions.SectionName))
            .Validate(o => o.PollIntervalSeconds > 0, "MessageProcessing:PollIntervalSeconds must be greater than 0.")
            .Validate(o => o.BatchSize > 0, "MessageProcessing:BatchSize must be greater than 0.")
            .Validate(o => o.LeaseDurationSeconds > 0, "MessageProcessing:LeaseDurationSeconds must be greater than 0.")
            .Validate(o => o.MaxRetryCount >= 0, "MessageProcessing:MaxRetryCount must not be negative.")
            .Validate(o => o.RetryBaseDelaySeconds > 0, "MessageProcessing:RetryBaseDelaySeconds must be greater than 0.")
            .Validate(o => o.RetryMaxDelaySeconds >= o.RetryBaseDelaySeconds,
                "MessageProcessing:RetryMaxDelaySeconds must be at least RetryBaseDelaySeconds.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        // Always registered; it stays idle unless MessageProcessing:Enabled is true and exactly one processor exists.
        services.AddHostedService<OutboundMessageWorker>();

        return services;
    }
}

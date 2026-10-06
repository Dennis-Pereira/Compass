using Compass.Api.Extensions;
using Compass.Application;
using Compass.Dbn.Extensions;
using Compass.Infrastructure.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddDbn(builder.Configuration)
    .AddApi(builder.Configuration);

var app = builder.Build();

app.UseApiMiddleware();

app.UseHttpsRedirection();

app.MapControllers();

app.Run();

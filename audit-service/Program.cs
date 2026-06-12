using System.Text;
using AuditService.Api;
using AuditService.Application.Handlers;
using AuditService.Application.Ports;
using AuditService.Infrastructure.Messaging;
using AuditService.Infrastructure.Observability;
using AuditService.Infrastructure.Persistence;
using AuditService.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
const string serviceName = "audit-service";
builder.AddFinBankObservability(serviceName);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.Configure<RabbitMqOptions>(
    builder.Configuration.GetSection("RabbitMq"));

builder.Services.AddDbContext<AuditDbContext>(options =>
{
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("AuditDb"));
});

builder.Services.AddScoped<IAuditLogRepository, EfAuditLogRepository>();
builder.Services.AddScoped<CreateAuditLogCommandHandler>();
builder.Services.AddScoped<GetAuditLogsQueryHandler>();
builder.Services.AddHostedService<RabbitMqNotificationCreatedConsumer>();

var jwtSecret = builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException("Jwt:Secret is required");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.Zero,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtSecret))
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AuditDbContext>("audit-db")
    .AddCheck<RabbitMqHealthCheck>("rabbitmq");

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
    db.Database.EnsureCreated();
    db.Database.ExecuteSqlRaw("""
        create table if not exists audit.processed_messages (
            id uuid primary key,
            event_id uuid not null,
            event_type varchar(150) not null,
            consumer varchar(150) not null,
            processed_at_utc timestamp with time zone not null
        );
        create unique index if not exists ux_processed_messages_event_id_consumer
            on audit.processed_messages(event_id, consumer);
        """);
}

app.UseAuthentication();
app.UseAuthorization();
app.UseFinBankObservability();

app.MapHealthChecks("/health");
app.MapAuditEndpoints();

app.Run();

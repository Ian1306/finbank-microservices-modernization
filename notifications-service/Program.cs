using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using NotificationsService.Api;
using NotificationsService.Application.Handlers;
using NotificationsService.Application.Ports;
using NotificationsService.Infrastructure.Messaging;
using NotificationsService.Infrastructure.Observability;
using NotificationsService.Infrastructure.Persistence;
using NotificationsService.Infrastructure.Repositories;
using Npgsql;
using System.Text.Json.Serialization;
using System.Text;

const string serviceName = "notifications-service";
var builder = WebApplication.CreateBuilder(args);
builder.AddFinBankObservability(serviceName);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

var jwtSecret = builder.Configuration["Jwt:Secret"];
if (string.IsNullOrWhiteSpace(jwtSecret) || jwtSecret.Length < 32)
    throw new InvalidOperationException("Jwt:Secret must be configured and at least 32 characters.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.Zero
        };
    });
builder.Services.AddAuthorization();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Notifications Service API",
        Version = "v1"
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header. Example: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
});

var dataSource = new NpgsqlDataSourceBuilder(connectionString)
    .EnableDynamicJson()
    .Build();

builder.Services.AddDbContext<NotificationsDbContext>(options =>
    options.UseNpgsql(dataSource));
builder.Services.AddScoped<INotificationRepository, EfNotificationRepository>();
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.AddScoped<IEventPublisher, RabbitMqEventPublisher>();
builder.Services.AddHostedService<OutboxPublisherService>();
builder.Services.AddScoped<CreateNotificationCommandHandler>();
builder.Services.AddScoped<GetNotificationsQueryHandler>();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<NotificationsDbContext>("notifications-db")
    .AddCheck<RabbitMqHealthCheck>("rabbitmq");

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
    db.Database.EnsureCreated();
    db.Database.ExecuteSqlRaw("""
        create table if not exists notifications.outbox_messages (
            id uuid primary key,
            event_id uuid not null,
            event_type varchar(150) not null,
            event_version varchar(20) not null,
            routing_key varchar(200) not null,
            payload_json jsonb not null,
            traceparent varchar(200) null,
            tracestate varchar(512) null,
            occurred_at_utc timestamp with time zone not null,
            created_at_utc timestamp with time zone not null,
            published_at_utc timestamp with time zone null,
            publish_attempts integer not null,
            last_error varchar(1000) null
        );
        create unique index if not exists ux_outbox_messages_event_id
            on notifications.outbox_messages(event_id);
        create index if not exists ix_outbox_messages_published_at_utc
            on notifications.outbox_messages(published_at_utc);
        alter table notifications.outbox_messages
            add column if not exists traceparent varchar(200) null;
        alter table notifications.outbox_messages
            add column if not exists tracestate varchar(512) null;
        """);
}

app.UseAuthentication();
app.UseAuthorization();
app.UseFinBankObservability();

app.MapHealthChecks("/health");
app.MapNotificationsEndpoints();

app.Run();

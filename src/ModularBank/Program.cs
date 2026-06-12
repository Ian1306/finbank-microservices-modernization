using ModularBank.Modules.Auth.Infrastructure;
using ModularBank.Modules.Auth.Api;
using ModularBank.Modules.Notifications.Api;
using ModularBank.Modules.Accounts.Infrastructure;
using ModularBank.Modules.Accounts.Api;
using ModularBank.Modules.Transfers.Infrastructure;
using ModularBank.Modules.Transfers.Api;
using ModularBank.Modules.Notifications.Infrastructure;
using ModularBank.Modules.Audit.Infrastructure;
using ModularBank.Modules.Audit.Api;
using ModularBank.Shared.Infrastructure;
using ModularBank.Shared.Infrastructure.Observability;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using System.Text;

const string serviceName = "modular-bank";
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
            ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
            ValidateIssuer = false,   // TODO: set ValidIssuer before microservice extraction
            ValidateAudience = false, // TODO: set ValidAudience before microservice extraction
            ValidateLifetime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.Zero
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddSingleton<JwtUtil>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Modular Bank API",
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

builder.Services.AddAuthModule(connectionString);
builder.Services.AddAccountsModule(connectionString);
builder.Services.AddTransfersModule(connectionString);
builder.Services.AddNotificationsModule(connectionString, builder.Configuration);
builder.Services.AddAuditModule(connectionString);
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AuthDbContext>("auth-db")
    .AddDbContextCheck<AccountsDbContext>("accounts-db")
    .AddDbContextCheck<TransfersDbContext>("transfers-db")
    .AddDbContextCheck<NotificationsDbContext>("notifications-db")
    .AddDbContextCheck<AuditDbContext>("audit-db");

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

using (var scope = app.Services.CreateScope())
{
    var contexts = new DbContext[]
    {
        scope.ServiceProvider.GetRequiredService<AuthDbContext>(),
        scope.ServiceProvider.GetRequiredService<AccountsDbContext>(),
        scope.ServiceProvider.GetRequiredService<TransfersDbContext>(),
        scope.ServiceProvider.GetRequiredService<NotificationsDbContext>(),
        scope.ServiceProvider.GetRequiredService<AuditDbContext>()
    };
    foreach (var ctx in contexts)
        ctx.Database.Migrate();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseFinBankObservability();

app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.MapAccountsEndpoints();
app.MapTransfersEndpoints();
app.MapNotificationsEndpoints();
app.MapAuditEndpoints();

app.Run();

public partial class Program { }

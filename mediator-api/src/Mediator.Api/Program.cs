using Hangfire;
using Hangfire.PostgreSql;
using Mediator.Api.Data;
using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// Persistent background jobs (synthesis, wiki updates, rebuild) in the existing
// Postgres — Hangfire creates its own "hangfire" schema on first start.
// Interrupted jobs are re-queued after a redeploy.
builder.Services.AddHangfire(cfg => cfg
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(
        builder.Configuration.GetConnectionString("DefaultConnection"))));
// WorkerCount = 2: a long wiki rebuild must not block a live couple's synthesis.
builder.Services.AddHangfireServer(o => o.WorkerCount = 2);
builder.Services.AddScoped<BackgroundJobs>();

builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddHttpClient<IAiGatewayService, AiGatewayService>(c =>
    // Synthesis runs many sequential reasoning-model calls; allow generous
    // headroom so a slow-but-working analysis never gets cancelled mid-flight.
    c.Timeout = TimeSpan.FromMinutes(20));
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSingleton<IEncryptionService, EncryptionService>();
builder.Services.AddScoped<IRoundService, RoundService>();
builder.Services.AddScoped<ISessionService, SessionService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IRefreshTokenService, RefreshTokenService>();
builder.Services.AddScoped<IContactService, ContactService>();

builder.Services.AddScoped<IMagicLinkService>(sp =>
{
    var db = sp.GetRequiredService<AppDbContext>();
    var users = sp.GetRequiredService<IUserService>();
    var email = sp.GetRequiredService<IEmailService>();
    var appUrl = builder.Configuration["AppBaseUrl"] ?? "http://localhost:5173";
    return new MagicLinkService(db, users, email, appUrl);
});

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key is required");
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "mediator-api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "mediator-web";
var jwtExpiry = int.TryParse(builder.Configuration["Jwt:ExpiryMinutes"], out var e) ? e : 60;
builder.Services.AddSingleton<IJwtService>(
    new JwtService(jwtKey, jwtIssuer, jwtAudience, jwtExpiry));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddHttpClient<IEmailService, ResendEmailService>((sp, c) =>
{
    var apiKey = builder.Configuration["Email:ResendApiKey"] ?? "";
    c.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");
});

var allowedOrigins = (builder.Configuration["AllowedOrigins"] ?? "http://localhost:5173,http://localhost:3000")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins(allowedOrigins)
     .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
// Job dashboard is dev-only; production diagnostics = logs.
if (app.Environment.IsDevelopment())
    app.UseHangfireDashboard("/hangfire");
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();
app.MapHub<SessionHub>("/hubs/session");
app.Run();

public partial class Program { }

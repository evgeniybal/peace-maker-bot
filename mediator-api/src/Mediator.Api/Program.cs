using Mediator.Api.Data;
using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddHttpClient<IAiGatewayService, AiGatewayService>(c =>
    // Synthesis runs many sequential reasoning-model calls; allow generous
    // headroom so a slow-but-working analysis never gets cancelled mid-flight.
    c.Timeout = TimeSpan.FromMinutes(20));
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSingleton<IEncryptionService, EncryptionService>();
builder.Services.AddScoped<ISessionService, SessionService>();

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
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();
app.MapHub<SessionHub>("/hubs/session");
app.Run();

public partial class Program { }

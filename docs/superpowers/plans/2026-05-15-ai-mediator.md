# AI Mediator — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `superpowers:subagent-driven-development` (recommended) or `superpowers:executing-plans` to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build an MVP of AI Mediator — a privacy-first conflict resolution app for couples with async AI coaching, confidential per-participant input, and synthesized shared output.

**Architecture:** Three services. `mediator-api` (.NET 8) owns sessions, tokens, AES-256 encryption, PostgreSQL storage, and SignalR. `mediator-ai` (Python + FastAPI) is stateless — receives dialog history, runs agent pipeline via Claude, returns reports. `mediator-web` (React) talks only to `mediator-api`. SignalR pushes real-time status to the browser.

**Tech Stack:** .NET 8 · ASP.NET Core · EF Core 8 · Npgsql · SignalR · xUnit | Python 3.11 · FastAPI · Anthropic SDK · pytest · pytest-asyncio | React 18 · TypeScript · Vite · Tailwind CSS · @microsoft/signalr · Vitest · React Testing Library

---

## File Structure

### mediator-api
```
mediator-api/
├── src/Mediator.Api/
│   ├── Program.cs
│   ├── appsettings.json
│   ├── appsettings.Development.json
│   ├── Data/AppDbContext.cs
│   ├── Models/
│   │   ├── Session.cs
│   │   ├── Participant.cs
│   │   └── SharedOutput.cs
│   ├── Services/
│   │   ├── IEncryptionService.cs
│   │   ├── EncryptionService.cs
│   │   ├── ISessionService.cs
│   │   ├── SessionService.cs
│   │   ├── IAiGatewayService.cs
│   │   └── AiGatewayService.cs
│   ├── Hubs/SessionHub.cs
│   └── Controllers/
│       ├── SessionsController.cs
│       ├── CoachingController.cs
│       └── ReportsController.cs
└── tests/Mediator.Api.Tests/
    ├── EncryptionServiceTests.cs
    └── SessionServiceTests.cs
```

### mediator-ai
```
mediator-ai/
├── src/
│   ├── state.py          # Pydantic NVC models
│   ├── agents/
│   │   ├── coach.py      # NVC coaching conversation
│   │   ├── cleaner.py    # Remove accusations/blame
│   │   ├── needs_extractor.py
│   │   ├── mediator.py   # Find common ground
│   │   └── report.py     # Personal + shared reports
│   ├── pipeline.py       # Orchestrates agents sequentially
│   └── api.py            # FastAPI app
├── tests/
│   ├── test_cleaner.py
│   ├── test_mediator.py
│   └── test_api.py
├── requirements.txt
└── pyproject.toml
```

### mediator-web
```
mediator-web/
├── src/
│   ├── main.tsx
│   ├── App.tsx
│   ├── api/client.ts
│   ├── hooks/useSignalR.ts
│   └── pages/
│       ├── CreateSession.tsx
│       ├── CoachingChat.tsx
│       ├── WaitingRoom.tsx
│       └── Reports.tsx
├── tests/
│   ├── CreateSession.test.tsx
│   └── Reports.test.tsx
└── vite.config.ts
```

---

## Phase 1: mediator-api

### Task 1: Project setup + models + DB schema

**Files:**
- Create: `mediator-api/src/Mediator.Api/` (.NET project)
- Create: `mediator-api/src/Mediator.Api/Models/Session.cs`
- Create: `mediator-api/src/Mediator.Api/Models/Participant.cs`
- Create: `mediator-api/src/Mediator.Api/Models/SharedOutput.cs`
- Create: `mediator-api/src/Mediator.Api/Data/AppDbContext.cs`
- Create: `mediator-api/tests/Mediator.Api.Tests/` (xUnit project)

- [ ] **Step 1: Scaffold solution**

```bash
mkdir mediator-api && cd mediator-api
dotnet new webapi -n Mediator.Api -o src/Mediator.Api
dotnet new xunit -n Mediator.Api.Tests -o tests/Mediator.Api.Tests
dotnet new sln -n Mediator
dotnet sln add src/Mediator.Api tests/Mediator.Api.Tests
cd tests/Mediator.Api.Tests
dotnet add reference ../../src/Mediator.Api
dotnet add package Moq
dotnet add package Microsoft.AspNetCore.Mvc.Testing
cd ../../src/Mediator.Api
dotnet add package Npgsql.EntityFrameworkCore.PostgreSQL
dotnet add package Microsoft.EntityFrameworkCore.Design
```

Expected: `dotnet build` succeeds with no errors.

- [ ] **Step 2: Create models**

`src/Mediator.Api/Models/Session.cs`:
```csharp
namespace Mediator.Api.Models;

public enum SessionStatus { Waiting, Synthesizing, Complete }

public class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public SessionStatus Status { get; set; } = SessionStatus.Waiting;
    public int RoundNumber { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Participant> Participants { get; set; } = new List<Participant>();
    public SharedOutput? SharedOutput { get; set; }
}
```

`src/Mediator.Api/Models/Participant.cs`:
```csharp
namespace Mediator.Api.Models;

public class Participant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public Guid Token { get; set; } = Guid.NewGuid();
    public string DisplayName { get; set; } = string.Empty;
    public string? CoachingDialogEncrypted { get; set; }
    public string? PersonalReportEncrypted { get; set; }
    public bool IsReady { get; set; } = false;
    public Session Session { get; set; } = null!;
}
```

`src/Mediator.Api/Models/SharedOutput.cs`:
```csharp
namespace Mediator.Api.Models;

public class SharedOutput
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public string SharedReportEncrypted { get; set; } = string.Empty;
    public string CommonThemesJson { get; set; } = "[]";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Session Session { get; set; } = null!;
}
```

- [ ] **Step 3: Create AppDbContext**

`src/Mediator.Api/Data/AppDbContext.cs`:
```csharp
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<SharedOutput> SharedOutputs => Set<SharedOutput>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Participant>()
            .HasIndex(p => p.Token).IsUnique();

        modelBuilder.Entity<Session>()
            .HasOne(s => s.SharedOutput)
            .WithOne(so => so.Session)
            .HasForeignKey<SharedOutput>(so => so.SessionId);
    }
}
```

- [ ] **Step 4: Configure Program.cs**

Replace `src/Mediator.Api/Program.cs`:
```csharp
using Mediator.Api.Data;
using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddSignalR();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHttpClient();

builder.Services.AddSingleton<IEncryptionService, EncryptionService>();
builder.Services.AddScoped<ISessionService, SessionService>();
builder.Services.AddScoped<IAiGatewayService, AiGatewayService>();

builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins("http://localhost:5173")
     .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();
app.UseSwagger(); app.UseSwaggerUI();
app.UseCors();
app.MapControllers();
app.MapHub<SessionHub>("/hubs/session");
app.Run();

public partial class Program { }
```

- [ ] **Step 5: Add appsettings.Development.json**

`src/Mediator.Api/appsettings.Development.json`:
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Database=mediator_dev;Username=postgres;Password=postgres"
  },
  "Encryption": {
    "Key": "REPLACE_WITH_OUTPUT_OF_STEP_BELOW"
  },
  "AiService": {
    "BaseUrl": "http://localhost:8000"
  }
}
```

Generate a real 32-byte key:
```bash
python3 -c "import secrets, base64; print(base64.b64encode(secrets.token_bytes(32)).decode())"
```

Paste the output as the value of `Encryption:Key`.

- [ ] **Step 6: Run migration**

```bash
# Start PostgreSQL first if not running:
docker run -d -e POSTGRES_PASSWORD=postgres -p 5432:5432 postgres:16

cd src/Mediator.Api
dotnet ef migrations add InitialCreate
dotnet ef database update
```

Expected: Migration files appear in `Data/Migrations/`, no errors from `database update`.

- [ ] **Step 7: Commit**

```bash
git init && git add .
git commit -m "feat: .NET project setup, models, DB schema"
```

---

### Task 2: EncryptionService

**Files:**
- Create: `src/Mediator.Api/Services/IEncryptionService.cs`
- Create: `src/Mediator.Api/Services/EncryptionService.cs`
- Create: `tests/Mediator.Api.Tests/EncryptionServiceTests.cs`

- [ ] **Step 1: Write failing tests**

`tests/Mediator.Api.Tests/EncryptionServiceTests.cs`:
```csharp
using Mediator.Api.Services;
using Microsoft.Extensions.Configuration;

namespace Mediator.Api.Tests;

public class EncryptionServiceTests
{
    private static IEncryptionService CreateSut() =>
        new EncryptionService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> {
                ["Encryption:Key"] = Convert.ToBase64String(new byte[32])
            }).Build());

    [Fact]
    public void Encrypt_ThenDecrypt_ReturnsOriginal()
    {
        var sut = CreateSut();
        var plaintext = "Я чувствую себя непонятым";
        Assert.Equal(plaintext, sut.Decrypt(sut.Encrypt(plaintext)));
    }

    [Fact]
    public void Encrypt_SamePlaintext_ProducesDifferentCiphertexts()
    {
        var sut = CreateSut();
        Assert.NotEqual(sut.Encrypt("test"), sut.Encrypt("test"));
    }
}
```

- [ ] **Step 2: Verify failure**

```bash
cd tests/Mediator.Api.Tests && dotnet test --filter EncryptionServiceTests
```

Expected: Build error — `EncryptionService` not found.

- [ ] **Step 3: Implement**

`src/Mediator.Api/Services/IEncryptionService.cs`:
```csharp
namespace Mediator.Api.Services;

public interface IEncryptionService
{
    string Encrypt(string plaintext);
    string Decrypt(string ciphertext);
}
```

`src/Mediator.Api/Services/EncryptionService.cs`:
```csharp
using System.Security.Cryptography;
using System.Text;

namespace Mediator.Api.Services;

public class EncryptionService : IEncryptionService
{
    private readonly byte[] _key;

    public EncryptionService(IConfiguration config) =>
        _key = Convert.FromBase64String(config["Encryption:Key"]!);

    public string Encrypt(string plaintext)
    {
        using var aes = Aes.Create();
        aes.Key = _key;
        aes.GenerateIV();
        using var enc = aes.CreateEncryptor();
        var cipher = enc.TransformFinalBlock(Encoding.UTF8.GetBytes(plaintext), 0, plaintext.Length);
        var result = new byte[16 + cipher.Length];
        aes.IV.CopyTo(result, 0);
        cipher.CopyTo(result, 16);
        return Convert.ToBase64String(result);
    }

    public string Decrypt(string ciphertext)
    {
        var data = Convert.FromBase64String(ciphertext);
        using var aes = Aes.Create();
        aes.Key = _key;
        aes.IV = data[..16];
        using var dec = aes.CreateDecryptor();
        return Encoding.UTF8.GetString(dec.TransformFinalBlock(data, 16, data.Length - 16));
    }
}
```

- [ ] **Step 4: Run tests**

```bash
dotnet test --filter EncryptionServiceTests
```

Expected: 2 tests PASS.

- [ ] **Step 5: Commit**

```bash
git add . && git commit -m "feat: AES-256 encryption service (random IV per message)"
```

---

### Task 3: SessionService + Sessions API

**Files:**
- Create: `src/Mediator.Api/Services/ISessionService.cs`
- Create: `src/Mediator.Api/Services/SessionService.cs`
- Create: `src/Mediator.Api/Controllers/SessionsController.cs`
- Create: `tests/Mediator.Api.Tests/SessionServiceTests.cs`

- [ ] **Step 1: Write failing tests**

`tests/Mediator.Api.Tests/SessionServiceTests.cs`:
```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class SessionServiceTests
{
    private static AppDbContext MakeDb() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task CreateSession_ReturnsTwoParticipantsWithUniqueTokens()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        var session = await sut.CreateSessionAsync();
        Assert.Equal(2, session.Participants.Count);
        Assert.Equal(2, session.Participants.Select(p => p.Token).Distinct().Count());
    }

    [Fact]
    public async Task GetByToken_UnknownToken_ReturnsNull()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        Assert.Null(await sut.GetParticipantByTokenAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task SetReady_BothReady_StatusBecomesSynthesizing()
    {
        using var db = MakeDb();
        var sut = new SessionService(db);
        var session = await sut.CreateSessionAsync();
        var tokens = session.Participants.Select(p => p.Token).ToList();

        await sut.SetReadyAsync(tokens[0]);
        await sut.SetReadyAsync(tokens[1]);

        var updated = await db.Sessions.Include(s => s.Participants)
            .FirstAsync(s => s.Id == session.Id);
        Assert.Equal(SessionStatus.Synthesizing, updated.Status);
    }
}
```

- [ ] **Step 2: Verify failure**

```bash
dotnet test --filter SessionServiceTests
```

Expected: Build error — `SessionService` not found.

- [ ] **Step 3: Create interface**

`src/Mediator.Api/Services/ISessionService.cs`:
```csharp
using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface ISessionService
{
    Task<Session> CreateSessionAsync();
    Task<Participant?> GetParticipantByTokenAsync(Guid token);
    Task SetDisplayNameAsync(Guid token, string name);
    Task SaveCoachingDialogAsync(Guid token, string encryptedDialog);
    Task<bool> SetReadyAsync(Guid token);
    Task<Session> GetSessionWithParticipantsAsync(Guid sessionId);
    Task SaveReportsAsync(Guid sessionId, string encReportA, string encReportB,
        string encShared, string commonThemesJson);
    Task<SharedOutput?> GetSharedOutputAsync(Guid sessionId);
}
```

- [ ] **Step 4: Implement SessionService**

`src/Mediator.Api/Services/SessionService.cs`:
```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class SessionService : ISessionService
{
    private readonly AppDbContext _db;
    public SessionService(AppDbContext db) => _db = db;

    public async Task<Session> CreateSessionAsync()
    {
        var session = new Session { Participants = [new(), new()] };
        _db.Sessions.Add(session);
        await _db.SaveChangesAsync();
        return await _db.Sessions.Include(s => s.Participants)
            .FirstAsync(s => s.Id == session.Id);
    }

    public Task<Participant?> GetParticipantByTokenAsync(Guid token) =>
        _db.Participants.Include(p => p.Session)
            .ThenInclude(s => s.Participants)
            .FirstOrDefaultAsync(p => p.Token == token);

    public async Task SetDisplayNameAsync(Guid token, string name)
    {
        var p = await _db.Participants.FirstAsync(p => p.Token == token);
        p.DisplayName = name;
        await _db.SaveChangesAsync();
    }

    public async Task SaveCoachingDialogAsync(Guid token, string encryptedDialog)
    {
        var p = await _db.Participants.FirstAsync(p => p.Token == token);
        p.CoachingDialogEncrypted = encryptedDialog;
        await _db.SaveChangesAsync();
    }

    public async Task<bool> SetReadyAsync(Guid token)
    {
        var p = await _db.Participants.Include(p => p.Session)
            .ThenInclude(s => s.Participants)
            .FirstAsync(p => p.Token == token);
        p.IsReady = true;
        var bothReady = p.Session.Participants.All(x => x.IsReady || x.Token == token);
        if (bothReady) p.Session.Status = SessionStatus.Synthesizing;
        await _db.SaveChangesAsync();
        return bothReady;
    }

    public Task<Session> GetSessionWithParticipantsAsync(Guid sessionId) =>
        _db.Sessions.Include(s => s.Participants).FirstAsync(s => s.Id == sessionId);

    public async Task SaveReportsAsync(Guid sessionId, string encReportA, string encReportB,
        string encShared, string commonThemesJson)
    {
        var session = await _db.Sessions.Include(s => s.Participants)
            .FirstAsync(s => s.Id == sessionId);
        var parts = session.Participants.ToList();
        parts[0].PersonalReportEncrypted = encReportA;
        parts[1].PersonalReportEncrypted = encReportB;
        _db.SharedOutputs.Add(new SharedOutput {
            SessionId = sessionId,
            SharedReportEncrypted = encShared,
            CommonThemesJson = commonThemesJson
        });
        session.Status = SessionStatus.Complete;
        await _db.SaveChangesAsync();
    }

    public Task<SharedOutput?> GetSharedOutputAsync(Guid sessionId) =>
        _db.SharedOutputs.FirstOrDefaultAsync(so => so.SessionId == sessionId);
}
```

- [ ] **Step 5: Create SessionsController**

`src/Mediator.Api/Controllers/SessionsController.cs`:
```csharp
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/sessions")]
public class SessionsController : ControllerBase
{
    private readonly ISessionService _sessions;
    public SessionsController(ISessionService sessions) => _sessions = sessions;

    [HttpPost]
    public async Task<IActionResult> Create()
    {
        var session = await _sessions.CreateSessionAsync();
        var tokens = session.Participants.Select(p => p.Token).ToList();
        return Ok(new { sessionId = session.Id, tokenA = tokens[0], tokenB = tokens[1] });
    }

    [HttpGet("{token}")]
    public async Task<IActionResult> Get(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        return Ok(new {
            sessionId = p.SessionId,
            token = p.Token,
            displayName = p.DisplayName,
            sessionStatus = p.Session.Status.ToString(),
            isReady = p.IsReady
        });
    }

    [HttpPut("{token}/name")]
    public async Task<IActionResult> SetName(Guid token, [FromBody] SetNameRequest req)
    {
        if (await _sessions.GetParticipantByTokenAsync(token) is null) return NotFound();
        await _sessions.SetDisplayNameAsync(token, req.DisplayName);
        return NoContent();
    }
}

public record SetNameRequest(string DisplayName);
```

- [ ] **Step 6: Run tests**

```bash
dotnet test --filter SessionServiceTests
```

Expected: 3 tests PASS.

- [ ] **Step 7: Commit**

```bash
git add . && git commit -m "feat: session service, tokens, sessions API"
```

---

### Task 4: Coaching API + SignalR + Synthesis trigger

**Files:**
- Create: `src/Mediator.Api/Hubs/SessionHub.cs`
- Create: `src/Mediator.Api/Services/IAiGatewayService.cs`
- Create: `src/Mediator.Api/Services/AiGatewayService.cs`
- Create: `src/Mediator.Api/Controllers/CoachingController.cs`
- Create: `src/Mediator.Api/Controllers/ReportsController.cs`

- [ ] **Step 1: Create SignalR hub**

`src/Mediator.Api/Hubs/SessionHub.cs`:
```csharp
using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Hubs;

public class SessionHub : Hub
{
    public Task JoinSession(string groupId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, groupId);
}
```

- [ ] **Step 2: Create AI gateway**

`src/Mediator.Api/Services/IAiGatewayService.cs`:
```csharp
namespace Mediator.Api.Services;

public record CoachResponse(string Message, bool IsComplete);
public record SynthesisResult(string ReportA, string ReportB,
    string SharedReport, string CommonThemesJson);

public interface IAiGatewayService
{
    Task<CoachResponse> GetCoachResponseAsync(string displayName, List<object> dialog);
    Task<SynthesisResult> SynthesizeAsync(List<object> dialogA, List<object> dialogB);
}
```

`src/Mediator.Api/Services/AiGatewayService.cs`:
```csharp
using System.Text;
using System.Text.Json;

namespace Mediator.Api.Services;

public class AiGatewayService : IAiGatewayService
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private static readonly JsonSerializerOptions _opts = new() { PropertyNameCaseInsensitive = true };

    public AiGatewayService(HttpClient http, IConfiguration config)
    {
        _http = http;
        _baseUrl = config["AiService:BaseUrl"]!;
    }

    public async Task<CoachResponse> GetCoachResponseAsync(string displayName, List<object> dialog)
    {
        var body = JsonSerializer.Serialize(new { display_name = displayName, dialog });
        var res = await _http.PostAsync($"{_baseUrl}/coach/message",
            new StringContent(body, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<CoachResponse>(await res.Content.ReadAsStringAsync(), _opts)!;
    }

    public async Task<SynthesisResult> SynthesizeAsync(List<object> dialogA, List<object> dialogB)
    {
        var body = JsonSerializer.Serialize(new { dialog_a = dialogA, dialog_b = dialogB });
        var res = await _http.PostAsync($"{_baseUrl}/synthesize",
            new StringContent(body, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<SynthesisResult>(await res.Content.ReadAsStringAsync(), _opts)!;
    }
}
```

- [ ] **Step 3: Create CoachingController**

`src/Mediator.Api/Controllers/CoachingController.cs`:
```csharp
using System.Text.Json;
using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/coaching")]
public class CoachingController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly IHubContext<SessionHub> _hub;
    private readonly IServiceScopeFactory _scopes;

    public CoachingController(ISessionService sessions, IAiGatewayService ai,
        IEncryptionService enc, IHubContext<SessionHub> hub, IServiceScopeFactory scopes)
    {
        _sessions = sessions; _ai = ai; _enc = enc; _hub = hub; _scopes = scopes;
    }

    // Browser sends full dialog history each time; .NET relays to Python and returns AI reply.
    [HttpPost("{token}/message")]
    public async Task<IActionResult> SendMessage(Guid token, [FromBody] CoachMessageRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        var response = await _ai.GetCoachResponseAsync(p.DisplayName, req.Dialog);
        await _sessions.SaveCoachingDialogAsync(token,
            _enc.Encrypt(JsonSerializer.Serialize(req.Dialog)));
        return Ok(new { message = response.Message, isComplete = response.IsComplete });
    }

    // Called when user clicks "Готово". Saves final dialog, signals partner, triggers synthesis.
    [HttpPost("{token}/ready")]
    public async Task<IActionResult> MarkReady(Guid token, [FromBody] ReadyRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        await _sessions.SaveCoachingDialogAsync(token,
            _enc.Encrypt(JsonSerializer.Serialize(req.FinalDialog)));

        var bothReady = await _sessions.SetReadyAsync(token);

        // Notify both participants' tabs (each tab joins its own token group)
        foreach (var participant in p.Session.Participants)
            await _hub.Clients.Group(participant.Token.ToString())
                .SendAsync("PartnerStatusChanged", new { isReady = true });

        if (bothReady)
        {
            foreach (var participant in p.Session.Participants)
                await _hub.Clients.Group(participant.Token.ToString())
                    .SendAsync("SynthesisStarted");

            // Run synthesis in background — capture scope factory, not request-scoped services
            var sessionId = p.SessionId;
            var scopes = _scopes;
            var hub = _hub;
            _ = Task.Run(() => RunSynthesisAsync(sessionId, scopes, hub));
        }

        return Ok(new { bothReady });
    }

    private static async Task RunSynthesisAsync(
        Guid sessionId, IServiceScopeFactory scopes, IHubContext<SessionHub> hub)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            var sessions = sp.GetRequiredService<ISessionService>();
            var ai = sp.GetRequiredService<IAiGatewayService>();
            var enc = sp.GetRequiredService<IEncryptionService>();

            var session = await sessions.GetSessionWithParticipantsAsync(sessionId);
            var parts = session.Participants.ToList();

            var dialogA = JsonSerializer.Deserialize<List<object>>(
                enc.Decrypt(parts[0].CoachingDialogEncrypted!))!;
            var dialogB = JsonSerializer.Deserialize<List<object>>(
                enc.Decrypt(parts[1].CoachingDialogEncrypted!))!;

            var result = await ai.SynthesizeAsync(dialogA, dialogB);

            await sessions.SaveReportsAsync(sessionId,
                enc.Encrypt(result.ReportA),
                enc.Encrypt(result.ReportB),
                enc.Encrypt(result.SharedReport),
                result.CommonThemesJson);

            foreach (var participant in session.Participants)
                await hub.Clients.Group(participant.Token.ToString()).SendAsync("ReportsReady");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Synthesis failed for {sessionId}: {ex.Message}");
        }
    }
}

public record CoachMessageRequest(List<object> Dialog);
public record ReadyRequest(List<object> FinalDialog);
```

- [ ] **Step 4: Create ReportsController**

`src/Mediator.Api/Controllers/ReportsController.cs`:
```csharp
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/reports")]
public class ReportsController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IEncryptionService _enc;

    public ReportsController(ISessionService sessions, IEncryptionService enc)
    {
        _sessions = sessions; _enc = enc;
    }

    [HttpGet("{token}/personal")]
    public async Task<IActionResult> GetPersonal(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p?.PersonalReportEncrypted is null) return NotFound();
        return Ok(new { report = _enc.Decrypt(p.PersonalReportEncrypted) });
    }

    [HttpGet("{token}/shared")]
    public async Task<IActionResult> GetShared(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        var shared = await _sessions.GetSharedOutputAsync(p.SessionId);
        if (shared is null) return NotFound();
        return Ok(new {
            report = _enc.Decrypt(shared.SharedReportEncrypted),
            commonThemes = shared.CommonThemesJson
        });
    }
}
```

- [ ] **Step 5: Run all tests + start server**

```bash
dotnet test
dotnet run --project src/Mediator.Api
```

Expected: All tests pass. Server starts on `http://localhost:5000`. Swagger at `http://localhost:5000/swagger`.

- [ ] **Step 6: Commit**

```bash
git add . && git commit -m "feat: coaching API, SignalR hub, synthesis trigger, reports API"
```

---

## Phase 2: mediator-ai

### Task 5: Python project setup + NVC state schema

**Files:**
- Create: `mediator-ai/requirements.txt`
- Create: `mediator-ai/pyproject.toml`
- Create: `mediator-ai/src/state.py`

- [ ] **Step 1: Create structure + install deps**

```bash
mkdir mediator-ai && cd mediator-ai
python3 -m venv .venv && source .venv/bin/activate
mkdir -p src/agents tests
touch src/__init__.py src/agents/__init__.py
```

`requirements.txt`:
```
anthropic>=0.34.0
fastapi>=0.115.0
uvicorn>=0.30.0
pydantic>=2.0.0
pytest>=8.0.0
pytest-asyncio>=0.23.0
httpx>=0.27.0
```

```bash
pip install -r requirements.txt
```

`pyproject.toml`:
```toml
[tool.pytest.ini_options]
asyncio_mode = "auto"
testpaths = ["tests"]
pythonpath = ["src"]
```

- [ ] **Step 2: Write failing test**

`tests/test_state.py`:
```python
from state import NvcData

def test_nvc_has_all_fields():
    nvc = NvcData(facts=["мы поспорили"], feelings=["обида"],
                  needs=["понимание"], wishes=["примириться"])
    assert nvc.hidden_needs == []
```

- [ ] **Step 3: Run to verify failure**

```bash
PYTHONPATH=src pytest tests/test_state.py -v
```

Expected: `ModuleNotFoundError: No module named 'state'`

- [ ] **Step 4: Create state.py**

`src/state.py`:
```python
from pydantic import BaseModel
from typing import Optional

class NvcData(BaseModel):
    facts: list[str]
    feelings: list[str]
    needs: list[str]
    wishes: list[str]
    hidden_needs: list[str] = []

class SynthesisInput(BaseModel):
    dialog_a: list[dict]
    dialog_b: list[dict]

class SynthesisOutput(BaseModel):
    report_a: str
    report_b: str
    shared_report: str
    common_themes_json: str
```

- [ ] **Step 5: Run test**

```bash
PYTHONPATH=src pytest tests/test_state.py -v
```

Expected: 1 test PASS.

- [ ] **Step 6: Commit**

```bash
git add . && git commit -m "feat: Python project setup, NVC state schema"
```

---

### Task 6: Coach Agent

**Files:**
- Create: `src/agents/coach.py`

The coach is a stateless function — `.NET` passes the full dialog history each call, Python calls Claude and returns the next reply. No LangGraph node needed here.

- [ ] **Step 1: Write failing test**

`tests/test_coach.py`:
```python
import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from agents.coach import get_coach_response

@pytest.mark.asyncio
async def test_returns_message_and_flag():
    mock = MagicMock()
    mock.content = [MagicMock(text="Расскажи подробнее, что именно произошло?")]
    with patch("agents.coach.anthropic.AsyncAnthropic") as M:
        M.return_value.messages.create = AsyncMock(return_value=mock)
        result = await get_coach_response("Ольга", [{"role": "user", "content": "Мы поспорили"}])
    assert "message" in result
    assert isinstance(result["is_complete"], bool)

@pytest.mark.asyncio
async def test_detects_coaching_complete():
    mock = MagicMock()
    mock.content = [MagicMock(text='COACHING_COMPLETE {"facts":["спор"],"feelings":["обида"],"needs":["понимание"],"wishes":["мир"]}')]
    with patch("agents.coach.anthropic.AsyncAnthropic") as M:
        M.return_value.messages.create = AsyncMock(return_value=mock)
        result = await get_coach_response("Ольга", [])
    assert result["is_complete"] is True
    assert "nvc_json" in result
```

- [ ] **Step 2: Run to verify failure**

```bash
PYTHONPATH=src pytest tests/test_coach.py -v
```

Expected: `ModuleNotFoundError`

- [ ] **Step 3: Implement**

`src/agents/coach.py`:
```python
import re
import anthropic

SYSTEM = """You are a compassionate AI coach helping {name} reflect on a conflict with their partner.
Use Non-Violent Communication (NVC) by Marshall Rosenberg. Guide them through:
1. Facts — what happened, without judgment
2. Feelings — what emotions arose
3. Needs — what underlying needs were affected
4. Wishes — what they would like to happen

Rules: ask ONE question at a time. Be warm, curious, non-judgmental. Never take sides.
When you have enough (5-8 exchanges), respond ONLY with:
COACHING_COMPLETE {{"facts":[],"feelings":[],"needs":[],"wishes":[]}}
(fill arrays in {name}'s language based on what they shared)
"""

async def get_coach_response(display_name: str, dialog: list[dict]) -> dict:
    client = anthropic.AsyncAnthropic()
    messages = dialog if dialog else [{"role": "user", "content": "Я готов(а) начать"}]
    response = await client.messages.create(
        model="claude-sonnet-4-6",
        max_tokens=600,
        system=SYSTEM.format(name=display_name),
        messages=messages
    )
    text = response.content[0].text
    if "COACHING_COMPLETE" in text:
        match = re.search(r'\{.*\}', text, re.DOTALL)
        return {
            "message": text.split("COACHING_COMPLETE")[0].strip(),
            "is_complete": True,
            "nvc_json": match.group(0) if match else "{}"
        }
    return {"message": text, "is_complete": False}
```

- [ ] **Step 4: Run tests**

```bash
PYTHONPATH=src pytest tests/test_coach.py -v
```

Expected: 2 tests PASS.

- [ ] **Step 5: Commit**

```bash
git add . && git commit -m "feat: coach agent — NVC coaching conversation"
```

---

### Task 7: Cleaner, Needs Extractor, Mediator, Report agents

**Files:**
- Create: `src/agents/cleaner.py`
- Create: `src/agents/needs_extractor.py`
- Create: `src/agents/mediator.py`
- Create: `src/agents/report.py`
- Create: `tests/test_cleaner.py`
- Create: `tests/test_mediator.py`

- [ ] **Step 1: Write failing tests**

`tests/test_cleaner.py`:
```python
import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from state import NvcData
from agents.cleaner import clean_nvc

@pytest.mark.asyncio
async def test_clean_nvc_returns_nvc_data():
    mock = MagicMock()
    mock.content = [MagicMock(text='{"facts":["произошёл спор"],"feelings":["обида"],"needs":["понимание"],"wishes":["мир"],"hidden_needs":[]}')]
    with patch("agents.cleaner.anthropic.AsyncAnthropic") as M:
        M.return_value.messages.create = AsyncMock(return_value=mock)
        raw = NvcData(facts=["ты всегда меня игнорируешь"], feelings=["злость"],
                      needs=["внимание"], wishes=["слушай меня"])
        result = await clean_nvc(raw)
    assert isinstance(result, NvcData)
```

`tests/test_mediator.py`:
```python
import pytest
from unittest.mock import AsyncMock, patch, MagicMock
from state import NvcData
from agents.mediator import find_common_ground

@pytest.mark.asyncio
async def test_returns_bridge_topics():
    mock = MagicMock()
    mock.content = [MagicMock(text='{"shared_needs":["близость"],"shared_wishes":["диалог"],"bridge_topics":["Как мы можем уделять время друг другу?"]}')]
    with patch("agents.mediator.anthropic.AsyncAnthropic") as M:
        M.return_value.messages.create = AsyncMock(return_value=mock)
        nvc = NvcData(facts=[], feelings=["одиночество"], needs=["близость"], wishes=["время вместе"])
        result = await find_common_ground(nvc, nvc)
    assert "bridge_topics" in result
    assert isinstance(result["bridge_topics"], list)
```

- [ ] **Step 2: Run to verify failures**

```bash
PYTHONPATH=src pytest tests/test_cleaner.py tests/test_mediator.py -v
```

Expected: Import errors.

- [ ] **Step 3: Implement cleaner.py**

`src/agents/cleaner.py`:
```python
import json
import anthropic
from state import NvcData

SYSTEM = """Receive an NVC data object. Rewrite any accusatory or aggressive language into neutral statements.
"You always ignore me" → "There is a pattern where the person feels unseen"
Return ONLY valid JSON: {"facts":[],"feelings":[],"needs":[],"wishes":[],"hidden_needs":[]}"""

async def clean_nvc(nvc: NvcData) -> NvcData:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=800, system=SYSTEM,
        messages=[{"role": "user", "content": nvc.model_dump_json()}]
    )
    return NvcData(**json.loads(response.content[0].text))
```

- [ ] **Step 4: Implement needs_extractor.py**

`src/agents/needs_extractor.py`:
```python
import json
import anthropic
from state import NvcData

SYSTEM = """Receive an NVC object. Find HIDDEN needs — what the person didn't say directly.
If someone says "just listen to me", the hidden need might be "validation" or "feeling important".
Return ONLY a JSON array of 1-3 strings. Example: ["безопасность","признание"]"""

async def extract_hidden_needs(nvc: NvcData) -> NvcData:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=200, system=SYSTEM,
        messages=[{"role": "user", "content": nvc.model_dump_json()}]
    )
    hidden = json.loads(response.content[0].text)
    return nvc.model_copy(update={"hidden_needs": hidden})
```

- [ ] **Step 5: Implement mediator.py**

`src/agents/mediator.py`:
```python
import json
import anthropic
from state import NvcData

SYSTEM = """You are a neutral mediator. Receive two NVC objects from two people in conflict.
Find COMMON GROUND — what both share. CRITICAL: do NOT reveal what one person said verbatim.

Return ONLY JSON:
{"shared_needs":[],"shared_wishes":[],"bridge_topics":["3 open questions starting with Как мы... or Что если..."]}"""

async def find_common_ground(nvc_a: NvcData, nvc_b: NvcData) -> dict:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=600, system=SYSTEM,
        messages=[{"role": "user", "content": f"Person A: {nvc_a.model_dump_json()}\nPerson B: {nvc_b.model_dump_json()}"}]
    )
    return json.loads(response.content[0].text)
```

- [ ] **Step 6: Implement report.py**

`src/agents/report.py`:
```python
import anthropic

PERSONAL_SYS = """Write a SHORT personal insight (3-4 paragraphs) for this person based on their NVC data.
Cover: their hidden needs (gently), what they may not have expressed, one reflection before the conversation.
Write in second person (Ты...). Warm, not clinical. Do NOT mention their partner's words. Write in Russian."""

SHARED_SYS = """Write a shared document for both people to read together based on the mediation analysis.
Cover: neutral situation description (no blame), what BOTH care about, 3 conversation starters.
CRITICAL: Do NOT quote either person. Use "both of you", "there is a shared need for". Write in Russian."""

async def generate_personal_report(nvc_json: str, common_ground: dict) -> str:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=800, system=PERSONAL_SYS,
        messages=[{"role": "user", "content": f"NVC: {nvc_json}\nCommon: {common_ground}"}]
    )
    return response.content[0].text

async def generate_shared_report(common_ground: dict) -> str:
    client = anthropic.AsyncAnthropic()
    response = await client.messages.create(
        model="claude-sonnet-4-6", max_tokens=1000, system=SHARED_SYS,
        messages=[{"role": "user", "content": str(common_ground)}]
    )
    return response.content[0].text
```

- [ ] **Step 7: Run tests**

```bash
PYTHONPATH=src pytest tests/test_cleaner.py tests/test_mediator.py -v
```

Expected: 2 tests PASS.

- [ ] **Step 8: Commit**

```bash
git add . && git commit -m "feat: cleaner, needs extractor, mediator, report agents"
```

---

### Task 8: Synthesis pipeline + FastAPI endpoints

**Files:**
- Create: `src/pipeline.py`
- Create: `src/api.py`
- Create: `tests/test_api.py`

- [ ] **Step 1: Write failing API test**

`tests/test_api.py`:
```python
import pytest
from unittest.mock import AsyncMock, patch
from httpx import AsyncClient, ASGITransport
from api import app

@pytest.mark.asyncio
async def test_coach_endpoint_returns_message():
    with patch("api.get_coach_response", new_callable=AsyncMock) as mock:
        mock.return_value = {"message": "Расскажи подробнее", "is_complete": False}
        async with AsyncClient(transport=ASGITransport(app=app), base_url="http://test") as c:
            r = await c.post("/coach/message", json={"display_name": "Ольга", "dialog": []})
    assert r.status_code == 200
    assert r.json()["is_complete"] is False

@pytest.mark.asyncio
async def test_synthesize_endpoint_returns_reports():
    with patch("api.run_synthesis", new_callable=AsyncMock) as mock:
        mock.return_value = {
            "report_a": "отчёт A", "report_b": "отчёт B",
            "shared_report": "общий", "common_themes_json": "[]"
        }
        async with AsyncClient(transport=ASGITransport(app=app), base_url="http://test") as c:
            r = await c.post("/synthesize", json={"dialog_a": [], "dialog_b": []})
    assert r.status_code == 200
    assert "report_a" in r.json()
```

- [ ] **Step 2: Verify failure**

```bash
PYTHONPATH=src pytest tests/test_api.py -v
```

Expected: `ModuleNotFoundError: No module named 'api'`

- [ ] **Step 3: Create pipeline.py**

`src/pipeline.py`:
```python
import asyncio
import json
import re
from state import NvcData, SynthesisOutput
from agents.cleaner import clean_nvc
from agents.needs_extractor import extract_hidden_needs
from agents.mediator import find_common_ground
from agents.report import generate_personal_report, generate_shared_report

def _extract_nvc(dialog: list[dict]) -> NvcData:
    for msg in reversed(dialog):
        if msg.get("role") == "assistant" and "COACHING_COMPLETE" in msg.get("content", ""):
            match = re.search(r'\{.*\}', msg["content"], re.DOTALL)
            if match:
                try:
                    return NvcData(**json.loads(match.group(0)))
                except Exception:
                    pass
    return NvcData(facts=[], feelings=[], needs=[], wishes=[])

async def run_synthesis(dialog_a: list[dict], dialog_b: list[dict]) -> dict:
    nvc_a_raw = _extract_nvc(dialog_a)
    nvc_b_raw = _extract_nvc(dialog_b)

    cleaned_a, cleaned_b = await asyncio.gather(clean_nvc(nvc_a_raw), clean_nvc(nvc_b_raw))
    enriched_a, enriched_b = await asyncio.gather(
        extract_hidden_needs(cleaned_a), extract_hidden_needs(cleaned_b))

    common = await find_common_ground(enriched_a, enriched_b)

    report_a, report_b, shared = await asyncio.gather(
        generate_personal_report(enriched_a.model_dump_json(), common),
        generate_personal_report(enriched_b.model_dump_json(), common),
        generate_shared_report(common)
    )

    return {
        "report_a": report_a, "report_b": report_b,
        "shared_report": shared,
        "common_themes_json": json.dumps(common.get("shared_needs", []))
    }
```

- [ ] **Step 4: Create api.py**

`src/api.py`:
```python
from fastapi import FastAPI
from pydantic import BaseModel
from agents.coach import get_coach_response
from pipeline import run_synthesis

app = FastAPI(title="Mediator AI")

class CoachRequest(BaseModel):
    display_name: str
    dialog: list[dict]

class SynthesisRequest(BaseModel):
    dialog_a: list[dict]
    dialog_b: list[dict]

@app.post("/coach/message")
async def coach_message(req: CoachRequest):
    return await get_coach_response(req.display_name, req.dialog)

@app.post("/synthesize")
async def synthesize(req: SynthesisRequest):
    return await run_synthesis(req.dialog_a, req.dialog_b)

@app.get("/health")
async def health():
    return {"status": "ok"}
```

- [ ] **Step 5: Run tests**

```bash
PYTHONPATH=src pytest -v
```

Expected: All tests PASS.

- [ ] **Step 6: Start server manually to verify**

```bash
cd src && ANTHROPIC_API_KEY=your_key uvicorn api:app --reload --port 8000
```

Expected: `Uvicorn running on http://127.0.0.1:8000`. Docs at `http://localhost:8000/docs`.

- [ ] **Step 7: Commit**

```bash
git add . && git commit -m "feat: synthesis pipeline + FastAPI — AI service complete"
```

---

## Phase 3: mediator-web

### Task 9: React project setup + API client

**Files:**
- Create: `mediator-web/` (Vite project)
- Create: `mediator-web/src/api/client.ts`

- [ ] **Step 1: Scaffold project**

```bash
npm create vite@latest mediator-web -- --template react-ts
cd mediator-web && npm install
npm install @microsoft/signalr react-router-dom
npm install -D tailwindcss postcss autoprefixer
npx tailwindcss init -p
npm install -D vitest @testing-library/react @testing-library/jest-dom @testing-library/user-event jsdom
```

- [ ] **Step 2: Configure Tailwind**

`tailwind.config.ts` — replace content:
```ts
export default {
  content: ["./index.html", "./src/**/*.{ts,tsx}"],
  theme: { extend: {} },
  plugins: [],
}
```

`src/index.css` — replace with:
```css
@tailwind base;
@tailwind components;
@tailwind utilities;
```

- [ ] **Step 3: Configure Vitest**

`vite.config.ts`:
```ts
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

export default defineConfig({
  plugins: [react()],
  test: { globals: true, environment: 'jsdom', setupFiles: './src/test-setup.ts' },
})
```

`src/test-setup.ts`:
```ts
import '@testing-library/jest-dom'
```

- [ ] **Step 4: Create API client**

`src/api/client.ts`:
```ts
const BASE = import.meta.env.VITE_API_URL ?? 'http://localhost:5000'

async function req<T>(path: string, opts?: RequestInit): Promise<T> {
  const res = await fetch(`${BASE}${path}`, {
    headers: { 'Content-Type': 'application/json' }, ...opts,
  })
  if (!res.ok) throw new Error(`${res.status} ${path}`)
  return res.json()
}

export const api = {
  createSession: () =>
    req<{ sessionId: string; tokenA: string; tokenB: string }>('/api/sessions', { method: 'POST' }),
  getSession: (token: string) =>
    req<{ displayName: string; sessionStatus: string; isReady: boolean }>(`/api/sessions/${token}`),
  setName: (token: string, displayName: string) =>
    req(`/api/sessions/${token}/name`, { method: 'PUT', body: JSON.stringify({ displayName }) }),
  sendCoachMessage: (token: string, dialog: object[]) =>
    req<{ message: string; isComplete: boolean }>(`/api/coaching/${token}/message`,
      { method: 'POST', body: JSON.stringify({ dialog }) }),
  markReady: (token: string, finalDialog: object[]) =>
    req<{ bothReady: boolean }>(`/api/coaching/${token}/ready`,
      { method: 'POST', body: JSON.stringify({ finalDialog }) }),
  getPersonalReport: (token: string) =>
    req<{ report: string }>(`/api/reports/${token}/personal`),
  getSharedReport: (token: string) =>
    req<{ report: string; commonThemes: string }>(`/api/reports/${token}/shared`),
}
```

- [ ] **Step 5: Commit**

```bash
git add . && git commit -m "feat: React project setup, Tailwind, API client"
```

---

### Task 10: Pages + routing

**Files:**
- Create: `src/hooks/useSignalR.ts`
- Create: `src/pages/CreateSession.tsx`
- Create: `src/pages/CoachingChat.tsx`
- Create: `src/pages/WaitingRoom.tsx`
- Create: `src/pages/Reports.tsx`
- Create: `src/App.tsx`
- Create: `tests/CreateSession.test.tsx`
- Create: `tests/Reports.test.tsx`

- [ ] **Step 1: Write failing tests**

`tests/CreateSession.test.tsx`:
```tsx
import { render, screen, fireEvent, waitFor } from '@testing-library/react'
import { vi } from 'vitest'
import CreateSession from '../src/pages/CreateSession'

vi.mock('../src/api/client', () => ({
  api: {
    createSession: vi.fn().mockResolvedValue({
      sessionId: 'sess-1', tokenA: 'aaaa-bbbb', tokenB: 'cccc-dddd'
    })
  }
}))

test('shows session links after clicking create', async () => {
  render(<CreateSession />)
  fireEvent.click(screen.getByText(/Создать сессию/i))
  await waitFor(() => expect(screen.getAllByText(/aaaa-bbbb/i).length).toBeGreaterThan(0))
})
```

`tests/Reports.test.tsx`:
```tsx
import { render, screen, waitFor } from '@testing-library/react'
import { vi } from 'vitest'
import Reports from '../src/pages/Reports'

vi.mock('../src/api/client', () => ({
  api: {
    getPersonalReport: vi.fn().mockResolvedValue({ report: 'Твои скрытые потребности...' }),
    getSharedReport: vi.fn().mockResolvedValue({ report: 'Общий отчёт', commonThemes: '[]' }),
  }
}))

test('shows personal report content', async () => {
  render(<Reports token="test-token" />)
  await waitFor(() => expect(screen.getByText(/Твои скрытые потребности/i)).toBeInTheDocument())
})
```

- [ ] **Step 2: Run to verify failures**

```bash
npx vitest run
```

Expected: `Cannot find module '../src/pages/CreateSession'`

- [ ] **Step 3: Create useSignalR hook**

`src/hooks/useSignalR.ts`:
```ts
import { useEffect } from 'react'
import * as signalR from '@microsoft/signalr'

export function useSignalR(groupId: string, onEvent: (event: string, data?: unknown) => void) {
  useEffect(() => {
    const conn = new signalR.HubConnectionBuilder()
      .withUrl(`${import.meta.env.VITE_API_URL ?? 'http://localhost:5000'}/hubs/session`)
      .withAutomaticReconnect().build()

    conn.on('PartnerStatusChanged', d => onEvent('PartnerStatusChanged', d))
    conn.on('SynthesisStarted', () => onEvent('SynthesisStarted'))
    conn.on('ReportsReady', () => onEvent('ReportsReady'))

    conn.start().then(() => conn.invoke('JoinSession', groupId))
    return () => { conn.stop() }
  }, [groupId])
}
```

- [ ] **Step 4: Create CreateSession page**

`src/pages/CreateSession.tsx`:
```tsx
import { useState } from 'react'
import { api } from '../api/client'

export default function CreateSession() {
  const [tokens, setTokens] = useState<{ tokenA: string; tokenB: string } | null>(null)
  const [loading, setLoading] = useState(false)

  const create = async () => {
    setLoading(true)
    const r = await api.createSession()
    setTokens({ tokenA: r.tokenA, tokenB: r.tokenB })
    setLoading(false)
  }

  if (tokens) return (
    <div className="max-w-lg mx-auto mt-20 p-8 bg-white rounded-2xl shadow space-y-6">
      <h1 className="text-2xl font-semibold text-slate-800">Сессия создана</h1>
      <p className="text-slate-500 text-sm">Отправьте каждую ссылку своему партнёру отдельно</p>
      {[tokens.tokenA, tokens.tokenB].map((t, i) => (
        <div key={i} className="p-4 bg-slate-50 rounded-xl">
          <p className="text-xs text-slate-400 mb-1">Ссылка {i + 1}</p>
          <p className="font-mono text-sm break-all text-slate-700">
            {window.location.origin}/session/{t}
          </p>
          <button onClick={() => navigator.clipboard.writeText(`${window.location.origin}/session/${t}`)}
            className="mt-2 text-xs text-blue-500 hover:text-blue-700">Скопировать</button>
        </div>
      ))}
    </div>
  )

  return (
    <div className="max-w-lg mx-auto mt-20 p-8 bg-white rounded-2xl shadow text-center">
      <h1 className="text-3xl font-semibold text-slate-800 mb-2">AI Mediator</h1>
      <p className="text-slate-500 mb-8">Безопасное пространство для честного разговора</p>
      <button onClick={create} disabled={loading}
        className="bg-blue-600 hover:bg-blue-700 text-white px-8 py-3 rounded-xl font-medium disabled:opacity-50">
        {loading ? 'Создаём...' : 'Создать сессию'}
      </button>
    </div>
  )
}
```

- [ ] **Step 5: Create CoachingChat page**

`src/pages/CoachingChat.tsx`:
```tsx
import { useState, useRef, useEffect } from 'react'
import { api } from '../api/client'

type Msg = { role: 'user' | 'assistant'; content: string }

export default function CoachingChat({ token }: { token: string }) {
  const [name, setName] = useState('')
  const [nameSet, setNameSet] = useState(false)
  const [msgs, setMsgs] = useState<Msg[]>([])
  const [input, setInput] = useState('')
  const [loading, setLoading] = useState(false)
  const [done, setDone] = useState(false)
  const bottom = useRef<HTMLDivElement>(null)

  useEffect(() => { bottom.current?.scrollIntoView({ behavior: 'smooth' }) }, [msgs])

  const submitName = async () => {
    if (!name.trim()) return
    await api.setName(token, name.trim())
    setNameSet(true)
    setLoading(true)
    const r = await api.sendCoachMessage(token, [])
    setMsgs([{ role: 'assistant', content: r.message }])
    setLoading(false)
  }

  const send = async () => {
    if (!input.trim() || loading) return
    const updated: Msg[] = [...msgs, { role: 'user', content: input }]
    setMsgs(updated); setInput(''); setLoading(true)
    const r = await api.sendCoachMessage(token, updated)
    setMsgs([...updated, { role: 'assistant', content: r.message }])
    setLoading(false)
    if (r.isComplete) setDone(true)
  }

  const markReady = async () => {
    await api.markReady(token, msgs)
    window.location.href = `/session/${token}/waiting`
  }

  if (!nameSet) return (
    <div className="max-w-md mx-auto mt-20 p-8 bg-white rounded-2xl shadow space-y-4">
      <h2 className="text-xl font-semibold text-slate-800">Как тебя зовут?</h2>
      <input value={name} onChange={e => setName(e.target.value)}
        onKeyDown={e => e.key === 'Enter' && submitName()}
        className="w-full border border-slate-200 rounded-xl px-4 py-3 focus:outline-none focus:ring-2 focus:ring-blue-300"
        placeholder="Твоё имя" />
      <button onClick={submitName}
        className="w-full bg-blue-600 text-white py-3 rounded-xl font-medium">Начать</button>
    </div>
  )

  return (
    <div className="max-w-lg mx-auto mt-4 flex flex-col" style={{ height: '90vh' }}>
      <div className="flex-1 overflow-y-auto space-y-3 p-4">
        {msgs.map((m, i) => (
          <div key={i} className={`flex ${m.role === 'user' ? 'justify-end' : 'justify-start'}`}>
            <div className={`max-w-xs px-4 py-3 rounded-2xl text-sm ${
              m.role === 'user' ? 'bg-blue-600 text-white' : 'bg-slate-100 text-slate-800'}`}>
              {m.content}
            </div>
          </div>
        ))}
        {loading && <p className="text-slate-400 text-sm pl-2">AI печатает...</p>}
        <div ref={bottom} />
      </div>
      {done ? (
        <div className="p-4 bg-green-50 border-t border-green-100 text-center">
          <p className="text-green-700 text-sm mb-3">Разговор завершён</p>
          <button onClick={markReady}
            className="bg-green-600 text-white px-6 py-2 rounded-xl text-sm font-medium">
            Готово — жду партнёра
          </button>
        </div>
      ) : (
        <div className="p-4 border-t border-slate-100 flex gap-2">
          <input value={input} onChange={e => setInput(e.target.value)}
            onKeyDown={e => e.key === 'Enter' && send()}
            className="flex-1 border border-slate-200 rounded-xl px-4 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-blue-300"
            placeholder="Напиши..." />
          <button onClick={send} disabled={loading}
            className="bg-blue-600 text-white px-4 py-2 rounded-xl text-sm disabled:opacity-40">→</button>
        </div>
      )}
    </div>
  )
}
```

- [ ] **Step 6: Create WaitingRoom page**

`src/pages/WaitingRoom.tsx`:
```tsx
import { useState } from 'react'
import { useSignalR } from '../hooks/useSignalR'

export default function WaitingRoom({ token, groupId }: { token: string; groupId: string }) {
  const [status, setStatus] = useState<'waiting' | 'synthesizing' | 'ready'>('waiting')

  useSignalR(groupId, (event) => {
    if (event === 'SynthesisStarted') setStatus('synthesizing')
    if (event === 'ReportsReady') {
      setStatus('ready')
      setTimeout(() => { window.location.href = `/session/${token}/reports` }, 1200)
    }
  })

  const labels = {
    waiting: { icon: '⏳', title: 'Ждём партнёра', sub: 'Как только партнёр завершит — начнётся анализ' },
    synthesizing: { icon: '🔄', title: 'AI анализирует...', sub: 'Займёт около минуты' },
    ready: { icon: '✅', title: 'Готово!', sub: 'Переходим к отчётам...' },
  }[status]

  return (
    <div className="max-w-lg mx-auto mt-20 p-8 bg-white rounded-2xl shadow text-center space-y-3">
      <div className={`text-4xl ${status === 'synthesizing' ? 'animate-spin' : ''}`}>{labels.icon}</div>
      <h2 className="text-xl font-semibold text-slate-800">{labels.title}</h2>
      <p className="text-slate-500 text-sm">{labels.sub}</p>
    </div>
  )
}
```

- [ ] **Step 7: Create Reports page**

`src/pages/Reports.tsx`:
```tsx
import { useState, useEffect } from 'react'
import { api } from '../api/client'

export default function Reports({ token }: { token: string }) {
  const [personal, setPersonal] = useState<string | null>(null)
  const [shared, setShared] = useState<string | null>(null)
  const [tab, setTab] = useState<'personal' | 'shared'>('personal')

  useEffect(() => {
    api.getPersonalReport(token).then(r => setPersonal(r.report))
    api.getSharedReport(token).then(r => setShared(r.report))
  }, [token])

  return (
    <div className="max-w-2xl mx-auto mt-8 p-4 space-y-4">
      <div className="flex gap-2">
        {(['personal', 'shared'] as const).map(t => (
          <button key={t} onClick={() => setTab(t)}
            className={`px-4 py-2 rounded-xl text-sm font-medium transition ${
              tab === t
                ? t === 'personal' ? 'bg-blue-600 text-white' : 'bg-emerald-600 text-white'
                : 'bg-slate-100 text-slate-600'}`}>
            {t === 'personal' ? 'Личный отчёт' : 'Общий документ'}
          </button>
        ))}
      </div>
      <div className={`rounded-2xl p-6 ${tab === 'personal' ? 'bg-blue-50' : 'bg-emerald-50'}`}>
        <p className={`text-xs mb-3 font-medium uppercase tracking-wide ${
          tab === 'personal' ? 'text-blue-400' : 'text-emerald-500'}`}>
          {tab === 'personal' ? 'Только для тебя' : 'Для вас обоих'}
        </p>
        <div className="text-slate-700 text-sm leading-relaxed whitespace-pre-wrap">
          {(tab === 'personal' ? personal : shared) ?? 'Загружаем...'}
        </div>
      </div>
    </div>
  )
}
```

- [ ] **Step 8: Create App.tsx with routing**

`src/App.tsx`:
```tsx
import { BrowserRouter, Routes, Route, useParams } from 'react-router-dom'
import { useEffect, useState } from 'react'
import { api } from './api/client'
import CreateSession from './pages/CreateSession'
import CoachingChat from './pages/CoachingChat'
import WaitingRoom from './pages/WaitingRoom'
import Reports from './pages/Reports'

function SessionPage() {
  const { token } = useParams<{ token: string }>()
  return <CoachingChat token={token!} />
}

function WaitingPage() {
  const { token } = useParams<{ token: string }>()
  // Each tab joins SignalR group by its own token — controller broadcasts to token groups
  return <WaitingRoom token={token!} groupId={token!} />
}

function ReportsPage() {
  const { token } = useParams<{ token: string }>()
  return <Reports token={token!} />
}

export default function App() {
  return (
    <BrowserRouter>
      <div className="min-h-screen bg-slate-50">
        <Routes>
          <Route path="/" element={<CreateSession />} />
          <Route path="/session/:token" element={<SessionPage />} />
          <Route path="/session/:token/waiting" element={<WaitingPage />} />
          <Route path="/session/:token/reports" element={<ReportsPage />} />
        </Routes>
      </div>
    </BrowserRouter>
  )
}
```

Note: `WaitingRoom` uses `token` as the SignalR group ID. Update `CoachingController.MarkReady` to also call `_hub.Clients.Group(token.ToString()).SendAsync(...)` in addition to the session group, so the right clients receive the events.

- [ ] **Step 9: Run all tests**

```bash
npx vitest run
```

Expected: All tests PASS.

- [ ] **Step 10: Start dev server and test manually**

```bash
VITE_API_URL=http://localhost:5000 npm run dev
```

Open `http://localhost:5173` → verify Create Session page loads.

- [ ] **Step 11: Final commit**

```bash
git add . && git commit -m "feat: all pages and routing — frontend MVP complete"
```

---

## End-to-End Integration Checklist

- [ ] Start PostgreSQL: `docker run -d -e POSTGRES_PASSWORD=postgres -p 5432:5432 postgres:16`
- [ ] Start `mediator-api`: `cd mediator-api/src/Mediator.Api && dotnet run`
- [ ] Start `mediator-ai`: `cd mediator-ai/src && ANTHROPIC_API_KEY=sk-... uvicorn api:app --port 8000`
- [ ] Start `mediator-web`: `cd mediator-web && VITE_API_URL=http://localhost:5000 npm run dev`
- [ ] Open `http://localhost:5173` → click "Создать сессию" → verify two tokens appear
- [ ] Open Token A URL in Tab 1 → enter name → complete coaching (5-8 exchanges) → click "Готово"
- [ ] Open Token B URL in Tab 2 → enter name → complete coaching → click "Готово"
- [ ] Verify WaitingRoom shows "AI анализирует..." in both tabs
- [ ] Verify both tabs auto-navigate to Reports page
- [ ] Verify personal report in Tab 1 ≠ personal report in Tab 2
- [ ] Verify shared report is identical in both tabs
- [ ] Verify `GET /api/reports/{tokenA}/personal` returns 404 if called with `tokenB`

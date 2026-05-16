# Joint Session — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a synchronous three-party joint chat (Person A + Person B + AI mediator) that opens after both participants have read their personal reports, runs through three phases (opening → moderated dialogue → agreement), and ends with one concrete stored agreement.

**Architecture:** Touches all three services. `mediator-api` gains new DB entities (JointMessage, Agreement), new session statuses, a new JointController, and extended SignalR hub. `mediator-ai` gains a `joint_mediator.py` agent and a new `/joint/message` HTTP endpoint. `mediator-web` gains an onboarding screen, partner link panel, redesigned Reports page, and a new JointChat page.

**Tech Stack:** C# .NET 8 / EF Core 8 / SignalR, Python 3.12 / FastAPI, React / TypeScript / Tailwind

---

## File map

### mediator-api

| File | Change |
|------|--------|
| `mediator-api/src/Mediator.Api/Models/Session.cs` | Rename `Complete` → `ReportsReady`; add `JointSession`, `Agreed` |
| `mediator-api/src/Mediator.Api/Models/JointMessage.cs` | **New** — JointMessage entity |
| `mediator-api/src/Mediator.Api/Models/Agreement.cs` | **New** — Agreement entity |
| `mediator-api/src/Mediator.Api/Data/AppDbContext.cs` | Add `JointMessages`, `Agreements` DbSets + model config |
| `mediator-api/src/Mediator.Api/Migrations/` | **New** — EF migration: rename Complete→ReportsReady in data; add JointMessages, Agreements tables |
| `mediator-api/src/Mediator.Api/Services/ISessionService.cs` | Add 5 joint session methods |
| `mediator-api/src/Mediator.Api/Services/SessionService.cs` | Implement the 5 new methods; fix `SaveReportsAsync` to set `ReportsReady` |
| `mediator-api/src/Mediator.Api/Hubs/SessionHub.cs` | Add `JoinJointRoom`; track connectionId→sessionId for disconnect notifications |
| `mediator-api/src/Mediator.Api/Services/IAiGatewayService.cs` | Add `GetJointMediatorResponseAsync` |
| `mediator-api/src/Mediator.Api/Services/AiGatewayService.cs` | Implement HTTP call to mediator-ai `/joint/message` |
| `mediator-api/src/Mediator.Api/Controllers/JointController.cs` | **New** — `/api/joint/{token}/enter`, `/message`, `/agreement` |
| `mediator-api/src/Mediator.Api/Controllers/ReportsController.cs` | Add `GET /api/reports/{token}/agreement` |
| `mediator-api/src/Mediator.Api/Controllers/CoachingController.cs` | Fix redirect check: `Complete` → `ReportsReady` |
| `mediator-api/tests/Mediator.Api.Tests/SessionServiceTests.cs` | Fix `Complete` reference → `ReportsReady`; add joint session tests |

### mediator-ai

| File | Change |
|------|--------|
| `mediator-ai/src/agents/joint_mediator.py` | **New** — AI mediator agent for joint session |
| `mediator-ai/src/api.py` | Add `POST /joint/message` endpoint |

### mediator-web

| File | Change |
|------|--------|
| `mediator-web/src/pages/CoachingChat.tsx` | Add onboarding screen before name entry; add partner link panel after name entry |
| `mediator-web/src/pages/Reports.tsx` | Show personal report only (remove shared tab); add "enter joint session" button with waiting state |
| `mediator-web/src/pages/WaitingRoom.tsx` | Fix `Complete` → `ReportsReady` status string check |
| `mediator-web/src/pages/JointChat.tsx` | **New** — joint chat UI |
| `mediator-web/src/api/client.ts` | Add joint session API calls |
| `mediator-web/src/App.tsx` | Add `/session/:token/joint` route |

---

### Task 1: Session status enum — rename Complete → ReportsReady, add JointSession and Agreed

The `Complete` status no longer exists. When synthesis finishes, the session becomes `ReportsReady`. The joint session sets it to `JointSession`. When an agreement is saved, it becomes `Agreed`. The status is stored as a string in Postgres, so existing "Complete" rows need a data migration.

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Models/Session.cs`
- Modify: `mediator-api/src/Mediator.Api/Services/SessionService.cs`
- Modify: `mediator-api/src/Mediator.Api/Controllers/CoachingController.cs`
- Modify: `mediator-api/tests/Mediator.Api.Tests/SessionServiceTests.cs`
- Create: EF Core migration (run `dotnet ef migrations add`)

- [ ] **Step 1: Write the failing test**

In `mediator-api/tests/Mediator.Api.Tests/SessionServiceTests.cs`, update the existing `SaveReports_AssignsReportsToCorrectParticipants` test (currently asserts `SessionStatus.Complete`) and add an enum test:

```csharp
[Fact]
public void SessionStatus_HasExpectedValues()
{
    // Rename guard: Complete must not exist; ReportsReady must
    Assert.False(Enum.IsDefined(typeof(SessionStatus), "Complete"));
    Assert.True(Enum.IsDefined(typeof(SessionStatus), "ReportsReady"));
    Assert.True(Enum.IsDefined(typeof(SessionStatus), "JointSession"));
    Assert.True(Enum.IsDefined(typeof(SessionStatus), "Agreed"));
}

// Also change the existing test assertion on line 71:
// Assert.Equal(SessionStatus.Complete, updated.Status);
// →
// Assert.Equal(SessionStatus.ReportsReady, updated.Status);
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd mediator-api
dotnet test --filter "SessionStatus_HasExpectedValues" -v
```

Expected: `FAILED` — `Complete` is defined, `ReportsReady` is not.

- [ ] **Step 3: Update `mediator-api/src/Mediator.Api/Models/Session.cs`**

```csharp
namespace Mediator.Api.Models;

public enum SessionStatus { Waiting, Synthesizing, ReportsReady, JointSession, Agreed, Failed }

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

- [ ] **Step 4: Fix `SaveReportsAsync` in `mediator-api/src/Mediator.Api/Services/SessionService.cs`**

Change line 82 (`session.Status = SessionStatus.Complete;`) to:

```csharp
session.Status = SessionStatus.ReportsReady;
```

- [ ] **Step 5: Fix redirect check in `mediator-api/src/Mediator.Api/Controllers/CoachingController.cs`**

There is no direct reference to `Complete` in CoachingController — the check happens in the frontend. However, verify the build compiles:

```bash
cd mediator-api
dotnet build
```

Expected: `Build succeeded` with 0 errors.

- [ ] **Step 6: Generate the EF migration**

```bash
cd mediator-api
dotnet ef migrations add RenameCompleteToReportsReadyAddJointStatuses \
  --project src/Mediator.Api \
  --startup-project src/Mediator.Api
```

The generated migration file will be at `src/Mediator.Api/Migrations/<timestamp>_RenameCompleteToReportsReadyAddJointStatuses.cs`.

Open it and add the data migration in the `Up` method (before the closing brace):

```csharp
migrationBuilder.Sql(
    "UPDATE \"Sessions\" SET \"Status\" = 'ReportsReady' WHERE \"Status\" = 'Complete'");
```

And in `Down` (to reverse):

```csharp
migrationBuilder.Sql(
    "UPDATE \"Sessions\" SET \"Status\" = 'Complete' WHERE \"Status\" = 'ReportsReady'");
```

- [ ] **Step 7: Update the broken test and run all API tests**

In `SessionServiceTests.cs`, update:
- The `SessionStatus_HasExpectedValues` test (added in Step 1)
- The assertion in `SaveReports_AssignsReportsToCorrectParticipants`: change `SessionStatus.Complete` → `SessionStatus.ReportsReady`

```bash
cd mediator-api
dotnet test -v
```

Expected: all tests pass.

- [ ] **Step 8: Commit**

```bash
git add mediator-api/src/Mediator.Api/Models/Session.cs \
        mediator-api/src/Mediator.Api/Services/SessionService.cs \
        mediator-api/src/Mediator.Api/Migrations/ \
        mediator-api/tests/Mediator.Api.Tests/SessionServiceTests.cs
git commit -m "feat: rename Complete->ReportsReady; add JointSession and Agreed statuses with data migration"
```

---

### Task 2: JointMessage and Agreement entities + AppDbContext

**Files:**
- Create: `mediator-api/src/Mediator.Api/Models/JointMessage.cs`
- Create: `mediator-api/src/Mediator.Api/Models/Agreement.cs`
- Modify: `mediator-api/src/Mediator.Api/Data/AppDbContext.cs`
- Create: EF Core migration

- [ ] **Step 1: Write failing tests**

Add to `mediator-api/tests/Mediator.Api.Tests/SessionServiceTests.cs`:

```csharp
[Fact]
public async Task JointMessages_CanBeSavedAndQueried()
{
    using var db = MakeDb();
    var session = await new SessionService(db).CreateSessionAsync();

    db.JointMessages.Add(new JointMessage
    {
        SessionId = session.Id,
        SenderToken = null,
        Content = "Привет от AI"
    });
    await db.SaveChangesAsync();

    var messages = await db.JointMessages
        .Where(m => m.SessionId == session.Id)
        .ToListAsync();
    Assert.Single(messages);
    Assert.Null(messages[0].SenderToken);
    Assert.Equal("Привет от AI", messages[0].Content);
}

[Fact]
public async Task Agreement_CanBeSavedAndQueried()
{
    using var db = MakeDb();
    var session = await new SessionService(db).CreateSessionAsync();

    db.Agreements.Add(new Agreement
    {
        SessionId = session.Id,
        Text = "Я буду предупреждать заранее",
        AgreementType = "agreed"
    });
    await db.SaveChangesAsync();

    var agreement = await db.Agreements.FirstOrDefaultAsync(a => a.SessionId == session.Id);
    Assert.NotNull(agreement);
    Assert.Equal("agreed", agreement.AgreementType);
}
```

These tests will fail because `JointMessage`, `Agreement`, `db.JointMessages`, and `db.Agreements` don't exist yet.

- [ ] **Step 2: Run to verify failure**

```bash
cd mediator-api
dotnet test --filter "JointMessages_CanBeSavedAndQueried|Agreement_CanBeSavedAndQueried" -v
```

Expected: compilation error — types not found.

- [ ] **Step 3: Create `mediator-api/src/Mediator.Api/Models/JointMessage.cs`**

```csharp
namespace Mediator.Api.Models;

public class JointMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public Guid? SenderToken { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Session Session { get; set; } = null!;
}
```

- [ ] **Step 4: Create `mediator-api/src/Mediator.Api/Models/Agreement.cs`**

```csharp
namespace Mediator.Api.Models;

public class Agreement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public string Text { get; set; } = string.Empty;
    public string AgreementType { get; set; } = "agreed";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Session Session { get; set; } = null!;
}
```

`AgreementType` is either `"agreed"` (mutually accepted) or `"proposed"` (AI draft, not fully accepted).

- [ ] **Step 5: Update `mediator-api/src/Mediator.Api/Data/AppDbContext.cs`**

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
    public DbSet<JointMessage> JointMessages => Set<JointMessage>();
    public DbSet<Agreement> Agreements => Set<Agreement>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Participant>()
            .HasIndex(p => p.Token).IsUnique();

        modelBuilder.Entity<Session>()
            .HasOne(s => s.SharedOutput)
            .WithOne(so => so.Session)
            .HasForeignKey<SharedOutput>(so => so.SessionId);

        modelBuilder.Entity<Session>()
            .Property(s => s.Status)
            .HasConversion<string>();

        modelBuilder.Entity<JointMessage>()
            .HasOne(m => m.Session)
            .WithMany()
            .HasForeignKey(m => m.SessionId);

        modelBuilder.Entity<Agreement>()
            .HasOne(a => a.Session)
            .WithMany()
            .HasForeignKey(a => a.SessionId);
    }
}
```

- [ ] **Step 6: Generate the migration**

```bash
cd mediator-api
dotnet ef migrations add AddJointMessagesAndAgreements \
  --project src/Mediator.Api \
  --startup-project src/Mediator.Api
```

Verify the generated migration file creates the `JointMessages` and `Agreements` tables. No manual edits needed.

- [ ] **Step 7: Run all tests**

```bash
cd mediator-api
dotnet test -v
```

Expected: all tests pass including the two new ones.

- [ ] **Step 8: Commit**

```bash
git add mediator-api/src/Mediator.Api/Models/JointMessage.cs \
        mediator-api/src/Mediator.Api/Models/Agreement.cs \
        mediator-api/src/Mediator.Api/Data/AppDbContext.cs \
        mediator-api/src/Mediator.Api/Migrations/ \
        mediator-api/tests/Mediator.Api.Tests/SessionServiceTests.cs
git commit -m "feat: add JointMessage and Agreement entities with migration"
```

---

### Task 3: Joint session service methods

Add 5 new methods to `ISessionService` and implement them in `SessionService`. These cover: marking a participant as "entered joint session," loading the joint chat history (for reconnection), saving messages, saving the agreement, and retrieving the agreement.

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Services/ISessionService.cs`
- Modify: `mediator-api/src/Mediator.Api/Services/SessionService.cs`
- Modify: `mediator-api/tests/Mediator.Api.Tests/SessionServiceTests.cs`

- [ ] **Step 1: Write failing tests**

Add to `mediator-api/tests/Mediator.Api.Tests/SessionServiceTests.cs`:

```csharp
[Fact]
public async Task EnterJointSession_FirstParticipant_ReturnsFalse()
{
    using var db = MakeDb();
    var sut = new SessionService(db);
    var session = await sut.CreateSessionAsync();
    var token = session.Participants.First().Token;

    var bothIn = await sut.EnterJointSessionAsync(token);

    Assert.False(bothIn);
    var updated = await db.Sessions.FindAsync(session.Id);
    Assert.Equal(SessionStatus.JointSession, updated!.Status);
}

[Fact]
public async Task EnterJointSession_BothParticipants_ReturnsTrue()
{
    using var db = MakeDb();
    var sut = new SessionService(db);
    var session = await sut.CreateSessionAsync();
    var tokens = session.Participants.Select(p => p.Token).ToList();

    await sut.EnterJointSessionAsync(tokens[0]);
    var bothIn = await sut.EnterJointSessionAsync(tokens[1]);

    Assert.True(bothIn);
}

[Fact]
public async Task SaveJointMessage_CanBeRetrievedInOrder()
{
    using var db = MakeDb();
    var sut = new SessionService(db);
    var session = await sut.CreateSessionAsync();

    await sut.SaveJointMessageAsync(session.Id, null, "AI: привет");
    await sut.SaveJointMessageAsync(session.Id, session.Participants.First().Token, "Человек: привет");

    var messages = await sut.GetJointMessagesAsync(session.Id);
    Assert.Equal(2, messages.Count);
    Assert.Null(messages[0].SenderToken);
    Assert.NotNull(messages[1].SenderToken);
}

[Fact]
public async Task SaveAgreement_CanBeRetrieved()
{
    using var db = MakeDb();
    var sut = new SessionService(db);
    var session = await sut.CreateSessionAsync();

    await sut.SaveAgreementAsync(session.Id, "Я буду предупреждать заранее", "agreed");

    var agreement = await sut.GetAgreementAsync(session.Id);
    Assert.NotNull(agreement);
    Assert.Equal("Я буду предупреждать заранее", agreement!.Text);
    Assert.Equal("agreed", agreement.AgreementType);
    var updated = await db.Sessions.FindAsync(session.Id);
    Assert.Equal(SessionStatus.Agreed, updated!.Status);
}
```

- [ ] **Step 2: Run to verify failure**

```bash
cd mediator-api
dotnet test --filter "EnterJointSession|SaveJointMessage|SaveAgreement" -v
```

Expected: compilation error — methods don't exist yet.

- [ ] **Step 3: Update `mediator-api/src/Mediator.Api/Services/ISessionService.cs`**

```csharp
using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface ISessionService
{
    Task<Session> CreateSessionAsync();
    Task<Participant?> GetParticipantByTokenAsync(Guid token);
    Task<bool> SetDisplayNameAsync(Guid token, string name);
    Task SaveCoachingDialogAsync(Guid token, string encryptedDialog);
    Task<bool> SetReadyAsync(Guid token);
    Task<Session> GetSessionWithParticipantsAsync(Guid sessionId);
    Task SaveReportsAsync(Guid sessionId, Guid tokenA, string encReportA, Guid tokenB, string encReportB,
        string encShared, string commonThemesJson);
    Task<SharedOutput?> GetSharedOutputAsync(Guid sessionId);
    Task MarkFailedAsync(Guid sessionId);

    // Joint session
    Task<bool> EnterJointSessionAsync(Guid token);
    Task SaveJointMessageAsync(Guid sessionId, Guid? senderToken, string content);
    Task<List<JointMessage>> GetJointMessagesAsync(Guid sessionId);
    Task SaveAgreementAsync(Guid sessionId, string text, string type);
    Task<Agreement?> GetAgreementAsync(Guid sessionId);
}
```

- [ ] **Step 4: Implement joint session methods in `mediator-api/src/Mediator.Api/Services/SessionService.cs`**

Add these methods at the end of the class (before the closing `}`):

```csharp
public async Task<bool> EnterJointSessionAsync(Guid token)
{
    var p = await _db.Participants.FirstAsync(p => p.Token == token);
    p.IsInJointSession = true;
    await _db.SaveChangesAsync();

    var bothIn = await _db.Participants
        .Where(x => x.SessionId == p.SessionId)
        .AllAsync(x => x.IsInJointSession);

    // Move to JointSession status on first entry (idempotent via WHERE clause)
    await _db.Sessions
        .Where(s => s.Id == p.SessionId && s.Status == SessionStatus.ReportsReady)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SessionStatus.JointSession));

    return bothIn;
}

public async Task SaveJointMessageAsync(Guid sessionId, Guid? senderToken, string content)
{
    _db.JointMessages.Add(new JointMessage
    {
        SessionId = sessionId,
        SenderToken = senderToken,
        Content = content
    });
    await _db.SaveChangesAsync();
}

public Task<List<JointMessage>> GetJointMessagesAsync(Guid sessionId) =>
    _db.JointMessages
        .Where(m => m.SessionId == sessionId)
        .OrderBy(m => m.CreatedAt)
        .ToListAsync();

public async Task SaveAgreementAsync(Guid sessionId, string text, string type)
{
    _db.Agreements.Add(new Agreement
    {
        SessionId = sessionId,
        Text = text,
        AgreementType = type
    });
    await _db.Sessions
        .Where(s => s.Id == sessionId)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SessionStatus.Agreed));
    await _db.SaveChangesAsync();
}

public Task<Agreement?> GetAgreementAsync(Guid sessionId) =>
    _db.Agreements.FirstOrDefaultAsync(a => a.SessionId == sessionId);
```

- [ ] **Step 5: Add `IsInJointSession` property to `Participant.cs`**

Add one line to `mediator-api/src/Mediator.Api/Models/Participant.cs`:

```csharp
public bool IsInJointSession { get; set; } = false;
```

The full file becomes:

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
    public bool IsInJointSession { get; set; } = false;
    public Session Session { get; set; } = null!;
}
```

- [ ] **Step 6: Generate migration for `IsInJointSession` column**

```bash
cd mediator-api
dotnet ef migrations add AddParticipantIsInJointSession \
  --project src/Mediator.Api \
  --startup-project src/Mediator.Api
```

- [ ] **Step 7: Run all tests**

```bash
cd mediator-api
dotnet test -v
```

Expected: all tests pass.

- [ ] **Step 8: Commit**

```bash
git add mediator-api/src/Mediator.Api/Services/ISessionService.cs \
        mediator-api/src/Mediator.Api/Services/SessionService.cs \
        mediator-api/src/Mediator.Api/Models/Participant.cs \
        mediator-api/src/Mediator.Api/Migrations/ \
        mediator-api/tests/Mediator.Api.Tests/SessionServiceTests.cs
git commit -m "feat: joint session service methods — enter, messages, agreement"
```

---

### Task 4: JointController — new API endpoints

Three endpoints: enter the joint session, send a message, save the agreement. Plus a GET endpoint for the agreement on the Reports page.

**Files:**
- Create: `mediator-api/src/Mediator.Api/Controllers/JointController.cs`
- Modify: `mediator-api/src/Mediator.Api/Controllers/ReportsController.cs`

- [ ] **Step 1: Create `mediator-api/src/Mediator.Api/Controllers/JointController.cs`**

This file also handles calling the AI mediator and broadcasting via SignalR. No separate test for the controller here — it integrates service + hub + AI gateway, which are each tested separately.

```csharp
using System.Text.Json;
using Mediator.Api.Hubs;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/joint")]
public class JointController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly IAiGatewayService _ai;
    private readonly IEncryptionService _enc;
    private readonly IHubContext<SessionHub> _hub;

    public JointController(ISessionService sessions, IAiGatewayService ai,
        IEncryptionService enc, IHubContext<SessionHub> hub)
    {
        _sessions = sessions; _ai = ai; _enc = enc; _hub = hub;
    }

    // POST /api/joint/{token}/enter
    // Marks participant as present. Returns sessionId, full message history, and bothReady flag.
    // When both participants have called /enter, fires JointSessionReady via SignalR.
    [HttpPost("{token}/enter")]
    public async Task<IActionResult> Enter(Guid token)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        var bothIn = await _sessions.EnterJointSessionAsync(token);
        var messages = await _sessions.GetJointMessagesAsync(p.SessionId);

        if (bothIn)
        {
            await _hub.Clients.Group(p.SessionId.ToString())
                .SendAsync("JointSessionReady");
        }

        return Ok(new
        {
            sessionId = p.SessionId,
            bothReady = bothIn,
            messages = messages.Select(m => new
            {
                id = m.Id,
                senderToken = m.SenderToken,
                content = m.Content,
                createdAt = m.CreatedAt
            })
        });
    }

    // POST /api/joint/{token}/message
    // Saves participant message, broadcasts it, then calls AI mediator.
    // If AI produces a response, saves and broadcasts it too.
    [HttpPost("{token}/message")]
    public async Task<IActionResult> SendMessage(Guid token, [FromBody] JointMessageRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        await _sessions.SaveJointMessageAsync(p.SessionId, token, req.Content);
        await _hub.Clients.Group(p.SessionId.ToString())
            .SendAsync("JointMessage", new
            {
                senderToken = token,
                content = req.Content,
                createdAt = DateTime.UtcNow
            });

        // Decrypt coaching dialogs for AI context
        var session = await _sessions.GetSessionWithParticipantsAsync(p.SessionId);
        var parts = session.Participants.OrderBy(x => x.Token).ToList();
        var dialogA = parts[0].CoachingDialogEncrypted is not null
            ? JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(parts[0].CoachingDialogEncrypted))!
            : new List<object>();
        var dialogB = parts[1].CoachingDialogEncrypted is not null
            ? JsonSerializer.Deserialize<List<object>>(_enc.Decrypt(parts[1].CoachingDialogEncrypted))!
            : new List<object>();

        var sharedOutput = await _sessions.GetSharedOutputAsync(p.SessionId);
        var sharedReport = sharedOutput is not null ? _enc.Decrypt(sharedOutput.SharedReportEncrypted) : "";

        var jointHistory = await _sessions.GetJointMessagesAsync(p.SessionId);

        var aiResponse = await _ai.GetJointMediatorResponseAsync(
            dialogA, dialogB, sharedReport,
            jointHistory.Select(m => new { role = m.SenderToken is null ? "mediator" : "participant", content = m.Content }).ToList<object>());

        if (!string.IsNullOrEmpty(aiResponse))
        {
            await _sessions.SaveJointMessageAsync(p.SessionId, null, aiResponse);
            await _hub.Clients.Group(p.SessionId.ToString())
                .SendAsync("JointMessage", new
                {
                    senderToken = (Guid?)null,
                    content = aiResponse,
                    createdAt = DateTime.UtcNow
                });
        }

        return NoContent();
    }

    // POST /api/joint/{token}/agreement
    // Saves the final agreement and moves the session to Agreed status.
    [HttpPost("{token}/agreement")]
    public async Task<IActionResult> SaveAgreement(Guid token, [FromBody] AgreementRequest req)
    {
        var p = await _sessions.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();

        await _sessions.SaveAgreementAsync(p.SessionId, req.Text, req.AgreementType);
        await _hub.Clients.Group(p.SessionId.ToString())
            .SendAsync("AgreementReached", new { text = req.Text, agreementType = req.AgreementType });

        return NoContent();
    }
}

public record JointMessageRequest(string Content);
public record AgreementRequest(string Text, string AgreementType);
```

- [ ] **Step 2: Add agreement GET to `mediator-api/src/Mediator.Api/Controllers/ReportsController.cs`**

Add this action at the end of the class:

```csharp
[HttpGet("{token}/agreement")]
public async Task<IActionResult> GetAgreement(Guid token)
{
    var p = await _sessions.GetParticipantByTokenAsync(token);
    if (p is null) return NotFound();
    var agreement = await _sessions.GetAgreementAsync(p.SessionId);
    if (agreement is null) return NotFound();
    return Ok(new { text = agreement.Text, agreementType = agreement.AgreementType, createdAt = agreement.CreatedAt });
}
```

- [ ] **Step 3: Verify build**

```bash
cd mediator-api
dotnet build
```

Expected: `Build succeeded` with 0 errors.

- [ ] **Step 4: Commit**

```bash
git add mediator-api/src/Mediator.Api/Controllers/JointController.cs \
        mediator-api/src/Mediator.Api/Controllers/ReportsController.cs
git commit -m "feat: JointController — enter, message, agreement endpoints"
```

---

### Task 5: AI gateway extension + SessionHub — joint mediator call and JoinJointRoom

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Services/IAiGatewayService.cs`
- Modify: `mediator-api/src/Mediator.Api/Services/AiGatewayService.cs`
- Modify: `mediator-api/src/Mediator.Api/Hubs/SessionHub.cs`

- [ ] **Step 1: Add the method signature to `mediator-api/src/Mediator.Api/Services/IAiGatewayService.cs`**

```csharp
namespace Mediator.Api.Services;

public interface IAiGatewayService
{
    Task<CoachResponse> GetCoachResponseAsync(string displayName, List<object> dialog);
    Task<SynthesisResult> SynthesizeAsync(List<object> dialogA, List<object> dialogB);
    Task<string> GetJointMediatorResponseAsync(
        List<object> dialogA, List<object> dialogB,
        string sharedReport, List<object> jointHistory);
}
```

- [ ] **Step 2: Implement in `mediator-api/src/Mediator.Api/Services/AiGatewayService.cs`**

Add the method to `AiGatewayService`:

```csharp
public async Task<string> GetJointMediatorResponseAsync(
    List<object> dialogA, List<object> dialogB,
    string sharedReport, List<object> jointHistory)
{
    var body = JsonSerializer.Serialize(new
    {
        dialog_a = dialogA,
        dialog_b = dialogB,
        shared_report = sharedReport,
        joint_history = jointHistory
    });
    var res = await _http.PostAsync($"{_baseUrl}/joint/message",
        new StringContent(body, Encoding.UTF8, "application/json"));
    if (!res.IsSuccessStatusCode) return "";
    var result = JsonSerializer.Deserialize<JointMediatorResult>(
        await res.Content.ReadAsStringAsync(), _opts);
    return result?.Response ?? "";
}
```

Also add to `AiGatewayService.cs` (at the bottom, outside the class):

```csharp
public record JointMediatorResult(string? Response);
```

(The existing `CoachResponse` and `SynthesisResult` records are already defined elsewhere — check `AiGatewayService.cs` or nearby files for where records live. If they're in the same file, add `JointMediatorResult` alongside them.)

- [ ] **Step 3: Update `mediator-api/src/Mediator.Api/Hubs/SessionHub.cs`**

The hub needs to support joint room group membership and disconnect notifications:

```csharp
using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Hubs;

public class SessionHub : Hub
{
    private static readonly ConcurrentDictionary<string, string> _connectionJointRoom = new();

    public Task JoinSession(string groupId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, groupId);

    public async Task JoinJointRoom(string sessionGroupId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, sessionGroupId);
        _connectionJointRoom[Context.ConnectionId] = sessionGroupId;
        // Notify others in the room that a participant reconnected (idempotent for first join)
        await Clients.OthersInGroup(sessionGroupId).SendAsync("ParticipantReconnected");
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (_connectionJointRoom.TryRemove(Context.ConnectionId, out var sessionGroupId))
        {
            await Clients.Group(sessionGroupId).SendAsync("ParticipantDisconnected");
        }
        await base.OnDisconnectedAsync(exception);
    }
}
```

- [ ] **Step 4: Verify build**

```bash
cd mediator-api
dotnet build
```

Expected: `Build succeeded`.

- [ ] **Step 5: Run all tests**

```bash
cd mediator-api
dotnet test -v
```

Expected: all tests pass.

- [ ] **Step 6: Commit**

```bash
git add mediator-api/src/Mediator.Api/Services/IAiGatewayService.cs \
        mediator-api/src/Mediator.Api/Services/AiGatewayService.cs \
        mediator-api/src/Mediator.Api/Hubs/SessionHub.cs
git commit -m "feat: AI gateway joint mediator call; SessionHub JoinJointRoom and disconnect handling"
```

---

### Task 6: joint_mediator.py agent + api.py endpoint

New Python agent that receives both coaching dialogs, the shared report, and the live joint chat history. Returns either a message or null (stay silent). The agent's prompt encodes the three-phase structure from the spec.

**Files:**
- Create: `mediator-ai/src/agents/joint_mediator.py`
- Modify: `mediator-ai/src/api.py`

- [ ] **Step 1: Write failing tests**

Create `mediator-ai/tests/test_joint_mediator.py`:

```python
import pytest
from unittest.mock import AsyncMock, MagicMock, patch
from agents.joint_mediator import get_joint_mediator_response

DIALOG_A = [{"role": "user", "content": "Мне было больно"}, {"role": "assistant", "content": "COACHING_COMPLETE {}"}]
DIALOG_B = [{"role": "user", "content": "Я не хотел обидеть"}, {"role": "assistant", "content": "COACHING_COMPLETE {}"}]
SHARED = "Раздел 1 — Что важно для вас обоих\nВы оба хотите уважения."


def _mock(content: str | None) -> MagicMock:
    resp = MagicMock()
    resp.choices = [MagicMock(message=MagicMock(content=content, reasoning_content=None))]
    client = MagicMock()
    client.chat.completions.create = AsyncMock(return_value=resp)
    return client


@pytest.mark.asyncio
async def test_returns_response_when_llm_provides_one():
    with patch("agents.joint_mediator.get_client", return_value=_mock("Давайте начнём")):
        result = await get_joint_mediator_response(DIALOG_A, DIALOG_B, SHARED, [])
    assert result == "Давайте начнём"


@pytest.mark.asyncio
async def test_returns_none_when_llm_says_silent():
    with patch("agents.joint_mediator.get_client", return_value=_mock("SILENT")):
        result = await get_joint_mediator_response(DIALOG_A, DIALOG_B, SHARED, [])
    assert result is None


@pytest.mark.asyncio
async def test_returns_none_on_empty_response():
    with patch("agents.joint_mediator.get_client", return_value=_mock(None)):
        result = await get_joint_mediator_response(DIALOG_A, DIALOG_B, SHARED, [])
    assert result is None


@pytest.mark.asyncio
async def test_joint_history_passed_to_llm():
    captured = []

    async def capture(**kwargs):
        captured.append(kwargs["messages"])
        resp = MagicMock()
        resp.choices = [MagicMock(message=MagicMock(content="SILENT", reasoning_content=None))]
        return resp

    client = MagicMock()
    client.chat.completions.create = capture
    history = [{"role": "participant", "content": "Я слышу тебя"}]
    with patch("agents.joint_mediator.get_client", return_value=client):
        await get_joint_mediator_response(DIALOG_A, DIALOG_B, SHARED, history)

    user_msg = next(m["content"] for m in captured[0] if m["role"] == "user")
    assert "Я слышу тебя" in user_msg
```

- [ ] **Step 2: Run to verify failure**

```bash
cd mediator-ai
python -m pytest tests/test_joint_mediator.py -v
```

Expected: `ModuleNotFoundError` — `agents.joint_mediator` doesn't exist yet.

- [ ] **Step 3: Create `mediator-ai/src/agents/joint_mediator.py`**

```python
import asyncio
from llm import get_client, MODEL, TEMPERATURE

SYSTEM = """Ты — AI-модератор совместной сессии. Ты прочитал(а) оба приватных разговора с коучем и общий документ, но никогда не цитируешь их напрямую — ты используешь это знание, чтобы направлять беседу.

Твоя задача — модерировать живой разговор между двумя людьми. Ты получаешь историю совместного чата и решаешь: ответить или промолчать.

Три фазы:

**Фаза 1 — Открытие (первые 2–4 сообщения от тебя)**
Открой сессию: зачитай 2–3 ключевых пункта из общего документа и главное различие. Затем попроси каждого по очереди сказать одну вещь, которую они больше всего хотят, чтобы партнёр понял. После каждого высказывания кратко отразитизь: «Я слышу, что для тебя важно...»

**Фаза 2 — Свободный диалог с модерацией**
Оба могут писать свободно. Ты вмешиваешься ТОЛЬКО когда:
- Кто-то обвиняет вместо выражения чувств («ты всегда...», «ты никогда...») → скажи: «Попробуй сформулировать это как то, что ты чувствуешь, а не то, что он/она делает.»
- Разговор идёт по кругу (одна точка повторяется 3+ раза) → скажи: «Вы оба возвращаетесь к этому моменту. Похоже, за ним стоит что-то важное — что именно?»
- Происходит момент настоящего понимания или связи → скажи: «Это важный момент. Вы оба только что сказали очень похожую вещь.»
- Диалог продуктивен и движется вперёд — ПРОМОЛЧИ.

**Фаза 3 — Договорённость**
Когда диалог достиг естественной паузы или оба выразили свои главные точки, переходи к закрытию (без объявления фазы):
«Вы хорошо поговорили. Давайте попробуем завершить одной конкретной договорённостью — одна вещь, которую каждый из вас готов сделать по-другому. Что это могло бы быть?»
Помоги уточнить язык: расплывчато → конкретно. Если после двух попыток не могут договориться, предложи черновик:
«Вы пока не нашли общую формулировку — это нормально. Вот что я услышал от вас обоих. Вы не обязаны с этим соглашаться, но можете взять как отправную точку: [черновик]»

ПРАВИЛО МОЛЧАНИЯ: Если диалог идёт хорошо и твоё вмешательство не нужно, ответь ТОЛЬКО словом: SILENT
Не принимай ничью сторону. Не суди. Не соглашайся ни с чьей позицией.
Пиши на русском."""


async def get_joint_mediator_response(
    dialog_a: list[dict],
    dialog_b: list[dict],
    shared_report: str,
    joint_history: list[dict],
) -> str | None:
    client = get_client()

    history_text = "\n".join(
        f"{'Модератор' if m.get('role') == 'mediator' else 'Участник'}: {m.get('content', '')}"
        for m in joint_history
    )
    user_content = (
        f"Общий документ:\n{shared_report}\n\n"
        f"История совместного чата:\n{history_text or '(чат только начался)'}"
    )

    try:
        response = await asyncio.wait_for(
            client.chat.completions.create(
                model=MODEL, max_tokens=600, temperature=TEMPERATURE,
                messages=[
                    {"role": "system", "content": SYSTEM},
                    {"role": "user", "content": user_content},
                ]
            ), timeout=90)
        if not response.choices:
            return None
        text = response.choices[0].message.content or ""
        if not text or text.strip() == "SILENT":
            return None
        return text.strip()
    except asyncio.TimeoutError:
        return None
```

- [ ] **Step 4: Add `/joint/message` endpoint to `mediator-ai/src/api.py`**

Add to `api.py` (after the existing imports and before/after other endpoints):

```python
from agents.joint_mediator import get_joint_mediator_response


class JointMessageRequest(BaseModel):
    dialog_a: list[dict]
    dialog_b: list[dict]
    shared_report: str
    joint_history: list[dict]


@app.post("/joint/message")
async def joint_message(req: JointMessageRequest):
    response = await get_joint_mediator_response(
        req.dialog_a, req.dialog_b, req.shared_report, req.joint_history
    )
    return {"response": response}
```

- [ ] **Step 5: Run all mediator-ai tests**

```bash
cd mediator-ai
python -m pytest -v
```

Expected: all tests pass, including the 4 new joint mediator tests.

- [ ] **Step 6: Commit**

```bash
git add mediator-ai/src/agents/joint_mediator.py \
        mediator-ai/src/api.py \
        mediator-ai/tests/test_joint_mediator.py
git commit -m "feat: joint_mediator agent and /joint/message endpoint"
```

---

### Task 7: CoachingChat.tsx — onboarding screen + partner link panel

Two UX additions: an onboarding screen before name entry (4 lines + button), and a persistent partner link panel during coaching (uses tokenB stored in sessionStorage by CreateSession).

**Files:**
- Modify: `mediator-web/src/pages/CoachingChat.tsx`

Context: `CreateSession.tsx` calls `POST /api/sessions` and receives `{ tokenA, tokenB }`. Before navigating to `/session/{tokenA}`, it must store tokenB in sessionStorage. Then `CoachingChat.tsx` reads it.

- [ ] **Step 1: Update `mediator-web/src/pages/CreateSession.tsx`** — store tokenB in sessionStorage

In `CreateSession.tsx`, the `create()` function calls `api.createSession()` and then does `setTokens(...)`. Add the sessionStorage store immediately after the successful API call, on the line before `setTokens`:

```typescript
// In the create() function, after: const r = await api.createSession()
// Add this line before setTokens:
sessionStorage.setItem(`partnerToken_${r.tokenA}`, r.tokenB)
setTokens({ tokenA: r.tokenA, tokenB: r.tokenB })
```

The creator navigates to `/session/{tokenA}` by clicking their own link (shown in the UI). When CoachingChat loads with that token, it reads `sessionStorage.getItem(`partnerToken_${token}`)` and shows the partner link panel only to the creator (partner B has no entry in sessionStorage).

- [ ] **Step 2: Update `mediator-web/src/pages/CoachingChat.tsx`**

Replace the entire file with:

```tsx
import { useState, useRef, useEffect } from 'react'
import { api } from '../api/client'

type Msg = { role: 'user' | 'assistant'; content: string }

function PartnerLinkPanel({ partnerToken }: { partnerToken: string }) {
  const [copied, setCopied] = useState(false)
  const url = `${window.location.origin}/session/${partnerToken}`

  const copy = () => {
    navigator.clipboard.writeText(url)
    setCopied(true)
    setTimeout(() => setCopied(false), 2000)
  }

  return (
    <div className="px-4 py-2 bg-slate-50 border-b border-slate-100 flex items-center gap-3 text-xs text-slate-500">
      <span className="shrink-0 font-medium text-slate-600">Ссылка для партнёра:</span>
      <span className="flex-1 truncate text-slate-400 font-mono">{url}</span>
      <button onClick={copy}
        className={`shrink-0 px-3 py-1 rounded-lg font-medium transition-all ${
          copied ? 'bg-green-100 text-green-700' : 'bg-white border border-slate-200 text-slate-500 hover:bg-slate-50'
        }`}>
        {copied ? '✓ Скопировано' : 'Скопировать'}
      </button>
    </div>
  )
}

export default function CoachingChat({ token }: { token: string }) {
  const [onboardingDone, setOnboardingDone] = useState(false)
  const [name, setName] = useState('')
  const [nameSet, setNameSet] = useState(false)
  const [msgs, setMsgs] = useState<Msg[]>([])
  const [input, setInput] = useState('')
  const [loading, setLoading] = useState(false)
  const [done, setDone] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [readyLoading, setReadyLoading] = useState(false)
  const partnerToken = sessionStorage.getItem(`partnerToken_${token}`) ?? null
  const bottom = useRef<HTMLDivElement>(null)
  const textareaRef = useRef<HTMLTextAreaElement>(null)

  useEffect(() => {
    api.getSession(token).then(s => {
      if (s.sessionStatus === 'ReportsReady' || s.sessionStatus === 'JointSession' || s.sessionStatus === 'Agreed') {
        window.location.href = `/session/${token}/reports`
      } else if (s.isReady) {
        window.location.href = `/session/${token}/waiting`
      }
    }).catch(() => {})
  }, [token])

  useEffect(() => { bottom.current?.scrollIntoView({ behavior: 'smooth' }) }, [msgs])

  const autoResize = () => {
    const el = textareaRef.current
    if (!el) return
    el.style.height = 'auto'
    el.style.height = Math.min(el.scrollHeight, 160) + 'px'
  }

  const submitName = async () => {
    if (!name.trim()) return
    setError(null)
    try {
      await api.setName(token, name.trim())
      setNameSet(true)
      setLoading(true)
      const r = await api.sendCoachMessage(token, [])
      setMsgs([{ role: 'assistant', content: r.message }])
    } catch {
      setError('Не удалось подключиться. Попробуйте ещё раз.')
    } finally {
      setLoading(false)
    }
  }

  const send = async () => {
    if (!input.trim() || loading) return
    const updated: Msg[] = [...msgs, { role: 'user', content: input }]
    setMsgs(updated)
    setInput('')
    if (textareaRef.current) textareaRef.current.style.height = 'auto'
    setLoading(true)
    setError(null)
    try {
      const r = await api.sendCoachMessage(token, updated)
      setMsgs([...updated, { role: 'assistant', content: r.message }])
      if (r.isComplete) setDone(true)
    } catch {
      setError('Ошибка отправки. Попробуйте ещё раз.')
      setMsgs(msgs)
    } finally {
      setLoading(false)
    }
  }

  const markReady = async () => {
    setReadyLoading(true)
    try {
      await api.markReady(token, msgs)
      window.location.href = `/session/${token}/waiting`
    } catch {
      setError('Не удалось отправить. Попробуйте ещё раз.')
      setReadyLoading(false)
    }
  }

  // Screen 0: Onboarding
  if (!onboardingDone) return (
    <div className="max-w-md mx-auto mt-20 p-8 bg-white rounded-2xl shadow space-y-6">
      <h2 className="text-xl font-semibold text-slate-800">Как работает эта сессия</h2>
      <div className="space-y-3 text-slate-600 text-sm leading-relaxed">
        <p>Это приватное пространство для разбора конфликта.</p>
        <p>AI поговорит с каждым из вас отдельно, затем вы встретитесь в совместной сессии с AI-модератором.</p>
        <p>Твой разговор останется приватным — партнёр не увидит, что ты написал(а).</p>
        <p>Займёт около 15–20 минут.</p>
      </div>
      <button onClick={() => setOnboardingDone(true)}
        className="w-full bg-blue-600 text-white py-3 rounded-xl font-medium">
        Начать
      </button>
    </div>
  )

  // Screen 1: Name entry
  if (!nameSet) return (
    <div className="max-w-md mx-auto mt-20 p-8 bg-white rounded-2xl shadow space-y-4">
      <h2 className="text-xl font-semibold text-slate-800">Как тебя зовут?</h2>
      <p className="text-slate-500 text-sm">Это имя увидит только AI — партнёру оно не передаётся</p>
      <input value={name} onChange={e => setName(e.target.value)}
        onKeyDown={e => e.key === 'Enter' && submitName()}
        className="w-full border border-slate-200 rounded-xl px-4 py-3 focus:outline-none focus:ring-2 focus:ring-blue-300"
        placeholder="Твоё имя" autoFocus />
      {error && <p className="text-red-500 text-sm">{error}</p>}
      <button onClick={submitName} disabled={loading}
        className="w-full bg-blue-600 text-white py-3 rounded-xl font-medium disabled:opacity-50">
        {loading ? 'Подключаемся...' : 'Далее'}
      </button>
    </div>
  )

  // Screen 2: Chat
  return (
    <div className="max-w-2xl mx-auto flex flex-col" style={{ height: '100dvh' }}>
      <div className="px-4 py-3 bg-white border-b border-slate-100 flex items-center gap-3">
        <div className="w-2 h-2 rounded-full bg-green-400" />
        <span className="text-sm text-slate-500">AI коуч слушает тебя</span>
      </div>

      {partnerToken && <PartnerLinkPanel partnerToken={partnerToken} />}

      <div className="flex-1 overflow-y-auto p-4 space-y-4">
        {msgs.map((m, i) => (
          <div key={i} className={`flex ${m.role === 'user' ? 'justify-end' : 'justify-start'}`}>
            <div className={`max-w-[75%] px-4 py-3 rounded-2xl text-sm leading-relaxed whitespace-pre-wrap ${
              m.role === 'user'
                ? 'bg-blue-600 text-white rounded-br-sm'
                : 'bg-white border border-slate-200 text-slate-800 rounded-bl-sm shadow-sm'
            }`}>
              {m.content}
            </div>
          </div>
        ))}
        {loading && (
          <div className="flex justify-start">
            <div className="bg-white border border-slate-200 rounded-2xl rounded-bl-sm px-4 py-3 shadow-sm">
              <span className="flex gap-1">
                <span className="w-2 h-2 rounded-full bg-slate-300 animate-bounce" style={{ animationDelay: '0ms' }} />
                <span className="w-2 h-2 rounded-full bg-slate-300 animate-bounce" style={{ animationDelay: '150ms' }} />
                <span className="w-2 h-2 rounded-full bg-slate-300 animate-bounce" style={{ animationDelay: '300ms' }} />
              </span>
            </div>
          </div>
        )}
        <div ref={bottom} />
      </div>

      {done ? (
        <div className="p-4 bg-green-50 border-t border-green-100 text-center space-y-2">
          <p className="text-green-700 text-sm font-medium">Разговор завершён ✓</p>
          <p className="text-green-600 text-xs">Нажми кнопку когда будешь готов(а) ждать партнёра</p>
          <button onClick={markReady} disabled={readyLoading}
            className="w-full bg-green-600 text-white py-3 rounded-xl text-sm font-medium disabled:opacity-50">
            {readyLoading ? 'Отправляем...' : 'Готово — жду партнёра'}
          </button>
        </div>
      ) : (
        <div className="p-3 border-t border-slate-100 bg-white">
          {error && <p className="text-red-500 text-xs mb-2 px-1">{error}</p>}
          <div className="flex gap-2 items-end">
            <textarea
              ref={textareaRef}
              value={input}
              onChange={e => { setInput(e.target.value); autoResize() }}
              onKeyDown={e => {
                if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send() }
              }}
              rows={1}
              className="flex-1 border border-slate-200 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-300 resize-none leading-relaxed"
              placeholder="Напиши... (Enter — отправить, Shift+Enter — новая строка)"
              disabled={loading}
            />
            <button onClick={send} disabled={loading || !input.trim()}
              className="bg-blue-600 text-white px-4 py-3 rounded-xl text-sm disabled:opacity-40 shrink-0 font-medium">
              →
            </button>
          </div>
        </div>
      )}
    </div>
  )
}
```

- [ ] **Step 3: Find and update the navigation in `mediator-web/src/pages/CreateSession.tsx`**

Read `CreateSession.tsx` and find where `api.createSession()` is called and where navigation to the session URL happens. Add `sessionStorage.setItem` before the navigation:

```typescript
const session = await api.createSession()
sessionStorage.setItem(`partnerToken_${session.tokenA}`, session.tokenB)
window.location.href = `/session/${session.tokenA}`
```

- [ ] **Step 4: Fix WaitingRoom.tsx** — update `Complete` status string check

In `mediator-web/src/pages/WaitingRoom.tsx`, line 11:

```typescript
// Before:
if (s.sessionStatus === 'Complete') {

// After:
if (s.sessionStatus === 'ReportsReady' || s.sessionStatus === 'JointSession' || s.sessionStatus === 'Agreed') {
```

- [ ] **Step 5: Verify TypeScript compiles**

```bash
cd mediator-web
npm run build 2>&1 | tail -20
```

Expected: build succeeds with no type errors.

- [ ] **Step 6: Commit**

```bash
git add mediator-web/src/pages/CoachingChat.tsx \
        mediator-web/src/pages/WaitingRoom.tsx \
        mediator-web/src/pages/CreateSession.tsx
git commit -m "feat: onboarding screen and partner link panel in CoachingChat; fix status checks"
```

---

### Task 8: Reports.tsx — personal report only + enter joint session button

Remove the shared report tab (shown only in joint session now). Add a button to enter the joint session with a waiting state showing which participant is ready.

**Files:**
- Modify: `mediator-web/src/pages/Reports.tsx`
- Modify: `mediator-web/src/api/client.ts`

- [ ] **Step 1: Add joint session API calls to `mediator-web/src/api/client.ts`**

```typescript
const BASE = import.meta.env.VITE_API_URL ?? 'http://localhost:5000'

async function req<T>(path: string, opts?: RequestInit): Promise<T> {
  const res = await fetch(`${BASE}${path}`, {
    headers: { 'Content-Type': 'application/json' }, ...opts,
  })
  if (!res.ok) throw new Error(`${res.status} ${path}`)
  if (res.status === 204) return undefined as T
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

  // Joint session
  enterJointSession: (token: string) =>
    req<{ sessionId: string; bothReady: boolean; messages: JointMsg[] }>(`/api/joint/${token}/enter`,
      { method: 'POST' }),
  sendJointMessage: (token: string, content: string) =>
    req(`/api/joint/${token}/message`, { method: 'POST', body: JSON.stringify({ content }) }),
  saveAgreement: (token: string, text: string, agreementType: string) =>
    req(`/api/joint/${token}/agreement`, { method: 'POST', body: JSON.stringify({ text, agreementType }) }),
  getAgreement: (token: string) =>
    req<{ text: string; agreementType: string; createdAt: string }>(`/api/reports/${token}/agreement`),
}

export interface JointMsg {
  id: string
  senderToken: string | null
  content: string
  createdAt: string
}
```

- [ ] **Step 2: Rewrite `mediator-web/src/pages/Reports.tsx`**

```tsx
import { useState, useEffect } from 'react'
import { api } from '../api/client'

export default function Reports({ token }: { token: string }) {
  const [personal, setPersonal] = useState<string | null>(null)
  const [personalError, setPersonalError] = useState(false)
  const [iAmReady, setIAmReady] = useState(false)
  const [partnerReady, setPartnerReady] = useState(false)
  const [enterLoading, setEnterLoading] = useState(false)

  useEffect(() => {
    api.getPersonalReport(token)
      .then(r => setPersonal(r.report))
      .catch(() => setPersonalError(true))
  }, [token])

  const enterJoint = async () => {
    setEnterLoading(true)
    try {
      const result = await api.enterJointSession(token)
      setIAmReady(true)
      if (result.bothReady) {
        window.location.href = `/session/${token}/joint`
      }
    } catch {
      // stay on page, button remains active
    } finally {
      setEnterLoading(false)
    }
  }

  return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-blue-50">
      <div className="max-w-2xl mx-auto p-4 space-y-4">
        <div className="pt-6 pb-2">
          <h1 className="text-2xl font-bold text-slate-800">Твой личный отчёт</h1>
          <p className="text-slate-500 text-sm mt-1">Только для тебя — партнёр этого не видит</p>
        </div>

        <div className="rounded-3xl p-6 space-y-4 bg-blue-50">
          <div className="rounded-2xl p-5 bg-white/70">
            {personalError ? (
              <p className="text-red-500 text-sm">Не удалось загрузить отчёт. Попробуйте обновить страницу.</p>
            ) : personal ? (
              <div className="text-slate-700 text-sm leading-relaxed whitespace-pre-wrap">{personal}</div>
            ) : (
              <div className="space-y-3 animate-pulse">
                {[1, 2, 3, 4].map(i => (
                  <div key={i} className={`h-3 rounded-full bg-slate-200 ${i === 4 ? 'w-2/3' : 'w-full'}`} />
                ))}
              </div>
            )}
          </div>
        </div>

        {/* Enter joint session */}
        <div className="rounded-3xl p-6 bg-white border border-slate-100 shadow-sm space-y-4">
          <div>
            <h2 className="text-lg font-semibold text-slate-800">Совместная сессия</h2>
            <p className="text-slate-500 text-sm mt-1">
              Когда оба прочитают отчёты — вы встретитесь вместе с AI-модератором
            </p>
          </div>

          {iAmReady ? (
            <div className="space-y-3">
              <div className="flex items-center gap-3 text-sm">
                <span className="w-3 h-3 rounded-full bg-green-400 shrink-0" />
                <span className="text-slate-700">Ты готов(а)</span>
              </div>
              <div className="flex items-center gap-3 text-sm">
                {partnerReady
                  ? <span className="w-3 h-3 rounded-full bg-green-400 shrink-0" />
                  : <span className="w-3 h-3 rounded-full bg-slate-200 shrink-0" />}
                <span className="text-slate-500">
                  {partnerReady ? 'Партнёр готов(а)' : 'Ждём партнёра...'}
                </span>
              </div>
            </div>
          ) : (
            <button onClick={enterJoint} disabled={enterLoading || !personal}
              className="w-full bg-blue-600 text-white py-3 rounded-xl font-medium disabled:opacity-50">
              {enterLoading ? 'Входим...' : 'Перейти к совместной сессии →'}
            </button>
          )}
        </div>
      </div>
    </div>
  )
}
```

Note: `partnerReady` state is set to `true` when the JointChat page receives a `JointSessionReady` SignalR event. For the Reports page, the `partnerReady` indicator is informational — the actual redirect happens when both enter and the JointChat page receives the event. The simplest approach: when `iAmReady` is true, poll `GET /api/sessions/{token}` every 5 seconds to check if partner entered (sessionStatus changed to JointSession), then redirect. Add this polling:

```typescript
// Add after setIAmReady(true):
const poll = setInterval(async () => {
  try {
    const s = await api.getSession(token)
    if (s.sessionStatus === 'JointSession') {
      clearInterval(poll)
      window.location.href = `/session/${token}/joint`
    }
  } catch {}
}, 5000)
```

Add the interval cleanup using `useRef`:

```tsx
const pollRef = useRef<ReturnType<typeof setInterval> | null>(null)
useEffect(() => () => { if (pollRef.current) clearInterval(pollRef.current) }, [])
```

And store the interval:
```typescript
pollRef.current = setInterval(...)
```

- [ ] **Step 3: Verify TypeScript compiles**

```bash
cd mediator-web
npm run build 2>&1 | tail -20
```

Expected: build succeeds.

- [ ] **Step 4: Commit**

```bash
git add mediator-web/src/pages/Reports.tsx mediator-web/src/api/client.ts
git commit -m "feat: Reports page shows personal report only; add joint session entry button"
```

---

### Task 9: JointChat.tsx + App.tsx route

The joint chat page is where A, B, and the AI mediator interact. It uses SignalR for real-time messaging and the joint session API calls.

**Files:**
- Create: `mediator-web/src/pages/JointChat.tsx`
- Modify: `mediator-web/src/App.tsx`

- [ ] **Step 1: Update `mediator-web/src/hooks/useSignalR.ts`** — add joint session events and expose `invoke`

Replace the entire file with:

```typescript
import { useEffect, useRef } from 'react'
import * as signalR from '@microsoft/signalr'

export function useSignalR(
  groupId: string,
  onEvent: (event: string, data?: unknown) => void
): { invoke: (method: string, ...args: unknown[]) => Promise<void> } {
  const onEventRef = useRef(onEvent)
  useEffect(() => { onEventRef.current = onEvent })
  const connRef = useRef<signalR.HubConnection | null>(null)

  useEffect(() => {
    let active = true
    const conn = new signalR.HubConnectionBuilder()
      .withUrl(`${import.meta.env.VITE_API_URL ?? 'http://localhost:5000'}/hubs/session`)
      .withAutomaticReconnect().build()

    connRef.current = conn

    conn.on('PartnerStatusChanged', d => onEventRef.current('PartnerStatusChanged', d))
    conn.on('SynthesisStarted', () => onEventRef.current('SynthesisStarted'))
    conn.on('ReportsReady', () => onEventRef.current('ReportsReady'))
    conn.on('SynthesisFailed', () => onEventRef.current('SynthesisFailed'))
    conn.on('JointSessionReady', () => onEventRef.current('JointSessionReady'))
    conn.on('JointMessage', d => onEventRef.current('JointMessage', d))
    conn.on('ParticipantDisconnected', () => onEventRef.current('ParticipantDisconnected'))
    conn.on('ParticipantReconnected', () => onEventRef.current('ParticipantReconnected'))
    conn.on('AgreementReached', d => onEventRef.current('AgreementReached', d))

    conn.start()
      .then(() => { if (active) return conn.invoke('JoinSession', groupId) })
      .catch(err => {
        console.error('SignalR connection failed:', err)
        onEventRef.current('ConnectionFailed')
      })

    return () => {
      active = false
      connRef.current = null
      conn.stop()
    }
  }, [groupId])

  return {
    invoke: async (method: string, ...args: unknown[]) => {
      const conn = connRef.current
      if (conn?.state === signalR.HubConnectionState.Connected) {
        await conn.invoke(method, ...args)
      }
    }
  }
}
```

- [ ] **Step 2: Create `mediator-web/src/pages/JointChat.tsx`**

```tsx
import { useState, useRef, useEffect } from 'react'
import { useSignalR } from '../hooks/useSignalR'
import { api, JointMsg } from '../api/client'

export default function JointChat({ token }: { token: string }) {
  const [messages, setMessages] = useState<JointMsg[]>([])
  const [sessionId, setSessionId] = useState<string | null>(null)
  const [input, setInput] = useState('')
  const [loading, setLoading] = useState(false)
  const [partnerOnline, setPartnerOnline] = useState(true)
  const [agreementMode, setAgreementMode] = useState(false)
  const [agreementText, setAgreementText] = useState('')
  const [agreed, setAgreed] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const bottom = useRef<HTMLDivElement>(null)
  const textareaRef = useRef<HTMLTextAreaElement>(null)

  const { invoke } = useSignalR(token, (event, data) => {
    if (event === 'JointMessage' && data) {
      setMessages(prev => [...prev, data as JointMsg])
    }
    if (event === 'ParticipantDisconnected') setPartnerOnline(false)
    if (event === 'ParticipantReconnected') setPartnerOnline(true)
    if (event === 'AgreementReached' && data) {
      setAgreed(true)
      setAgreementText((data as { text: string }).text)
    }
  })

  useEffect(() => {
    api.enterJointSession(token).then(result => {
      setSessionId(result.sessionId)
      setMessages(result.messages)
    }).catch(() => setError('Не удалось войти в совместную сессию.'))
  }, [token])

  // Join the joint room SignalR group once we know sessionId
  useEffect(() => {
    if (sessionId) invoke('JoinJointRoom', sessionId)
  }, [sessionId])

  useEffect(() => { bottom.current?.scrollIntoView({ behavior: 'smooth' }) }, [messages])

  const send = async () => {
    if (!input.trim() || loading) return
    const content = input
    setInput('')
    if (textareaRef.current) textareaRef.current.style.height = 'auto'
    setLoading(true)
    try {
      await api.sendJointMessage(token, content)
    } catch {
      setError('Ошибка отправки.')
    } finally {
      setLoading(false)
    }
  }

  const submitAgreement = async () => {
    if (!agreementText.trim()) return
    try {
      await api.saveAgreement(token, agreementText, 'agreed')
    } catch {
      setError('Не удалось сохранить договорённость.')
    }
  }

  const isAI = (msg: JointMsg) => msg.senderToken === null
  const isMe = (msg: JointMsg) => msg.senderToken === token

  if (error) return (
    <div className="min-h-screen flex items-center justify-center">
      <div className="bg-white rounded-2xl p-8 shadow text-center space-y-3">
        <p className="text-red-500 font-medium">{error}</p>
        <button onClick={() => window.location.reload()}
          className="text-sm text-blue-500 underline">Обновить страницу</button>
      </div>
    </div>
  )

  if (agreed) return (
    <div className="min-h-screen bg-gradient-to-br from-slate-50 to-green-50 flex items-center justify-center p-4">
      <div className="w-full max-w-md bg-white rounded-3xl shadow-xl p-10 text-center space-y-6">
        <div className="w-16 h-16 bg-green-100 rounded-full flex items-center justify-center mx-auto">
          <svg className="w-8 h-8 text-green-600" fill="none" stroke="currentColor" viewBox="0 0 24 24">
            <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2.5} d="M5 13l4 4L19 7" />
          </svg>
        </div>
        <div>
          <h2 className="text-xl font-bold text-slate-800">Договорённость сохранена</h2>
          <p className="text-slate-500 text-sm mt-2 leading-relaxed">{agreementText}</p>
        </div>
      </div>
    </div>
  )

  return (
    <div className="max-w-2xl mx-auto flex flex-col" style={{ height: '100dvh' }}>
      <div className="px-4 py-3 bg-white border-b border-slate-100 flex items-center gap-3">
        <div className={`w-2 h-2 rounded-full ${partnerOnline ? 'bg-green-400' : 'bg-amber-400'}`} />
        <span className="text-sm text-slate-500 flex-1">
          Совместная сессия {!partnerOnline && '— партнёр временно отключился'}
        </span>
      </div>

      <div className="flex-1 overflow-y-auto p-4 space-y-3">
        {messages.map((m) => (
          <div key={m.id} className={`flex ${isAI(m) ? 'justify-center' : isMe(m) ? 'justify-end' : 'justify-start'}`}>
            {isAI(m) ? (
              <div className="max-w-[85%] bg-amber-50 border border-amber-100 rounded-2xl px-4 py-3 text-sm text-slate-700 leading-relaxed text-center italic">
                {m.content}
              </div>
            ) : (
              <div className={`max-w-[75%] px-4 py-3 rounded-2xl text-sm leading-relaxed whitespace-pre-wrap ${
                isMe(m)
                  ? 'bg-blue-600 text-white rounded-br-sm'
                  : 'bg-white border border-slate-200 text-slate-800 rounded-bl-sm shadow-sm'
              }`}>
                {m.content}
              </div>
            )}
          </div>
        ))}
        {loading && (
          <div className="flex justify-start">
            <div className="bg-white border border-slate-200 rounded-2xl rounded-bl-sm px-4 py-3 shadow-sm">
              <span className="flex gap-1">
                <span className="w-2 h-2 rounded-full bg-slate-300 animate-bounce" style={{ animationDelay: '0ms' }} />
                <span className="w-2 h-2 rounded-full bg-slate-300 animate-bounce" style={{ animationDelay: '150ms' }} />
                <span className="w-2 h-2 rounded-full bg-slate-300 animate-bounce" style={{ animationDelay: '300ms' }} />
              </span>
            </div>
          </div>
        )}
        <div ref={bottom} />
      </div>

      {agreementMode ? (
        <div className="p-4 bg-green-50 border-t border-green-100 space-y-3">
          <p className="text-green-700 text-sm font-medium">Ваша договорённость</p>
          <textarea
            value={agreementText}
            onChange={e => setAgreementText(e.target.value)}
            rows={3}
            className="w-full border border-green-200 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-green-300 resize-none"
            placeholder="Опишите конкретную договорённость..."
          />
          <div className="flex gap-2">
            <button onClick={() => setAgreementMode(false)}
              className="flex-1 border border-slate-200 text-slate-600 py-2.5 rounded-xl text-sm">
              Назад
            </button>
            <button onClick={submitAgreement} disabled={!agreementText.trim()}
              className="flex-1 bg-green-600 text-white py-2.5 rounded-xl text-sm font-medium disabled:opacity-50">
              Сохранить
            </button>
          </div>
        </div>
      ) : (
        <div className="p-3 border-t border-slate-100 bg-white space-y-2">
          {error && <p className="text-red-500 text-xs px-1">{error}</p>}
          <div className="flex gap-2 items-end">
            <textarea
              ref={textareaRef}
              value={input}
              onChange={e => { setInput(e.target.value); autoResize(textareaRef) }}
              onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send() } }}
              rows={1}
              className="flex-1 border border-slate-200 rounded-xl px-4 py-3 text-sm focus:outline-none focus:ring-2 focus:ring-blue-300 resize-none leading-relaxed"
              placeholder="Напиши... (Enter — отправить)"
              disabled={loading}
            />
            <button onClick={send} disabled={loading || !input.trim()}
              className="bg-blue-600 text-white px-4 py-3 rounded-xl text-sm disabled:opacity-40 shrink-0 font-medium">
              →
            </button>
          </div>
          <button onClick={() => setAgreementMode(true)}
            className="w-full text-xs text-slate-400 hover:text-slate-600 py-1">
            Записать договорённость
          </button>
        </div>
      )}
    </div>
  )
}

function autoResize(ref: React.RefObject<HTMLTextAreaElement | null>) {
  const el = ref.current
  if (!el) return
  el.style.height = 'auto'
  el.style.height = Math.min(el.scrollHeight, 160) + 'px'
}
```

- [ ] **Step 3: Add route to `mediator-web/src/App.tsx`**

```tsx
import JointChat from './pages/JointChat'

function JointPage() {
  const { token } = useParams<{ token: string }>()
  return <JointChat token={token!} />
}

// Inside <Routes>:
<Route path="/session/:token/joint" element={<JointPage />} />
```

Full App.tsx:

```tsx
import { BrowserRouter, Routes, Route, useParams } from 'react-router-dom'
import CreateSession from './pages/CreateSession'
import CoachingChat from './pages/CoachingChat'
import WaitingRoom from './pages/WaitingRoom'
import Reports from './pages/Reports'
import JointChat from './pages/JointChat'

function SessionPage() {
  const { token } = useParams<{ token: string }>()
  return <CoachingChat token={token!} />
}

function WaitingPage() {
  const { token } = useParams<{ token: string }>()
  return <WaitingRoom token={token!} groupId={token!} />
}

function ReportsPage() {
  const { token } = useParams<{ token: string }>()
  return <Reports token={token!} />
}

function JointPage() {
  const { token } = useParams<{ token: string }>()
  return <JointChat token={token!} />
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
          <Route path="/session/:token/joint" element={<JointPage />} />
        </Routes>
      </div>
    </BrowserRouter>
  )
}
```

- [ ] **Step 4: Verify TypeScript build**

```bash
cd mediator-web
npm run build 2>&1 | tail -20
```

Expected: build succeeds with no type errors. Note: callers of `useSignalR` in `WaitingRoom.tsx` must now destructure `{}` or use `const { invoke } = useSignalR(...)` — update if there are any TypeScript errors about the return value.

- [ ] **Step 5: Commit**

```bash
git add mediator-web/src/pages/JointChat.tsx \
        mediator-web/src/hooks/useSignalR.ts \
        mediator-web/src/App.tsx
git commit -m "feat: JointChat page and route — three-phase AI-moderated joint session"
```

---

## Self-review

**Spec coverage check:**

| Spec requirement | Task |
|-----------------|------|
| Onboarding screen (4 lines + button) | Task 7 |
| Partner link panel during coaching | Task 7 |
| `Complete` → `ReportsReady` rename | Task 1 |
| Add `JointSession`, `Agreed` statuses | Task 1 |
| Data migration for existing "Complete" rows | Task 1 |
| JointMessage entity (persisted chat history) | Task 2 |
| Agreement entity (type: agreed/proposed) | Task 2 |
| `POST /api/joint/{token}/enter` | Task 4 |
| `POST /api/joint/{token}/message` | Task 4 |
| `POST /api/joint/{token}/agreement` | Task 4 |
| `GET /api/reports/{token}/agreement` | Task 4 |
| SignalR: `JoinJointRoom`, `JointSessionReady`, `JointMessage`, `ParticipantDisconnected`, `ParticipantReconnected`, `AgreementReached` | Tasks 5, 9 |
| joint_mediator.py agent with 3-phase logic | Task 6 |
| `/joint/message` endpoint in mediator-ai | Task 6 |
| Reports page: personal only, enter joint session button, waiting state | Task 8 |
| JointChat page: 3-phase UI, agreement section | Task 9 |
| Route `/session/:token/joint` | Task 9 |
| Message history on reconnection | Tasks 3, 4 (GetJointMessagesAsync + enter endpoint returns history) |
| Disconnection: "partner disconnected" UI | Task 9 |

All requirements covered. No gaps.

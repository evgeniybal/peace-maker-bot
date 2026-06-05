# Plan A: Contacts/Sessions/Rounds — mediator-api Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Remodel mediator-api from "one relationship, session=round" to Contact → Session (topic) → Round, with clean-start migration, contact invite flow, round results endpoint, and contact-scoped wiki.

**Architecture:** Pure rename `Session`→`Round` first (machinery unchanged), then new `Contact` + `Session` entities on top. One drop-and-recreate EF migration (prod data is fake). Spec: `docs/superpowers/specs/2026-06-05-contacts-sessions-rounds-design.md`.

**Tech Stack:** .NET 8, EF Core + Npgsql, Hangfire, xUnit + EF InMemory.

**Build/test commands** (run from `mediator-api/`):
- Build: `dotnet build`
- Test: `dotnet test`
- Single test class: `dotnet test --filter "FullyQualifiedName~ContactServiceTests"`

**Conventions in this codebase:** controllers use `UserId` property reading the JWT sub claim; services throw `InvalidOperationException` with snake_case message codes (`invite_expired`) which controllers map to HTTP errors; enums stored as strings; encrypted columns are `*Encrypted` strings.

**Do NOT rename:** `SessionHub` (SignalR transport, token/round-id groups — renaming forces simultaneous web change for zero value), `EnterJointSessionAsync` ("joint session" is the UX phase name inside a round).

---

### Task A1: Rename Session→Round (models + DbContext)

Mechanical rename; no behavior change. The solution will NOT compile until A2 — that's fine, A1+A2 are one commit.

**Files:**
- Rename: `src/Mediator.Api/Models/Session.cs` → `src/Mediator.Api/Models/Round.cs`
- Modify: `src/Mediator.Api/Models/Participant.cs`, `SharedOutput.cs`, `JointMessage.cs`, `Agreement.cs`
- Modify: `src/Mediator.Api/Data/AppDbContext.cs`
- Delete: `src/Mediator.Api/Models/Relationship.cs`

- [ ] **Step 1: Write `Round.cs`** (replaces Session.cs; `SessionId` here is the FK to the NEW Session entity created in A3 — declare it now as plain Guid? without nav, nav added in A3):

```csharp
namespace Mediator.Api.Models;

public enum RoundStatus { Waiting, Synthesizing, ReportsReady, JointSession, Agreed, Failed }

public class Round
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public RoundStatus Status { get; set; } = RoundStatus.Waiting;
    // Per-session numbering, starts at 1. Anonymous one-off rounds keep 1.
    public int RoundNumber { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    // Nullable: anonymous one-off rounds have no Session/Contact.
    public Guid? SessionId { get; set; }
    public Session? Session { get; set; }
    public ICollection<Participant> Participants { get; set; } = new List<Participant>();
    public SharedOutput? SharedOutput { get; set; }
}
```

- [ ] **Step 2: Update the four dependents** — in each file replace the FK property and nav:
  - `Participant.cs`: `public Guid SessionId` → `public Guid RoundId`; `public Session Session { get; set; } = null!;` → `public Round Round { get; set; } = null!;`
  - `SharedOutput.cs`: `SessionId` → `RoundId`, nav `Session` → `Round` (same pattern)
  - `JointMessage.cs`: `SessionId` → `RoundId`, nav `Session` → `Round`
  - `Agreement.cs`: `SessionId` → `RoundId`, nav `Session` → `Round`

- [ ] **Step 3: Delete `Relationship.cs`** (replaced by Contact in A3).

- [ ] **Step 4: Update `AppDbContext.cs`** — full replacement of the mapping section (Contact/Session mappings arrive in A3; write them now so A1+A3 compile together — see A3 Step 1 for the entity files):

```csharp
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Round> Rounds => Set<Round>();
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<SharedOutput> SharedOutputs => Set<SharedOutput>();
    public DbSet<JointMessage> JointMessages => Set<JointMessage>();
    public DbSet<Agreement> Agreements => Set<Agreement>();
    public DbSet<User> Users => Set<User>();
    public DbSet<MagicLinkToken> MagicLinkTokens => Set<MagicLinkToken>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<Session> Sessions => Set<Session>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Participant>()
            .HasIndex(p => p.Token).IsUnique();

        modelBuilder.Entity<Round>()
            .HasOne(r => r.SharedOutput)
            .WithOne(so => so.Round)
            .HasForeignKey<SharedOutput>(so => so.RoundId);

        modelBuilder.Entity<Round>()
            .Property(r => r.Status)
            .HasConversion<string>();

        modelBuilder.Entity<JointMessage>()
            .HasOne(m => m.Round)
            .WithMany()
            .HasForeignKey(m => m.RoundId);

        modelBuilder.Entity<Agreement>()
            .HasOne(a => a.Round)
            .WithMany()
            .HasForeignKey(a => a.RoundId);

        // One closing/agreement per round — guards against a race where both
        // participants press "finish" at once (DB rejects the duplicate insert).
        modelBuilder.Entity<Agreement>()
            .HasIndex(a => a.RoundId).IsUnique();

        modelBuilder.Entity<User>()
            .HasIndex(u => u.EmailHash).IsUnique();

        modelBuilder.Entity<Contact>()
            .Property(c => c.Status)
            .HasConversion<string>();

        modelBuilder.Entity<Contact>()
            .HasIndex(c => c.InviteToken).IsUnique();

        modelBuilder.Entity<Contact>()
            .HasOne(c => c.UserA)
            .WithMany()
            .HasForeignKey(c => c.UserAId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Contact>()
            .HasOne(c => c.UserB)
            .WithMany()
            .HasForeignKey(c => c.UserBId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Session>()
            .Property(s => s.Status)
            .HasConversion<string>();

        // Wiki folder names must be unique per contact (slug collision spec rule).
        modelBuilder.Entity<Session>()
            .HasIndex(s => new { s.ContactId, s.TopicSlug }).IsUnique();

        modelBuilder.Entity<RefreshToken>()
            .HasOne(rt => rt.User)
            .WithMany()
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
```

No commit yet — A1..A3 commit together once the solution compiles.

---

### Task A2: Rename cascade — RoundService + token controllers + hub callers

Pure rename in service/controller layer. Behavior identical.

**Files:**
- Rename: `src/Mediator.Api/Services/ISessionService.cs` → `IRoundService.cs`; `SessionService.cs` → `RoundService.cs`
- Modify: `src/Mediator.Api/Controllers/CoachingController.cs`, `JointController.cs`, `ReportsController.cs`
- Modify: `src/Mediator.Api/Program.cs` (DI registration)
- Modify: `tests/Mediator.Api.Tests/SessionServiceTests.cs` → rename file to `RoundServiceTests.cs`

- [ ] **Step 1: Rename service.** In `ISessionService`/`SessionService` (→ `IRoundService`/`RoundService`):

| Old identifier | New identifier |
|---|---|
| `ISessionService` / `SessionService` | `IRoundService` / `RoundService` |
| `CreateSessionAsync()` | `CreateAnonymousRoundAsync()` |
| `CreateSessionForRelationshipAsync(relationshipId, userAId, userBId, roundNumber)` | **delete** — replaced by `SessionService.CreateSessionAsync`/`CreateNextRoundAsync` in A5 |
| `GetSessionWithParticipantsAsync(sessionId)` | `GetRoundWithParticipantsAsync(roundId)` |
| `SaveReportsAsync(sessionId, …)` | `SaveReportsAsync(roundId, …)` (param rename) |
| `GetSharedOutputAsync(sessionId)` | param rename only |
| `MarkFailedAsync` / `ResetForRetryAsync` / `SaveJointMessageAsync` / `GetJointMessagesAsync` / `SaveAgreementAsync` / `GetAgreementAsync` | param rename `sessionId`→`roundId` |
| `EnterJointSessionAsync(token)` | **unchanged** (phase name) |
| inside all bodies | `_db.Sessions` → `_db.Rounds`, `SessionStatus.` → `RoundStatus.`, `p.SessionId` → `p.RoundId`, `p.Session` → `p.Round`, `new Session` → `new Round` |

In `CreateAnonymousRoundAsync` keep the body of old `CreateSessionAsync` (two empty Participants), querying `_db.Rounds`.

In `RoundService.SaveReportsAsync` the `SharedOutput` instantiation becomes `new SharedOutput { RoundId = roundId, … }` and `round.Status = RoundStatus.ReportsReady;`.

- [ ] **Step 2: Update token controllers** (`CoachingController`, `JointController`, `ReportsController`): replace `ISessionService _sessions` → `IRoundService _rounds`; all `p.SessionId` → `p.RoundId`, `p.Session` → `p.Round`, `GetSessionWithParticipantsAsync` → `GetRoundWithParticipantsAsync`. SignalR group keys change value automatically (`p.RoundId.ToString()` is the same Guid). Response field names sent to the web stay snake-compatible: where controllers return `sessionId = p.SessionId` change to `roundId = p.RoundId`; `sessionStatus = p.Session.Status` → `roundStatus = p.Round.Status` (Plan C updates the web at the same deploy). In `CoachingController.SendMessage`, the wiki-context call becomes (full new block — `GetWikiContextAsync` signature changes in A7):

```csharp
string wikiContext = string.Empty, historyContext = string.Empty;
if (p.UserId.HasValue)
{
    var ctx = await _ai.GetWikiContextAsync(
        p.UserId.Value,
        p.Round.Session?.ContactId,
        p.Round.Session?.TopicSlug ?? "");
    wikiContext = ctx.WikiContext;
    historyContext = ctx.HistoryContext;
}
```

and `RoundService.GetParticipantByTokenAsync` must include the session:

```csharp
public Task<Participant?> GetParticipantByTokenAsync(Guid token) =>
    _db.Participants
        .Include(p => p.User)
        .Include(p => p.Round)
            .ThenInclude(r => r.Session)
        .Include(p => p.Round)
            .ThenInclude(r => r.Participants)
        .FirstOrDefaultAsync(p => p.Token == token);
```

- [ ] **Step 3: Program.cs DI**: `builder.Services.AddScoped<ISessionService, SessionService>();` → `AddScoped<IRoundService, RoundService>();`. Leave `IRelationshipService` registration in place for now (deleted in A4).

- [ ] **Step 4: Rename test file** `SessionServiceTests.cs` → `RoundServiceTests.cs`; apply the same identifier table inside (class name `RoundServiceTests`, `new RoundService(db)`, `RoundStatus.`, `RoundId`). Do not chase green yet — the solution still references Relationship bits removed in A3/A4.

---

### Task A3: Contact + Session entities

**Files:**
- Create: `src/Mediator.Api/Models/Contact.cs`
- Create: `src/Mediator.Api/Models/Session.cs` (new meaning)

- [ ] **Step 1: Write `Contact.cs`:**

```csharp
namespace Mediator.Api.Models;

public enum ContactStatus { Pending, Active }

// Permanent pair link between two users (like a banking-app contact).
// Never archived: re-inviting refreshes the pending row's token instead of
// creating litter, and an Active contact survives forever.
public class Contact
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserAId { get; set; }          // initiator
    public User UserA { get; set; } = null!;
    public Guid? UserBId { get; set; }         // null until the invite is accepted
    public User? UserB { get; set; }
    public Guid InviteToken { get; set; } = Guid.NewGuid();
    public DateTime InviteExpiresAt { get; set; }
    public ContactStatus Status { get; set; } = ContactStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Session> Sessions { get; set; } = new List<Session>();
}
```

- [ ] **Step 2: Write new `Session.cs`:**

```csharp
namespace Mediator.Api.Models;

public enum SessionStatus { Active, Resolved }

// A discussion topic between two contacts ("уборка", "отпуск").
// Contains 1..N rounds; several sessions per contact may be Active in parallel.
public class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ContactId { get; set; }
    public Contact Contact { get; set; } = null!;
    public string Topic { get; set; } = string.Empty;
    // safe_filename(topic) stem, computed ONCE at creation (stable wiki key);
    // unique per contact — collisions get -2, -3 suffixes.
    public string TopicSlug { get; set; } = string.Empty;
    public SessionStatus Status { get; set; } = SessionStatus.Active;
    public Guid CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Round> Rounds { get; set; } = new List<Round>();
}
```

- [ ] **Step 3: Build to surface stragglers:** `dotnet build`. Expected remaining errors: `RelationshipService`, `RelationshipsController`, `SessionsController`, `BackgroundJobs`, `WikiController` still referencing deleted/renamed types. Those are A4–A8. Comment NOTHING out — fix forward in order.

---

### Task A4: ContactService + ContactsController (delete Relationship pieces)

**Files:**
- Delete: `src/Mediator.Api/Services/IRelationshipService.cs`, `RelationshipService.cs`, `src/Mediator.Api/Controllers/RelationshipsController.cs`
- Create: `src/Mediator.Api/Services/IContactService.cs`, `ContactService.cs`
- Create: `src/Mediator.Api/Controllers/ContactsController.cs`
- Modify: `src/Mediator.Api/Program.cs`
- Test: `tests/Mediator.Api.Tests/ContactServiceTests.cs` (replaces `RelationshipServiceTests.cs` — delete it)

- [ ] **Step 1: Write failing tests** `ContactServiceTests.cs` (same InMemory pattern as the old RelationshipServiceTests):

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Mediator.Api.Tests;

public class ContactServiceTests
{
    private static AppDbContext Db() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<User> AddUser(AppDbContext db, string name)
    {
        var u = new User { EmailHash = Guid.NewGuid().ToString(), Name = name };
        db.Users.Add(u);
        await db.SaveChangesAsync();
        return u;
    }

    [Fact]
    public async Task CreateInvite_NewUser_CreatesPendingContact()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var svc = new ContactService(db);

        var contact = await svc.CreateOrRefreshInviteAsync(olga.Id);

        Assert.Equal(ContactStatus.Pending, contact.Status);
        Assert.Equal(olga.Id, contact.UserAId);
        Assert.Null(contact.UserBId);
        Assert.True(contact.InviteExpiresAt > DateTime.UtcNow.AddHours(71));
    }

    [Fact]
    public async Task CreateInvite_Twice_RefreshesSameRow()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var svc = new ContactService(db);

        var first = await svc.CreateOrRefreshInviteAsync(olga.Id);
        var oldToken = first.InviteToken;
        var second = await svc.CreateOrRefreshInviteAsync(olga.Id);

        Assert.Equal(first.Id, second.Id);                       // same row
        Assert.NotEqual(oldToken, second.InviteToken);           // token refreshed
        Assert.Equal(1, await db.Contacts.CountAsync());
    }

    [Fact]
    public async Task CreateInvite_WithExistingActiveContact_StillAllowed()
    {
        // Many contacts per user: an Active contact must not block a new invite.
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        db.Contacts.Add(new Contact
        {
            UserAId = olga.Id, UserBId = eduard.Id,
            Status = ContactStatus.Active,
            InviteExpiresAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        var svc = new ContactService(db);

        var contact = await svc.CreateOrRefreshInviteAsync(olga.Id);
        Assert.Equal(ContactStatus.Pending, contact.Status);
        Assert.Equal(2, await db.Contacts.CountAsync());
    }

    [Fact]
    public async Task Accept_SetsUserBAndActivates()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        var svc = new ContactService(db);
        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);

        var contact = await svc.AcceptInviteAsync(invite.InviteToken, eduard.Id);

        Assert.Equal(ContactStatus.Active, contact.Status);
        Assert.Equal(eduard.Id, contact.UserBId);
    }

    [Fact]
    public async Task Accept_OwnInvite_Throws()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var svc = new ContactService(db);
        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.AcceptInviteAsync(invite.InviteToken, olga.Id));
        Assert.Equal("invite_self", ex.Message);
    }

    [Fact]
    public async Task Accept_Expired_Throws()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        var svc = new ContactService(db);
        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);
        invite.InviteExpiresAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.AcceptInviteAsync(invite.InviteToken, eduard.Id));
        Assert.Equal("invite_expired", ex.Message);
    }

    [Fact]
    public async Task Accept_PairAlreadyActive_IsIdempotent_DeletesPending()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        var svc = new ContactService(db);

        var invite1 = await svc.CreateOrRefreshInviteAsync(olga.Id);
        var active = await svc.AcceptInviteAsync(invite1.InviteToken, eduard.Id);
        // Ольга sends a second link before realizing they're already linked
        var invite2 = await svc.CreateOrRefreshInviteAsync(olga.Id);

        var result = await svc.AcceptInviteAsync(invite2.InviteToken, eduard.Id);

        Assert.Equal(active.Id, result.Id);                      // existing contact returned
        Assert.Equal(1, await db.Contacts.CountAsync());         // pending row deleted
    }

    [Fact]
    public async Task GetInviteInfo_ReturnsInviterName()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var svc = new ContactService(db);
        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);

        var name = await svc.GetInviteInfoAsync(invite.InviteToken);
        Assert.Equal("Ольга", name);
    }

    [Fact]
    public async Task List_ShowsActiveAndOwnPending_NotForeignPending()
    {
        using var db = Db();
        var olga = await AddUser(db, "Ольга");
        var eduard = await AddUser(db, "Эдуард");
        var yura = await AddUser(db, "Юра");
        var svc = new ContactService(db);

        var invite = await svc.CreateOrRefreshInviteAsync(olga.Id);    // olga's pending
        var c = await svc.AcceptInviteAsync(invite.InviteToken, eduard.Id); // now Active
        await svc.CreateOrRefreshInviteAsync(yura.Id);                 // foreign pending

        var olgaList = await svc.ListContactsAsync(olga.Id);
        Assert.Single(olgaList);
        Assert.Equal(c.Id, olgaList[0].Id);

        var yuraList = await svc.ListContactsAsync(yura.Id);
        Assert.Single(yuraList);                                       // own pending visible
        Assert.Equal(ContactStatus.Pending, yuraList[0].Status);
    }
}
```

- [ ] **Step 2: Run to verify failure:** `dotnet test --filter "FullyQualifiedName~ContactServiceTests"` → FAIL (ContactService missing).

- [ ] **Step 3: Write `IContactService.cs` + `ContactService.cs`:**

```csharp
using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IContactService
{
    Task<Contact> CreateOrRefreshInviteAsync(Guid userId);
    Task<string?> GetInviteInfoAsync(Guid inviteToken);   // inviter name; throws invite_expired
    Task<Contact> AcceptInviteAsync(Guid inviteToken, Guid userId);
    Task<List<Contact>> ListContactsAsync(Guid userId);
    Task<Contact?> GetContactForUserAsync(Guid contactId, Guid userId);
}
```

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class ContactService : IContactService
{
    private readonly AppDbContext _db;
    public ContactService(AppDbContext db) => _db = db;

    // Link invites carry no addressee, so a second simultaneous pending invite
    // would be indistinguishable from the first — refresh the existing row.
    public async Task<Contact> CreateOrRefreshInviteAsync(Guid userId)
    {
        var pending = await _db.Contacts.FirstOrDefaultAsync(c =>
            c.UserAId == userId && c.UserBId == null && c.Status == ContactStatus.Pending);
        if (pending is null)
        {
            pending = new Contact { UserAId = userId };
            _db.Contacts.Add(pending);
        }
        pending.InviteToken = Guid.NewGuid();
        pending.InviteExpiresAt = DateTime.UtcNow.AddHours(72);
        await _db.SaveChangesAsync();
        return pending;
    }

    public async Task<string?> GetInviteInfoAsync(Guid inviteToken)
    {
        var contact = await _db.Contacts
            .Include(c => c.UserA)
            .FirstOrDefaultAsync(c => c.InviteToken == inviteToken &&
                                      c.Status == ContactStatus.Pending);
        if (contact is null) return null;
        if (contact.InviteExpiresAt < DateTime.UtcNow)
            throw new InvalidOperationException("invite_expired");
        return contact.UserA.Name ?? "Пользователь";
    }

    public async Task<Contact> AcceptInviteAsync(Guid inviteToken, Guid userId)
    {
        var contact = await _db.Contacts.FirstOrDefaultAsync(c =>
            c.InviteToken == inviteToken && c.Status == ContactStatus.Pending);
        if (contact is null)
            throw new InvalidOperationException("invite_not_found");
        if (contact.InviteExpiresAt < DateTime.UtcNow)
            throw new InvalidOperationException("invite_expired");
        if (contact.UserAId == userId)
            throw new InvalidOperationException("invite_self");

        // One contact per pair: if these two are already linked, the new invite
        // is litter — drop it and return the existing contact (idempotent accept).
        var existing = await _db.Contacts.FirstOrDefaultAsync(c =>
            c.Status == ContactStatus.Active &&
            ((c.UserAId == contact.UserAId && c.UserBId == userId) ||
             (c.UserAId == userId && c.UserBId == contact.UserAId)));
        if (existing is not null)
        {
            _db.Contacts.Remove(contact);
            await _db.SaveChangesAsync();
            return existing;
        }

        contact.UserBId = userId;
        contact.Status = ContactStatus.Active;
        await _db.SaveChangesAsync();
        return contact;
    }

    // Active contacts where I'm either side, plus my own outstanding pending invite.
    // A foreign pending invite (no UserB yet) is invisible to anyone but its creator.
    public Task<List<Contact>> ListContactsAsync(Guid userId) =>
        _db.Contacts
            .Include(c => c.UserA)
            .Include(c => c.UserB)
            .Where(c => (c.Status == ContactStatus.Active &&
                         (c.UserAId == userId || c.UserBId == userId)) ||
                        (c.Status == ContactStatus.Pending && c.UserAId == userId))
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync();

    public Task<Contact?> GetContactForUserAsync(Guid contactId, Guid userId) =>
        _db.Contacts
            .Include(c => c.UserA)
            .Include(c => c.UserB)
            .FirstOrDefaultAsync(c => c.Id == contactId &&
                (c.UserAId == userId || c.UserBId == userId));
}
```

- [ ] **Step 4: Delete** `IRelationshipService.cs`, `RelationshipService.cs`, `RelationshipsController.cs`, `tests/.../RelationshipServiceTests.cs`. In `Program.cs`: `AddScoped<IRelationshipService, RelationshipService>()` → `AddScoped<IContactService, ContactService>()`.

- [ ] **Step 5: Write `ContactsController.cs`:**

```csharp
using System.Security.Claims;
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using static Mediator.Api.Models.RoundStatus;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/contacts"), Authorize]
public class ContactsController : ControllerBase
{
    private readonly IContactService _contacts;
    private readonly AppDbContext _db;

    public ContactsController(IContactService contacts, AppDbContext db)
    {
        _contacts = contacts; _db = db;
    }

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);

    [HttpPost]
    public async Task<IActionResult> CreateInvite()
    {
        var contact = await _contacts.CreateOrRefreshInviteAsync(UserId);
        return Ok(new
        {
            contactId = contact.Id,
            inviteToken = contact.InviteToken,
            inviteExpiresAt = contact.InviteExpiresAt,
        });
    }

    // Anonymous-readable: the invitee sees the inviter's name on the confirm
    // screen BEFORE logging in.
    [HttpGet("invite/{token}"), AllowAnonymous]
    public async Task<IActionResult> GetInvite(Guid token)
    {
        try
        {
            var name = await _contacts.GetInviteInfoAsync(token);
            if (name is null) return NotFound(new { error = "invite_not_found" });
            return Ok(new { inviterName = name });
        }
        catch (InvalidOperationException)
        {
            return BadRequest(new { error = "invite_expired" });
        }
    }

    [HttpPost("accept/{token}")]
    public async Task<IActionResult> Accept(Guid token)
    {
        try
        {
            var contact = await _contacts.AcceptInviteAsync(token, UserId);
            return Ok(new { contactId = contact.Id, status = contact.Status.ToString() });
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message switch
            {
                "invite_expired" => BadRequest(new { error = "invite_expired" }),
                "invite_self"    => BadRequest(new { error = "invite_self" }),
                _                => NotFound(new { error = "invite_not_found" }),
            };
        }
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var contacts = await _contacts.ListContactsAsync(UserId);
        var result = new List<object>();
        foreach (var c in contacts)
        {
            var other = c.UserAId == UserId ? c.UserB : c.UserA;
            // awaitsMe: a round in this contact's sessions is waiting on MY action.
            var awaitsMe = await _db.Rounds.AnyAsync(r =>
                r.SessionId != null && r.Session!.ContactId == c.Id &&
                r.Participants.Any(p => p.UserId == UserId &&
                    ((r.Status == Waiting && !p.CoachingComplete) ||
                     ((r.Status == ReportsReady || r.Status == JointSession) &&
                      !p.IsInJointSession))));
            var activeSessionCount = await _db.Sessions.CountAsync(s =>
                s.ContactId == c.Id && s.Status == SessionStatus.Active);
            result.Add(new
            {
                contactId = c.Id,
                otherName = other?.Name,
                status = c.Status.ToString(),
                inviteToken = c.Status == ContactStatus.Pending ? c.InviteToken : (Guid?)null,
                awaitsMe,
                activeSessionCount,
            });
        }
        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var contact = await _contacts.GetContactForUserAsync(id, UserId);
        if (contact is null) return NotFound();
        var other = contact.UserAId == UserId ? contact.UserB : contact.UserA;

        var sessions = await _db.Sessions
            .Where(s => s.ContactId == id)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new
            {
                sessionId = s.Id,
                topic = s.Topic,
                status = s.Status.ToString(),
                createdAt = s.CreatedAt,
                roundCount = s.Rounds.Count,
                lastActivityAt = s.Rounds.Max(r => (DateTime?)r.CreatedAt) ?? s.CreatedAt,
                currentRound = s.Rounds
                    .Where(r => r.Status == Waiting || r.Status == Synthesizing ||
                                r.Status == ReportsReady || r.Status == JointSession)
                    .Select(r => new
                    {
                        roundId = r.Id,
                        roundNumber = r.RoundNumber,
                        status = r.Status.ToString(),
                        myToken = r.Participants
                            .Where(p => p.UserId == UserId)
                            .Select(p => (Guid?)p.Token).FirstOrDefault(),
                        startedByMe = r.Participants
                            .Where(p => p.UserId == UserId)
                            .Select(p => p.CoachingComplete || p.CoachingDialogEncrypted != null)
                            .FirstOrDefault(),
                    }).FirstOrDefault(),
                rounds = s.Rounds.OrderBy(r => r.RoundNumber).Select(r => new
                {
                    roundId = r.Id,
                    roundNumber = r.RoundNumber,
                    status = r.Status.ToString(),
                    createdAt = r.CreatedAt,
                    myToken = r.Participants
                        .Where(p => p.UserId == UserId)
                        .Select(p => (Guid?)p.Token).FirstOrDefault(),
                }).ToList(),
            })
            .ToListAsync();

        return Ok(new
        {
            contactId = contact.Id,
            otherName = other?.Name,
            status = contact.Status.ToString(),
            inviteToken = contact.Status == ContactStatus.Pending ? contact.InviteToken : (Guid?)null,
            sessions,
        });
    }
}
```

- [ ] **Step 6: Run service tests:** `dotnet test --filter "FullyQualifiedName~ContactServiceTests"` → PASS (build of full solution may still fail on SessionsController/BackgroundJobs/WikiController — those are next; if so, finish A5–A8 then run).

---

### Task A5: New SessionService + SessionsController (topic/rounds/resolve) + RoundsController (anonymous + token info)

**Files:**
- Create: `src/Mediator.Api/Services/Slug.cs` (C# port of `safe_filename`)
- Create: `src/Mediator.Api/Services/ISessionService.cs`, `SessionService.cs` (new meaning)
- Rewrite: `src/Mediator.Api/Controllers/SessionsController.cs`
- Create: `src/Mediator.Api/Controllers/RoundsController.cs`
- Modify: `src/Mediator.Api/Program.cs`
- Test: `tests/Mediator.Api.Tests/SlugTests.cs`, `tests/Mediator.Api.Tests/SessionServiceTests.cs` (new content)

- [ ] **Step 1: Write failing slug tests** (`SlugTests.cs`) — must mirror Python `safe_filename` (lowercase, ё→е, spaces/underscores→dash, strip non-word chars, collapse dashes):

```csharp
using Mediator.Api.Services;
using Xunit;

namespace Mediator.Api.Tests;

public class SlugTests
{
    [Theory]
    [InlineData("Уборка", "уборка")]
    [InlineData("Отпуск летом", "отпуск-летом")]
    [InlineData("Ёлка и ёжик", "елка-и-ежик")]
    [InlineData("Деньги!!! (опять)", "деньги-опять")]
    [InlineData("  weird   spacing  ", "weird-spacing")]
    [InlineData("!!!", "")]
    public void Make_NormalizesLikePythonSafeFilename(string input, string expected) =>
        Assert.Equal(expected, Slug.Make(input));
}
```

- [ ] **Step 2: Run:** `dotnet test --filter "FullyQualifiedName~SlugTests"` → FAIL.

- [ ] **Step 3: Write `Slug.cs`:**

```csharp
using System.Text.RegularExpressions;

namespace Mediator.Api.Services;

// C# port of mediator-ai's safe_filename (wiki_writer.py) MINUS the ".md"
// suffix: same normalization so the slug computed here matches what the AI
// service would compute. Keep the two in sync.
public static partial class Slug
{
    public static string Make(string raw)
    {
        var stem = raw.Trim().ToLowerInvariant().Replace("ё", "е");
        stem = WhitespaceUnderscore().Replace(stem, "-");
        stem = NonWord().Replace(stem, "");
        stem = MultiDash().Replace(stem, "-").Trim('-');
        return stem;
    }

    [GeneratedRegex(@"[\s_]+")] private static partial Regex WhitespaceUnderscore();
    [GeneratedRegex(@"[^\w\-]")] private static partial Regex NonWord();
    [GeneratedRegex(@"-{2,}")] private static partial Regex MultiDash();
}
```

Run slug tests → PASS.

- [ ] **Step 4: Write failing SessionService tests** (`SessionServiceTests.cs`, new content — the old file became `RoundServiceTests.cs` in A2):

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Mediator.Api.Tests;

public class SessionServiceTests
{
    private static AppDbContext Db() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(User a, User b, Contact c)> Pair(AppDbContext db)
    {
        var a = new User { EmailHash = Guid.NewGuid().ToString(), Name = "Ольга" };
        var b = new User { EmailHash = Guid.NewGuid().ToString(), Name = "Эдуард" };
        db.Users.AddRange(a, b);
        var c = new Contact
        {
            UserAId = a.Id, UserBId = b.Id, Status = ContactStatus.Active,
            InviteExpiresAt = DateTime.UtcNow,
        };
        db.Contacts.Add(c);
        await db.SaveChangesAsync();
        return (a, b, c);
    }

    [Fact]
    public async Task Create_MakesSessionRound1AndTwoNamedParticipants()
    {
        using var db = Db();
        var (a, b, c) = await Pair(db);
        var svc = new SessionService(db);

        var (session, round) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");

        Assert.Equal("Уборка", session.Topic);
        Assert.Equal("уборка", session.TopicSlug);
        Assert.Equal(SessionStatus.Active, session.Status);
        Assert.Equal(a.Id, session.CreatedById);
        Assert.Equal(1, round.RoundNumber);
        Assert.Equal(2, round.Participants.Count);
        Assert.Contains(round.Participants, p => p.UserId == a.Id && p.DisplayName == "Ольга");
        Assert.Contains(round.Participants, p => p.UserId == b.Id && p.DisplayName == "Эдуард");
    }

    [Fact]
    public async Task Create_DuplicateTopic_GetsSuffixedSlug()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);

        await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");
        var (second, _) = await svc.CreateSessionAsync(c.Id, a.Id, "уборка!");

        Assert.Equal("уборка-2", second.TopicSlug);
    }

    [Fact]
    public async Task Create_NotAMember_Throws()
    {
        using var db = Db();
        var (_, _, c) = await Pair(db);
        var outsider = new User { EmailHash = Guid.NewGuid().ToString() };
        db.Users.Add(outsider);
        await db.SaveChangesAsync();
        var svc = new SessionService(db);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.CreateSessionAsync(c.Id, outsider.Id, "Тема"));
        Assert.Equal("not_a_member", ex.Message);
    }

    [Fact]
    public async Task NextRound_AfterAgreed_IncrementsNumber()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);
        var (session, round1) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");
        round1.Status = RoundStatus.Agreed;
        await db.SaveChangesAsync();

        var round2 = await svc.CreateNextRoundAsync(session.Id, a.Id);

        Assert.Equal(2, round2.RoundNumber);
        Assert.Equal(2, round2.Participants.Count);
    }

    [Fact]
    public async Task NextRound_WhileRoundInProgress_Throws()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);
        var (session, _) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка"); // round 1 Waiting

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.CreateNextRoundAsync(session.Id, a.Id));
        Assert.Equal("round_in_progress", ex.Message);
    }

    [Fact]
    public async Task Resolve_WithFinishedRounds_Succeeds_ThenNoNewRounds()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);
        var (session, round1) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");
        round1.Status = RoundStatus.Agreed;
        await db.SaveChangesAsync();

        await svc.ResolveAsync(session.Id, a.Id);
        Assert.Equal(SessionStatus.Resolved,
            (await db.Sessions.FindAsync(session.Id))!.Status);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.CreateNextRoundAsync(session.Id, a.Id));
        Assert.Equal("session_resolved", ex.Message);
    }

    [Fact]
    public async Task Resolve_WhileRoundInProgress_Throws()
    {
        using var db = Db();
        var (a, _, c) = await Pair(db);
        var svc = new SessionService(db);
        var (session, _) = await svc.CreateSessionAsync(c.Id, a.Id, "Уборка");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.ResolveAsync(session.Id, a.Id));
        Assert.Equal("round_in_progress", ex.Message);
    }
}
```

- [ ] **Step 5: Run** → FAIL. **Step 6: Write `ISessionService.cs` + `SessionService.cs`:**

```csharp
using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface ISessionService
{
    Task<(Session Session, Round Round)> CreateSessionAsync(Guid contactId, Guid userId, string topic);
    Task<Round> CreateNextRoundAsync(Guid sessionId, Guid userId);
    Task ResolveAsync(Guid sessionId, Guid userId);
    Task<Session?> GetSessionForUserAsync(Guid sessionId, Guid userId);
}
```

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class SessionService : ISessionService
{
    private readonly AppDbContext _db;
    public SessionService(AppDbContext db) => _db = db;

    private static readonly RoundStatus[] InProgress =
        [RoundStatus.Waiting, RoundStatus.Synthesizing,
         RoundStatus.ReportsReady, RoundStatus.JointSession];

    public async Task<(Session Session, Round Round)> CreateSessionAsync(
        Guid contactId, Guid userId, string topic)
    {
        var contact = await _db.Contacts
            .Include(c => c.UserA).Include(c => c.UserB)
            .FirstOrDefaultAsync(c => c.Id == contactId &&
                c.Status == ContactStatus.Active &&
                (c.UserAId == userId || c.UserBId == userId));
        if (contact is null)
            throw new InvalidOperationException("not_a_member");

        // Slug uniqueness per contact: «уборка» again next month → «уборка-2».
        // Computed ONCE here and stored — the wiki folder name must never drift.
        var baseSlug = Slug.Make(topic);
        if (baseSlug.Length == 0) baseSlug = "тема";
        var taken = await _db.Sessions
            .Where(s => s.ContactId == contactId)
            .Select(s => s.TopicSlug)
            .ToListAsync();
        var slug = baseSlug;
        for (var n = 2; taken.Contains(slug); n++)
            slug = $"{baseSlug}-{n}";

        var session = new Session
        {
            ContactId = contactId,
            Topic = topic.Trim(),
            TopicSlug = slug,
            CreatedById = userId,
        };
        var round = NewRound(session, 1, contact);
        _db.Sessions.Add(session);
        _db.Rounds.Add(round);
        await _db.SaveChangesAsync();
        return (session, round);
    }

    public async Task<Round> CreateNextRoundAsync(Guid sessionId, Guid userId)
    {
        var session = await LoadMemberSessionAsync(sessionId, userId);
        if (session.Status == SessionStatus.Resolved)
            throw new InvalidOperationException("session_resolved");
        if (session.Rounds.Any(r => InProgress.Contains(r.Status)))
            throw new InvalidOperationException("round_in_progress");

        var number = session.Rounds.Count == 0
            ? 1 : session.Rounds.Max(r => r.RoundNumber) + 1;
        var round = NewRound(session, number, session.Contact);
        _db.Rounds.Add(round);
        await _db.SaveChangesAsync();
        return round;
    }

    public async Task ResolveAsync(Guid sessionId, Guid userId)
    {
        var session = await LoadMemberSessionAsync(sessionId, userId);
        if (session.Rounds.Any(r => InProgress.Contains(r.Status)))
            throw new InvalidOperationException("round_in_progress");
        session.Status = SessionStatus.Resolved;
        await _db.SaveChangesAsync();
    }

    public Task<Session?> GetSessionForUserAsync(Guid sessionId, Guid userId) =>
        _db.Sessions
            .Include(s => s.Contact)
            .Include(s => s.Rounds).ThenInclude(r => r.Participants)
            .FirstOrDefaultAsync(s => s.Id == sessionId &&
                (s.Contact.UserAId == userId || s.Contact.UserBId == userId));

    private async Task<Session> LoadMemberSessionAsync(Guid sessionId, Guid userId)
    {
        var session = await _db.Sessions
            .Include(s => s.Contact).ThenInclude(c => c.UserA)
            .Include(s => s.Contact).ThenInclude(c => c.UserB)
            .Include(s => s.Rounds)
            .FirstOrDefaultAsync(s => s.Id == sessionId &&
                (s.Contact.UserAId == userId || s.Contact.UserBId == userId));
        return session ?? throw new InvalidOperationException("not_a_member");
    }

    // Both participants are created up front with UserIds and profile names —
    // the partner's token exists immediately so "Присоединиться" works.
    private static Round NewRound(Session session, int number, Contact contact) =>
        new()
        {
            Session = session,
            RoundNumber = number,
            Participants =
            [
                new Participant { UserId = contact.UserAId, DisplayName = contact.UserA?.Name ?? "" },
                new Participant { UserId = contact.UserBId, DisplayName = contact.UserB?.Name ?? "" },
            ],
        };
}
```

- [ ] **Step 7: Run** `dotnet test --filter "FullyQualifiedName~SessionServiceTests"` → PASS.

- [ ] **Step 8: Rewrite `SessionsController.cs`** (new meaning) and add `RoundsController.cs`:

`SessionsController.cs`:

```csharp
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Authorize]
public class SessionsController : ControllerBase
{
    private readonly ISessionService _sessions;
    public SessionsController(ISessionService sessions) => _sessions = sessions;

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);

    [HttpPost("api/contacts/{contactId}/sessions")]
    public async Task<IActionResult> Create(Guid contactId, [FromBody] CreateSessionRequest req)
    {
        try
        {
            var (session, round) = await _sessions.CreateSessionAsync(contactId, UserId, req.Topic);
            var myToken = round.Participants.First(p => p.UserId == UserId).Token;
            return Ok(new { sessionId = session.Id, roundId = round.Id, myToken });
        }
        catch (InvalidOperationException)
        {
            return NotFound(new { error = "contact_not_found" });
        }
    }

    [HttpPost("api/sessions/{id}/rounds")]
    public async Task<IActionResult> NextRound(Guid id)
    {
        try
        {
            var round = await _sessions.CreateNextRoundAsync(id, UserId);
            var myToken = round.Participants.First(p => p.UserId == UserId).Token;
            return Ok(new { roundId = round.Id, roundNumber = round.RoundNumber, myToken });
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message switch
            {
                "round_in_progress" => Conflict(new { error = "round_in_progress" }),
                "session_resolved"  => Conflict(new { error = "session_resolved" }),
                _                   => NotFound(new { error = "session_not_found" }),
            };
        }
    }

    [HttpPost("api/sessions/{id}/resolve")]
    public async Task<IActionResult> Resolve(Guid id)
    {
        try
        {
            await _sessions.ResolveAsync(id, UserId);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message == "round_in_progress"
                ? Conflict(new { error = "round_in_progress" })
                : NotFound(new { error = "session_not_found" });
        }
    }

    [HttpGet("api/sessions/{id}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var session = await _sessions.GetSessionForUserAsync(id, UserId);
        if (session is null) return NotFound();
        return Ok(new
        {
            sessionId = session.Id,
            topic = session.Topic,
            status = session.Status.ToString(),
            rounds = session.Rounds.OrderBy(r => r.RoundNumber).Select(r => new
            {
                roundId = r.Id,
                roundNumber = r.RoundNumber,
                status = r.Status.ToString(),
                createdAt = r.CreatedAt,
                myToken = r.Participants
                    .Where(p => p.UserId == UserId)
                    .Select(p => (Guid?)p.Token).FirstOrDefault(),
            }),
        });
    }
}

public record CreateSessionRequest([Required, MaxLength(200)] string Topic);
```

`RoundsController.cs` (anonymous one-off + token info — replaces old SessionsController's `anonymous`/`{token}`/`{token}/name` endpoints; the authed `POST /api/sessions` and `GET /api/sessions` list die — the contact page supersedes them):

```csharp
using System.ComponentModel.DataAnnotations;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/rounds")]
public class RoundsController : ControllerBase
{
    private readonly IRoundService _rounds;
    public RoundsController(IRoundService rounds) => _rounds = rounds;

    [HttpPost("anonymous")]
    public async Task<IActionResult> CreateAnonymous()
    {
        var round = await _rounds.CreateAnonymousRoundAsync();
        var tokens = round.Participants.Select(p => p.Token).OrderBy(t => t).ToList();
        if (tokens.Count != 2)
            return StatusCode(500, "Round creation failed: unexpected participant count.");
        return Ok(new { roundId = round.Id, tokenA = tokens[0], tokenB = tokens[1] });
    }

    [HttpGet("{token}")]
    public async Task<IActionResult> Get(Guid token)
    {
        var p = await _rounds.GetParticipantByTokenAsync(token);
        if (p is null) return NotFound();
        return Ok(new
        {
            roundId = p.RoundId,
            token = p.Token,
            displayName = p.DisplayName,
            roundStatus = p.Round.Status.ToString(),
            isReady = p.IsReady,
        });
    }

    [HttpPut("{token}/name")]
    public async Task<IActionResult> SetName(Guid token, [FromBody] SetNameRequest req)
    {
        var found = await _rounds.SetDisplayNameAsync(token, req.DisplayName);
        return found ? NoContent() : NotFound();
    }
}

public record SetNameRequest([Required, MaxLength(100)] string DisplayName);
```

- [ ] **Step 9: Program.cs**: add `builder.Services.AddScoped<ISessionService, SessionService>();` (alongside `IRoundService`).

- [ ] **Step 10: Build:** `dotnet build` — remaining errors only in `BackgroundJobs`/`WikiController`/`AiGatewayService` (A6–A8) and `ReportsController` (results, A7).

---

### Task A6: Round results endpoint

**Files:**
- Modify: `src/Mediator.Api/Controllers/ReportsController.cs` (read it first; it already decrypts personal/shared/agreement per token)
- Test: `tests/Mediator.Api.Tests/RoundResultsTests.cs` — service-level coverage is already in RoundService; here, since controllers aren't integration-tested in this repo, the only NEW logic is the aggregate endpoint. Keep it thin so it needs no new test infrastructure.

- [ ] **Step 1: Add to `ReportsController`** (route lives under the existing token-scoped reports controller — no auth model change, token = capability):

```csharp
// GET /api/reports/{token}/results — everything the round produced, in one
// payload for the results page: MY report, shared report, closing, agreement.
// Available from ReportsReady onward (partial until Agreed).
[HttpGet("{token}/results")]
public async Task<IActionResult> GetResults(Guid token)
{
    var p = await _rounds.GetParticipantByTokenAsync(token);
    if (p is null) return NotFound();
    if (p.Round.Status is RoundStatus.Waiting or RoundStatus.Synthesizing or RoundStatus.Failed)
        return Conflict(new { error = "round_not_finished" });

    var shared = await _rounds.GetSharedOutputAsync(p.RoundId);
    var agreement = await _rounds.GetAgreementAsync(p.RoundId);

    return Ok(new
    {
        roundNumber = p.Round.RoundNumber,
        topic = p.Round.Session?.Topic,
        roundStatus = p.Round.Status.ToString(),
        personalReport = p.PersonalReportEncrypted is null
            ? null : _enc.Decrypt(p.PersonalReportEncrypted),
        sharedReport = shared is null ? null : _enc.Decrypt(shared.SharedReportEncrypted),
        closing = agreement?.AgreementType == "closing" ? agreement.Text : null,
        agreement = agreement?.AgreementType != "closing" ? agreement?.Text : null,
    });
}
```

Match the controller's existing field names (`_rounds`, `_enc`) — adjust to what A2's rename produced. The personal report is **the token owner's own** — `p.PersonalReportEncrypted` guarantees that by construction.

- [ ] **Step 2: Build:** `dotnet build` (errors only in A7/A8 files remain). Commit checkpoint NOT yet — A7 next.

---

### Task A7: BackgroundJobs + AiGatewayService — new wiki contract

**Files:**
- Modify: `src/Mediator.Api/Services/IAiGatewayService.cs`, `AiGatewayService.cs`
- Modify: `src/Mediator.Api/Services/BackgroundJobs.cs`
- Test: `tests/Mediator.Api.Tests/BackgroundJobsTests.cs` (adjust to renames + new args)

- [ ] **Step 1: AiGatewayService signatures.** In `IAiGatewayService` + `AiGatewayService`:

```csharp
Task<WikiContextResult> GetWikiContextAsync(Guid userId, Guid? contactId, string sessionSlug);

Task UpdateSessionWikiAsync(Guid contactId, string sessionSlug, string sessionTopic,
    int roundNumber,
    IEnumerable<(Guid UserId, string DisplayName, string PersonalSummary)> participants,
    string sharedReport, string nameA, string nameB);
```

Bodies — `GetWikiContextAsync` posts:

```csharp
var body = JsonSerializer.Serialize(new
{
    user_id = userId.ToString(),
    contact_id = contactId?.ToString() ?? "",
    session_slug = sessionSlug,
});
```

`UpdateSessionWikiAsync` posts:

```csharp
var body = JsonSerializer.Serialize(new
{
    contact_id = contactId.ToString(),
    session_slug = sessionSlug,
    session_topic = sessionTopic,
    round_number = roundNumber,
    participants = participants.Select(p => new
    {
        user_id = p.UserId.ToString(),
        display_name = p.DisplayName,
        personal_summary = p.PersonalSummary,
    }),
    shared_report = sharedReport,
    name_a = nameA,
    name_b = nameB,
});
```

(endpoint paths `/wiki/context`, `/wiki/update-session` unchanged — Plan B changes the Python side in the same deploy).

- [ ] **Step 2: BackgroundJobs.** Apply renames (`_db.Sessions`→`_db.Rounds`, `SessionStatus`→`RoundStatus`, method params `sessionId`→`roundId`, log wording "round"), then the structural changes:

`UpdateSessionWikiAsync(Guid roundId)` — eligibility & call become:

```csharp
var round = await _db.Rounds
    .Include(r => r.Session).ThenInclude(s => s!.Contact)
    .Include(r => r.Participants)
    .Include(r => r.SharedOutput)
    .FirstOrDefaultAsync(r => r.Id == roundId);
// ... null check as before ...
var parts = round.Participants.OrderBy(p => p.Token).ToList();
if (round.Session is null || parts.Count < 2 ||
    !parts[0].UserId.HasValue || !parts[1].UserId.HasValue ||
    round.SharedOutput is null ||
    parts[0].PersonalReportEncrypted is null || parts[1].PersonalReportEncrypted is null)
{
    _log.LogInformation("wiki update: round {RoundId} not eligible (anonymous or incomplete) — skipping", roundId);
    return;
}
// decrypt as before, then:
await _ai.UpdateSessionWikiAsync(
    round.Session.ContactId, round.Session.TopicSlug, round.Session.Topic,
    round.RoundNumber,
    new[]
    {
        (parts[0].UserId!.Value, parts[0].DisplayName, reportA),
        (parts[1].UserId!.Value, parts[1].DisplayName, reportB),
    },
    shared, parts[0].DisplayName, parts[1].DisplayName);
```

`RebuildWikiAsync(Guid userId, PerformContext? context)` — replay across ALL contacts (persona accumulates from all of them; see spec "Rebuild stays user-scoped"):

```csharp
var rounds = await _db.Rounds
    .Include(r => r.Session).ThenInclude(s => s!.Contact)
    .Include(r => r.Participants).ThenInclude(p => p.User)
    .Include(r => r.SharedOutput)
    .Where(r => r.SessionId != null &&
                r.Participants.Any(p => p.UserId == userId) &&
                (r.Status == RoundStatus.ReportsReady ||
                 r.Status == RoundStatus.JointSession ||
                 r.Status == RoundStatus.Agreed))
    .OrderBy(r => r.Session!.CreatedAt).ThenBy(r => r.RoundNumber)
    .ToListAsync();
```

Wipe block: user dirs as before (all distinct participant UserIds); project dirs from `rounds.Select(r => r.Session!.ContactId).Distinct()` → `Path.Combine(_wikiBasePath, "projects", contactId.ToString())`. Replay loop calls the new `_ai.UpdateSessionWikiAsync(contactId, slug, topic, roundNumber, …)` exactly as in UpdateSessionWikiAsync above. Progress params unchanged (total = rounds.Count).

`RunSynthesisAsync`: the follow-on enqueue condition `session.RelationshipId.HasValue` → `round.SessionId.HasValue`.

- [ ] **Step 3: Fix `BackgroundJobsTests.cs`** for renames + new AiGateway signature (the fake/mock gateway's `UpdateSessionWikiAsync` gains the new parameters; assertions on relationshipId become contactId/slug/topic).

- [ ] **Step 4: Build + run:** `dotnet test --filter "FullyQualifiedName~BackgroundJobsTests"` → PASS.

---

### Task A8: WikiController contact-scoped + WikiVaultBuilder contract

**Files:**
- Modify: `src/Mediator.Api/Controllers/WikiController.cs`
- Modify: `src/Mediator.Api/Services/WikiVaultBuilder.cs:48` (`раунды/` → `сессии/`)
- Test: `tests/Mediator.Api.Tests/WikiVaultBuilderTests.cs`

- [ ] **Step 1: WikiVaultBuilder failing test update** — in `WikiVaultBuilderTests.cs`, change round-collection fixtures from `раунды/раунд-01.md` to `сессии/уборка/уборка-раунд-01.md` and expect `_index.md` to contain `[[уборка-раунд-01]]`. Run → FAIL.

- [ ] **Step 2: WikiVaultBuilder change** — in `AddDirectory`:

```csharp
if (roundNames is not null && rel.StartsWith("сессии/"))
    roundNames.Add(Path.GetFileNameWithoutExtension(rel));
```

(CROSS-SERVICE CONTRACT: must match `api.py`'s round folder `сессии/{slug}` from Plan B — change together.) Run → PASS.

- [ ] **Step 3: Rewrite WikiController endpoints:**

- `GET api/wiki/profile/download` — unchanged (persona-only, user scope).
- `POST api/wiki/rebuild` — stays user-scoped; the candidate count query becomes rounds-based:

```csharp
var total = await _db.Rounds.CountAsync(r =>
    r.SessionId != null &&
    r.Participants.Any(p => p.UserId == UserId) &&
    (r.Status == RoundStatus.ReportsReady ||
     r.Status == RoundStatus.JointSession ||
     r.Status == RoundStatus.Agreed));
```

- **Replace** `GET api/wiki/download`, `GET api/wiki/project/download`, `GET api/wiki/status` with contact-scoped versions (membership check first):

```csharp
[HttpGet("/api/contacts/{contactId}/wiki/status")]
public async Task<IActionResult> Status(Guid contactId)
{
    if (!await IsMemberAsync(contactId)) return NotFound();
    var (rebuilding, done, total) = GetRebuildState();
    var personaDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
    var projectDir = Path.Combine(_wikiBasePath, "projects", contactId.ToString());
    var hasWiki = !rebuilding &&
        (Directory.Exists(personaDir) || Directory.Exists(projectDir));
    return Ok(new { rebuilding, progressDone = done, progressTotal = total, hasWiki });
}

[HttpGet("/api/contacts/{contactId}/wiki/download")]
public async Task<IActionResult> DownloadUnifiedVault(Guid contactId)
{
    if (!await IsMemberAsync(contactId)) return NotFound();
    if (GetRebuildState().Active)
        return Conflict(new { error = "rebuild_in_progress" });

    var personaDir = Path.Combine(_wikiBasePath, "users", UserId.ToString());
    var hasPersona = Directory.Exists(personaDir);
    var projectDir = Path.Combine(_wikiBasePath, "projects", contactId.ToString());
    var hasProject = Directory.Exists(projectDir);

    if (!hasPersona && !hasProject)
        return NotFound(new { error = "No wiki yet — complete a round first." });

    var ms = WikiVaultBuilder.Build(hasPersona ? personaDir : null,
                                    hasProject ? projectDir : null);
    return File(ms, "application/zip", "my-wiki.zip");
}

private Task<bool> IsMemberAsync(Guid contactId) =>
    _db.Contacts.AnyAsync(c => c.Id == contactId &&
        (c.UserAId == UserId || c.UserBId == UserId));
```

- **Delete** `ResolveSessionsDirAsync` entirely (the contact is permanent — the dir is deterministic). `GetRebuildState` stays as-is. The controller's `IRelationshipService` dependency goes away.

- [ ] **Step 4: Full build + suite:** `dotnet build && dotnet test` → all green (rename fallout in remaining test files fixed as encountered: identifier table from A2).

- [ ] **Step 5: Commit:**

```bash
git add -A
git commit -m "feat(api): contacts/sessions/rounds remodel — contact invites, topic sessions, per-session rounds"
```

---

### Task A9: Clean-start migration

**Files:**
- Create: `src/Mediator.Api/Data/Migrations/<timestamp>_ContactsSessionsRounds.cs` (generated)

- [ ] **Step 1: Generate:**

```bash
cd src/Mediator.Api
dotnet ef migrations add ContactsSessionsRounds
```

- [ ] **Step 2: Inspect the generated migration.** EF will try to RENAME/ALTER the old tables. We want DROP + CREATE (clean start, fake data). Replace the generated `Up` body's rename/alter logic with explicit drops first:

```csharp
// Clean start (spec: prod data is fake). Order respects FKs.
migrationBuilder.DropTable(name: "Agreements");
migrationBuilder.DropTable(name: "JointMessages");
migrationBuilder.DropTable(name: "SharedOutputs");
migrationBuilder.DropTable(name: "Participants");
migrationBuilder.DropTable(name: "Sessions");
migrationBuilder.DropTable(name: "Relationships");
```

then keep ONLY the generated `CreateTable` calls for `Contacts`, `Sessions`, `Rounds`, `Participants`, `SharedOutputs`, `JointMessages`, `Agreements` and their indexes. If the scaffolder produced `RenameTable`/`AddColumn` operations instead, delete them and hand-write the `CreateTable` ops by copying the column lists from the scaffolder's model snapshot diff. `Down` may throw `NotSupportedException("Clean-start migration — no downgrade.")`.

- [ ] **Step 3: Verify against local Postgres** (if available) or rely on CI/deploy:

```bash
dotnet ef migrations script | tail -50   # eyeball: drops then creates
dotnet build && dotnet test              # InMemory suite unaffected
```

- [ ] **Step 4: Commit:**

```bash
git add -A
git commit -m "feat(api): clean-start migration — drop relationship-era tables, create contacts/sessions/rounds"
```

**Post-deploy manual step (note for the deploy checklist, not code):** wipe wiki dirs on the prod volume: `rm -rf /data/wikis/users/* /data/wikis/projects/*`.

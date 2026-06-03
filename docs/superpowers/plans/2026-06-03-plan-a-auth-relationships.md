# Auth & Relationships Implementation Plan (Plan A of 3)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add magic link auth, user accounts, and relationship (couple) management to `mediator-api`.

**Architecture:** New `User`, `MagicLinkToken`, `RefreshToken`, `Relationship` tables in PostgreSQL. JWT-based auth: 1h access token (JSON body) + 7-day refresh token (httpOnly cookie, hash stored in DB). Magic link: email hash lookup → token emailed → verify → issue JWT pair.

**Tech Stack:** .NET 8, EF Core + Npgsql, xUnit + SQLite in-memory, Resend HTTP API for email

**Depends on:** nothing — this is the foundation for Plans B and C

---

### Task 1: New and modified models

**Files:**
- Create: `mediator-api/src/Mediator.Api/Models/User.cs`
- Create: `mediator-api/src/Mediator.Api/Models/MagicLinkToken.cs`
- Create: `mediator-api/src/Mediator.Api/Models/RefreshToken.cs`
- Create: `mediator-api/src/Mediator.Api/Models/Relationship.cs`
- Modify: `mediator-api/src/Mediator.Api/Models/Session.cs`
- Modify: `mediator-api/src/Mediator.Api/Models/Participant.cs`

- [ ] Create `User.cs`:

```csharp
namespace Mediator.Api.Models;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string EmailHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
```

- [ ] Create `MagicLinkToken.cs`:

```csharp
namespace Mediator.Api.Models;

public class MagicLinkToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserEmail { get; set; } = string.Empty;
    public Guid Token { get; set; } = Guid.NewGuid();
    public DateTime ExpiresAt { get; set; }
    public bool Used { get; set; } = false;
}
```

- [ ] Create `RefreshToken.cs`:

```csharp
namespace Mediator.Api.Models;

public class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
```

- [ ] Create `Relationship.cs`:

```csharp
namespace Mediator.Api.Models;

public enum RelationshipStatus { Pending, Active, Archived }

public class Relationship
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InitiatorId { get; set; }
    public User Initiator { get; set; } = null!;
    public Guid? PartnerId { get; set; }
    public User? Partner { get; set; }
    public Guid InviteToken { get; set; } = Guid.NewGuid();
    public DateTime InviteExpiresAt { get; set; }
    public RelationshipStatus Status { get; set; } = RelationshipStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Session> Sessions { get; set; } = new List<Session>();
}
```

- [ ] Modify `Session.cs` — add nullable relationship link:

```csharp
namespace Mediator.Api.Models;

public enum SessionStatus { Waiting, Synthesizing, ReportsReady, JointSession, Agreed, Failed }

public class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public SessionStatus Status { get; set; } = SessionStatus.Waiting;
    public int RoundNumber { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? RelationshipId { get; set; }
    public Relationship? Relationship { get; set; }
    public ICollection<Participant> Participants { get; set; } = new List<Participant>();
    public SharedOutput? SharedOutput { get; set; }
}
```

- [ ] Modify `Participant.cs` — add nullable user link:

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
    public bool CoachingComplete { get; set; } = false;
    public bool IsInJointSession { get; set; } = false;
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public Session Session { get; set; } = null!;
}
```

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Models/
git commit -m "feat(api): add User, MagicLinkToken, RefreshToken, Relationship models"
```

---

### Task 2: AppDbContext + migration

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Data/AppDbContext.cs`

- [ ] Add new DbSets and configure relationships in `AppDbContext.cs`:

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
    public DbSet<User> Users => Set<User>();
    public DbSet<MagicLinkToken> MagicLinkTokens => Set<MagicLinkToken>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Relationship> Relationships => Set<Relationship>();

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

        modelBuilder.Entity<Agreement>()
            .HasIndex(a => a.SessionId).IsUnique();

        modelBuilder.Entity<User>()
            .HasIndex(u => u.EmailHash).IsUnique();

        modelBuilder.Entity<Relationship>()
            .Property(r => r.Status)
            .HasConversion<string>();

        modelBuilder.Entity<Relationship>()
            .HasIndex(r => r.InviteToken).IsUnique();

        modelBuilder.Entity<Relationship>()
            .HasOne(r => r.Initiator)
            .WithMany()
            .HasForeignKey(r => r.InitiatorId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Relationship>()
            .HasOne(r => r.Partner)
            .WithMany()
            .HasForeignKey(r => r.PartnerId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<RefreshToken>()
            .HasOne(rt => rt.User)
            .WithMany()
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
```

- [ ] Generate migration (run from the `mediator-api/` directory):

```bash
cd mediator-api
dotnet ef migrations add AddAuthAndRelationships \
  --project src/Mediator.Api \
  --startup-project src/Mediator.Api
```

- [ ] Verify the generated migration file exists under `src/Mediator.Api/Data/Migrations/` and contains `CreateTable` for `Users`, `Relationships`, `MagicLinkTokens`, `RefreshTokens`, and `AddColumn` for `Sessions.RelationshipId` and `Participants.UserId`.

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Data/ mediator-api/src/Mediator.Api/Models/
git commit -m "feat(api): update AppDbContext + migration for auth and relationships"
```

---

### Task 3: UserService

**Files:**
- Create: `mediator-api/src/Mediator.Api/Services/IUserService.cs`
- Create: `mediator-api/src/Mediator.Api/Services/UserService.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/UserServiceTests.cs`

- [ ] Write failing tests in `UserServiceTests.cs`:

```csharp
using System.Security.Cryptography;
using System.Text;
using Mediator.Api.Data;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class UserServiceTests
{
    private static AppDbContext MakeDb()
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public async Task FindOrCreate_NewEmail_CreatesUser()
    {
        using var db = MakeDb();
        var sut = new UserService(db);
        var user = await sut.FindOrCreateAsync("Test@Example.com");
        Assert.NotEqual(Guid.Empty, user.Id);
    }

    [Fact]
    public async Task FindOrCreate_SameEmailTwice_ReturnsSameUser()
    {
        using var db = MakeDb();
        var sut = new UserService(db);
        var a = await sut.FindOrCreateAsync("user@example.com");
        var b = await sut.FindOrCreateAsync("USER@EXAMPLE.COM");
        Assert.Equal(a.Id, b.Id);
    }

    [Fact]
    public async Task FindOrCreate_StoresHash_NotPlaintext()
    {
        using var db = MakeDb();
        var sut = new UserService(db);
        await sut.FindOrCreateAsync("secret@example.com");
        var stored = await db.Users.FirstAsync();
        Assert.DoesNotContain("secret", stored.EmailHash);
    }

    [Fact]
    public async Task FindById_ExistingUser_ReturnsUser()
    {
        using var db = MakeDb();
        var sut = new UserService(db);
        var created = await sut.FindOrCreateAsync("a@b.com");
        var found = await sut.FindByIdAsync(created.Id);
        Assert.NotNull(found);
        Assert.Equal(created.Id, found.Id);
    }
}
```

- [ ] Run tests to confirm they fail:

```bash
cd mediator-api
dotnet test tests/Mediator.Api.Tests/ --filter "UserService" -v
```

Expected: compilation error (UserService not defined)

- [ ] Create `IUserService.cs`:

```csharp
using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IUserService
{
    Task<User> FindOrCreateAsync(string email);
    Task<User?> FindByIdAsync(Guid id);
}
```

- [ ] Create `UserService.cs`:

```csharp
using System.Security.Cryptography;
using System.Text;
using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class UserService : IUserService
{
    private readonly AppDbContext _db;
    public UserService(AppDbContext db) => _db = db;

    public async Task<User> FindOrCreateAsync(string email)
    {
        var hash = HashEmail(email);
        var existing = await _db.Users.FirstOrDefaultAsync(u => u.EmailHash == hash);
        if (existing is not null) return existing;
        var user = new User { EmailHash = hash };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    public Task<User?> FindByIdAsync(Guid id) =>
        _db.Users.FirstOrDefaultAsync(u => u.Id == id);

    internal static string HashEmail(string email) =>
        Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant())));
}
```

- [ ] Run tests to confirm they pass:

```bash
cd mediator-api
dotnet test tests/Mediator.Api.Tests/ --filter "UserService" -v
```

Expected: 4 tests PASS

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Services/ mediator-api/tests/
git commit -m "feat(api): add UserService with email hash lookup"
```

---

### Task 4: EmailService (Resend)

**Files:**
- Create: `mediator-api/src/Mediator.Api/Services/IEmailService.cs`
- Create: `mediator-api/src/Mediator.Api/Services/ResendEmailService.cs`

- [ ] Create `IEmailService.cs`:

```csharp
namespace Mediator.Api.Services;

public interface IEmailService
{
    Task SendMagicLinkAsync(string toEmail, string magicLinkUrl);
}
```

- [ ] Create `ResendEmailService.cs`:

```csharp
using System.Text;
using System.Text.Json;

namespace Mediator.Api.Services;

public class ResendEmailService : IEmailService
{
    private readonly HttpClient _http;
    private readonly string _fromAddress;

    public ResendEmailService(HttpClient http, IConfiguration config)
    {
        _http = http;
        _fromAddress = config["Email:From"] ?? "noreply@example.com";
    }

    public async Task SendMagicLinkAsync(string toEmail, string magicLinkUrl)
    {
        var payload = new
        {
            from = _fromAddress,
            to = new[] { toEmail },
            subject = "Your sign-in link",
            html = $"<p>Click to sign in (link expires in 15 minutes):</p><p><a href=\"{magicLinkUrl}\">{magicLinkUrl}</a></p>"
        };
        var content = new StringContent(
            JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        var response = await _http.PostAsync("https://api.resend.com/emails", content);
        response.EnsureSuccessStatusCode();
    }
}
```

- [ ] Add to `appsettings.json`:

```json
"Email": {
  "From": "noreply@yourdomain.com"
}
```

Note: `RESEND_API_KEY` is set as an env var on Coolify. The `HttpClient` base address and API key header are wired in Program.cs (next task).

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Services/
git commit -m "feat(api): add ResendEmailService for magic link emails"
```

---

### Task 5: MagicLinkService

**Files:**
- Create: `mediator-api/src/Mediator.Api/Services/IMagicLinkService.cs`
- Create: `mediator-api/src/Mediator.Api/Services/MagicLinkService.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/MagicLinkServiceTests.cs`

- [ ] Write failing tests in `MagicLinkServiceTests.cs`:

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace Mediator.Api.Tests;

public class MagicLinkServiceTests
{
    private static AppDbContext MakeDb()
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public async Task Create_StoresTokenWithExpiry()
    {
        using var db = MakeDb();
        var email = Mock.Of<IEmailService>();
        var users = new UserService(db);
        var sut = new MagicLinkService(db, users, email, "https://app.test");
        await sut.CreateAndSendAsync("user@test.com");
        Assert.Equal(1, await db.MagicLinkTokens.CountAsync());
        var token = await db.MagicLinkTokens.FirstAsync();
        Assert.True(token.ExpiresAt > DateTime.UtcNow);
        Assert.False(token.Used);
    }

    [Fact]
    public async Task Create_DeletesPlaintextEmailAfterUse()
    {
        using var db = MakeDb();
        var email = Mock.Of<IEmailService>();
        var users = new UserService(db);
        var sut = new MagicLinkService(db, users, email, "https://app.test");
        await sut.CreateAndSendAsync("user@test.com");
        var token = await db.MagicLinkTokens.FirstAsync();
        var user = await sut.VerifyAsync(token.Token);
        Assert.NotNull(user);
        var stored = await db.MagicLinkTokens.FirstAsync(t => t.Id == token.Id);
        Assert.Equal(string.Empty, stored.UserEmail);
        Assert.True(stored.Used);
    }

    [Fact]
    public async Task Verify_ExpiredToken_ReturnsNull()
    {
        using var db = MakeDb();
        var email = Mock.Of<IEmailService>();
        var users = new UserService(db);
        var sut = new MagicLinkService(db, users, email, "https://app.test");
        var expiredToken = new MagicLinkToken
        {
            UserEmail = "user@test.com",
            ExpiresAt = DateTime.UtcNow.AddMinutes(-1),
        };
        db.MagicLinkTokens.Add(expiredToken);
        await db.SaveChangesAsync();
        Assert.Null(await sut.VerifyAsync(expiredToken.Token));
    }

    [Fact]
    public async Task Verify_UsedToken_ReturnsNull()
    {
        using var db = MakeDb();
        var email = Mock.Of<IEmailService>();
        var users = new UserService(db);
        var sut = new MagicLinkService(db, users, email, "https://app.test");
        var usedToken = new MagicLinkToken
        {
            UserEmail = "user@test.com",
            ExpiresAt = DateTime.UtcNow.AddMinutes(15),
            Used = true,
        };
        db.MagicLinkTokens.Add(usedToken);
        await db.SaveChangesAsync();
        Assert.Null(await sut.VerifyAsync(usedToken.Token));
    }
}
```

- [ ] Run tests to confirm they fail:

```bash
cd mediator-api
dotnet test tests/Mediator.Api.Tests/ --filter "MagicLink" -v
```

Expected: compilation error

- [ ] Create `IMagicLinkService.cs`:

```csharp
using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IMagicLinkService
{
    Task CreateAndSendAsync(string email);
    Task<User?> VerifyAsync(Guid token);
}
```

- [ ] Create `MagicLinkService.cs`:

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class MagicLinkService : IMagicLinkService
{
    private readonly AppDbContext _db;
    private readonly IUserService _users;
    private readonly IEmailService _email;
    private readonly string _appBaseUrl;

    public MagicLinkService(AppDbContext db, IUserService users, IEmailService email,
        string appBaseUrl)
    {
        _db = db; _users = users; _email = email; _appBaseUrl = appBaseUrl;
    }

    public async Task CreateAndSendAsync(string email)
    {
        await _users.FindOrCreateAsync(email);
        var magicToken = new MagicLinkToken
        {
            UserEmail = email.Trim(),
            ExpiresAt = DateTime.UtcNow.AddMinutes(15),
        };
        _db.MagicLinkTokens.Add(magicToken);
        await _db.SaveChangesAsync();
        var url = $"{_appBaseUrl}/auth/magic?token={magicToken.Token}";
        await _email.SendMagicLinkAsync(email.Trim(), url);
    }

    public async Task<User?> VerifyAsync(Guid token)
    {
        var record = await _db.MagicLinkTokens
            .FirstOrDefaultAsync(t => t.Token == token && !t.Used && t.ExpiresAt > DateTime.UtcNow);
        if (record is null) return null;
        var user = await _users.FindOrCreateAsync(record.UserEmail);
        record.Used = true;
        record.UserEmail = string.Empty;
        await _db.SaveChangesAsync();
        return user;
    }
}
```

- [ ] Run tests to confirm they pass:

```bash
cd mediator-api
dotnet test tests/Mediator.Api.Tests/ --filter "MagicLink" -v
```

Expected: 4 tests PASS

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Services/ mediator-api/tests/
git commit -m "feat(api): add MagicLinkService — create, send, verify flow"
```

---

### Task 6: JwtService + RefreshTokenService

**Files:**
- Create: `mediator-api/src/Mediator.Api/Services/IJwtService.cs`
- Create: `mediator-api/src/Mediator.Api/Services/JwtService.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/JwtServiceTests.cs`

- [ ] Add NuGet package:

```bash
cd mediator-api
dotnet add src/Mediator.Api package Microsoft.AspNetCore.Authentication.JwtBearer
```

- [ ] Write failing tests in `JwtServiceTests.cs`:

```csharp
using Mediator.Api.Services;

namespace Mediator.Api.Tests;

public class JwtServiceTests
{
    private static JwtService MakeSut() =>
        new("super-secret-key-at-least-32-chars!!", "mediator-api", "mediator-web", 60);

    [Fact]
    public void Issue_ReturnsNonEmptyToken()
    {
        var token = MakeSut().IssueAccessToken(Guid.NewGuid());
        Assert.NotEmpty(token);
    }

    [Fact]
    public void Validate_ValidToken_ReturnsUserId()
    {
        var sut = MakeSut();
        var userId = Guid.NewGuid();
        var token = sut.IssueAccessToken(userId);
        var result = sut.ValidateAccessToken(token);
        Assert.Equal(userId, result);
    }

    [Fact]
    public void Validate_InvalidToken_ReturnsNull()
    {
        var sut = MakeSut();
        Assert.Null(sut.ValidateAccessToken("not-a-token"));
    }
}
```

- [ ] Run tests to confirm they fail.

- [ ] Create `IJwtService.cs`:

```csharp
namespace Mediator.Api.Services;

public interface IJwtService
{
    string IssueAccessToken(Guid userId);
    Guid? ValidateAccessToken(string token);
    string IssueRefreshToken();
    string HashToken(string token);
}
```

- [ ] Create `JwtService.cs`:

```csharp
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Mediator.Api.Services;

public class JwtService : IJwtService
{
    private readonly SymmetricSecurityKey _key;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _expiryMinutes;

    public JwtService(string secret, string issuer, string audience, int expiryMinutes)
    {
        _key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        _issuer = issuer;
        _audience = audience;
        _expiryMinutes = expiryMinutes;
    }

    public string IssueAccessToken(Guid userId)
    {
        var creds = new SigningCredentials(_key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: [new Claim(JwtRegisteredClaimNames.Sub, userId.ToString())],
            expires: DateTime.UtcNow.AddMinutes(_expiryMinutes),
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public Guid? ValidateAccessToken(string token)
    {
        var handler = new JwtSecurityTokenHandler();
        try
        {
            var principal = handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = _key,
                ValidateIssuer = true,
                ValidIssuer = _issuer,
                ValidateAudience = true,
                ValidAudience = _audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero,
            }, out _);
            var sub = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            return Guid.TryParse(sub, out var id) ? id : null;
        }
        catch { return null; }
    }

    public string IssueRefreshToken() => Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

    public string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
```

- [ ] Run tests to confirm they pass:

```bash
cd mediator-api
dotnet test tests/Mediator.Api.Tests/ --filter "JwtService" -v
```

Expected: 3 tests PASS

- [ ] Add `appsettings.json` JWT section (do not commit actual secrets — use env vars on Coolify):

```json
"Jwt": {
  "Key": "REPLACE_WITH_ENV_VAR_JWT_KEY",
  "Issuer": "mediator-api",
  "Audience": "mediator-web",
  "ExpiryMinutes": 60
}
```

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Services/ mediator-api/tests/ mediator-api/src/Mediator.Api/appsettings.json
git commit -m "feat(api): add JwtService — issue and validate access tokens"
```

---

### Task 7: RefreshTokenService

**Files:**
- Create: `mediator-api/src/Mediator.Api/Services/IRefreshTokenService.cs`
- Create: `mediator-api/src/Mediator.Api/Services/RefreshTokenService.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/RefreshTokenServiceTests.cs`

- [ ] Write failing tests in `RefreshTokenServiceTests.cs`:

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class RefreshTokenServiceTests
{
    private static AppDbContext MakeDb()
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        return db;
    }

    private static async Task<User> SeedUserAsync(AppDbContext db)
    {
        var user = new User { EmailHash = "abc" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Create_StoresHashedToken()
    {
        using var db = MakeDb();
        var jwt = new JwtService("super-secret-key-at-least-32-chars!!", "i", "a", 60);
        var sut = new RefreshTokenService(db, jwt);
        var user = await SeedUserAsync(db);
        var raw = await sut.CreateAsync(user.Id);
        Assert.NotEmpty(raw);
        var stored = await db.RefreshTokens.FirstAsync();
        Assert.NotEqual(raw, stored.TokenHash);
    }

    [Fact]
    public async Task ValidateAndRotate_ValidToken_ReturnsUserAndNewToken()
    {
        using var db = MakeDb();
        var jwt = new JwtService("super-secret-key-at-least-32-chars!!", "i", "a", 60);
        var sut = new RefreshTokenService(db, jwt);
        var user = await SeedUserAsync(db);
        var raw = await sut.CreateAsync(user.Id);
        var (returnedUser, newToken) = await sut.ValidateAndRotateAsync(raw);
        Assert.NotNull(returnedUser);
        Assert.NotEqual(raw, newToken);
        Assert.Equal(1, await db.RefreshTokens.CountAsync());
    }

    [Fact]
    public async Task ValidateAndRotate_InvalidToken_ReturnsNull()
    {
        using var db = MakeDb();
        var jwt = new JwtService("super-secret-key-at-least-32-chars!!", "i", "a", 60);
        var sut = new RefreshTokenService(db, jwt);
        var (user, _) = await sut.ValidateAndRotateAsync("bad-token");
        Assert.Null(user);
    }

    [Fact]
    public async Task Invalidate_RemovesToken()
    {
        using var db = MakeDb();
        var jwt = new JwtService("super-secret-key-at-least-32-chars!!", "i", "a", 60);
        var sut = new RefreshTokenService(db, jwt);
        var user = await SeedUserAsync(db);
        var raw = await sut.CreateAsync(user.Id);
        await sut.InvalidateAsync(raw);
        Assert.Equal(0, await db.RefreshTokens.CountAsync());
    }
}
```

- [ ] Create `IRefreshTokenService.cs`:

```csharp
using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IRefreshTokenService
{
    Task<string> CreateAsync(Guid userId);
    Task<(User? user, string newToken)> ValidateAndRotateAsync(string rawToken);
    Task InvalidateAsync(string rawToken);
}
```

- [ ] Create `RefreshTokenService.cs`:

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class RefreshTokenService : IRefreshTokenService
{
    private readonly AppDbContext _db;
    private readonly IJwtService _jwt;

    public RefreshTokenService(AppDbContext db, IJwtService jwt) { _db = db; _jwt = jwt; }

    public async Task<string> CreateAsync(Guid userId)
    {
        var raw = _jwt.IssueRefreshToken();
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            TokenHash = _jwt.HashToken(raw),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
        });
        await _db.SaveChangesAsync();
        return raw;
    }

    public async Task<(User? user, string newToken)> ValidateAndRotateAsync(string rawToken)
    {
        var hash = _jwt.HashToken(rawToken);
        var record = await _db.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == hash && rt.ExpiresAt > DateTime.UtcNow);
        if (record is null) return (null, string.Empty);
        var user = record.User;
        _db.RefreshTokens.Remove(record);
        var newRaw = _jwt.IssueRefreshToken();
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _jwt.HashToken(newRaw),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
        });
        await _db.SaveChangesAsync();
        return (user, newRaw);
    }

    public async Task InvalidateAsync(string rawToken)
    {
        var hash = _jwt.HashToken(rawToken);
        await _db.RefreshTokens.Where(rt => rt.TokenHash == hash).ExecuteDeleteAsync();
    }
}
```

- [ ] Run tests:

```bash
cd mediator-api
dotnet test tests/Mediator.Api.Tests/ --filter "RefreshToken" -v
```

Expected: 4 tests PASS

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Services/ mediator-api/tests/
git commit -m "feat(api): add RefreshTokenService — issue, rotate, invalidate"
```

---

### Task 8: AuthController + Program.cs wiring

**Files:**
- Create: `mediator-api/src/Mediator.Api/Controllers/AuthController.cs`
- Modify: `mediator-api/src/Mediator.Api/Program.cs`

- [ ] Create `AuthController.cs`:

```csharp
using System.ComponentModel.DataAnnotations;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IMagicLinkService _magicLinks;
    private readonly IJwtService _jwt;
    private readonly IRefreshTokenService _refreshTokens;

    public AuthController(IMagicLinkService magicLinks, IJwtService jwt,
        IRefreshTokenService refreshTokens)
    {
        _magicLinks = magicLinks; _jwt = jwt; _refreshTokens = refreshTokens;
    }

    [HttpPost("magic-link")]
    public async Task<IActionResult> RequestMagicLink([FromBody] MagicLinkRequest req)
    {
        await _magicLinks.CreateAndSendAsync(req.Email);
        return Ok(new { message = "Check your email for a sign-in link." });
    }

    [HttpGet("magic")]
    public async Task<IActionResult> VerifyMagicLink([FromQuery] Guid token)
    {
        var user = await _magicLinks.VerifyAsync(token);
        if (user is null) return BadRequest(new { error = "Invalid or expired link." });
        var accessToken = _jwt.IssueAccessToken(user.Id);
        var refreshRaw = await _refreshTokens.CreateAsync(user.Id);
        SetRefreshCookie(refreshRaw);
        return Ok(new { accessToken });
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        var cookie = Request.Cookies["refresh_token"];
        if (string.IsNullOrEmpty(cookie)) return Unauthorized();
        var (user, newRaw) = await _refreshTokens.ValidateAndRotateAsync(cookie);
        if (user is null) return Unauthorized();
        SetRefreshCookie(newRaw);
        return Ok(new { accessToken = _jwt.IssueAccessToken(user.Id) });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var cookie = Request.Cookies["refresh_token"];
        if (!string.IsNullOrEmpty(cookie))
            await _refreshTokens.InvalidateAsync(cookie);
        Response.Cookies.Delete("refresh_token");
        return NoContent();
    }

    private void SetRefreshCookie(string raw) =>
        Response.Cookies.Append("refresh_token", raw, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Expires = DateTimeOffset.UtcNow.AddDays(7),
        });
}

public record MagicLinkRequest([Required, EmailAddress] string Email);
```

- [ ] Update `Program.cs` to register all new services and JWT auth:

```csharp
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

builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddHttpClient<IAiGatewayService, AiGatewayService>(c =>
    c.Timeout = TimeSpan.FromMinutes(20));
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSingleton<IEncryptionService, EncryptionService>();
builder.Services.AddScoped<ISessionService, SessionService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IMagicLinkService>(sp =>
{
    var db = sp.GetRequiredService<AppDbContext>();
    var users = sp.GetRequiredService<IUserService>();
    var email = sp.GetRequiredService<IEmailService>();
    var appUrl = builder.Configuration["AppBaseUrl"] ?? "http://localhost:5173";
    return new MagicLinkService(db, users, email, appUrl);
});
builder.Services.AddScoped<IRefreshTokenService, RefreshTokenService>();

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
            ValidateIssuer = true, ValidIssuer = jwtIssuer,
            ValidateAudience = true, ValidAudience = jwtAudience,
            ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
        };
    });
builder.Services.AddAuthorization();

// Email: register ResendEmailService with API key from config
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
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();
app.MapHub<SessionHub>("/hubs/session");
app.Run();

public partial class Program { }
```

- [ ] Add env vars to Coolify (do not commit values):
  - `Jwt__Key` — random 64-char string
  - `Email__ResendApiKey` — from resend.com dashboard
  - `AppBaseUrl` — your frontend URL

- [ ] Build to confirm no compilation errors:

```bash
cd mediator-api
dotnet build src/Mediator.Api/
```

Expected: Build succeeded

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/
git commit -m "feat(api): add AuthController + JWT/email wiring in Program.cs"
```

---

### Task 9: RelationshipService

**Files:**
- Create: `mediator-api/src/Mediator.Api/Services/IRelationshipService.cs`
- Create: `mediator-api/src/Mediator.Api/Services/RelationshipService.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/RelationshipServiceTests.cs`

- [ ] Write failing tests in `RelationshipServiceTests.cs`:

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Mediator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Tests;

public class RelationshipServiceTests
{
    private static AppDbContext MakeDb()
    {
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        return db;
    }

    private static async Task<(User a, User b)> SeedUsersAsync(AppDbContext db)
    {
        var a = new User { EmailHash = "a" };
        var b = new User { EmailHash = "b" };
        db.Users.AddRange(a, b);
        await db.SaveChangesAsync();
        return (a, b);
    }

    [Fact]
    public async Task CreateInvite_ReturnsRelationshipWithPendingStatus()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, _) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        Assert.Equal(RelationshipStatus.Pending, rel.Status);
        Assert.Equal(a.Id, rel.InitiatorId);
        Assert.Null(rel.PartnerId);
    }

    [Fact]
    public async Task CreateInvite_UserAlreadyActive_Throws()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, b) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        await sut.AcceptInviteAsync(rel.InviteToken, b.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.CreateInviteAsync(a.Id));
    }

    [Fact]
    public async Task AcceptInvite_SetsPartnerAndStatusActive()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, b) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        var accepted = await sut.AcceptInviteAsync(rel.InviteToken, b.Id);
        Assert.NotNull(accepted);
        Assert.Equal(b.Id, accepted!.PartnerId);
        Assert.Equal(RelationshipStatus.Active, accepted.Status);
    }

    [Fact]
    public async Task AcceptInvite_OwnInvite_ReturnsNull()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, _) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        Assert.Null(await sut.AcceptInviteAsync(rel.InviteToken, a.Id));
    }

    [Fact]
    public async Task GetActive_ReturnsActiveRelationshipForEitherUser()
    {
        using var db = MakeDb();
        var sut = new RelationshipService(db);
        var (a, b) = await SeedUsersAsync(db);
        var rel = await sut.CreateInviteAsync(a.Id);
        await sut.AcceptInviteAsync(rel.InviteToken, b.Id);
        Assert.NotNull(await sut.GetActiveAsync(a.Id));
        Assert.NotNull(await sut.GetActiveAsync(b.Id));
    }
}
```

- [ ] Run tests to confirm they fail.

- [ ] Create `IRelationshipService.cs`:

```csharp
using Mediator.Api.Models;

namespace Mediator.Api.Services;

public interface IRelationshipService
{
    Task<Relationship> CreateInviteAsync(Guid initiatorId);
    Task<Relationship?> AcceptInviteAsync(Guid inviteToken, Guid partnerId);
    Task ArchiveAsync(Guid userId);
    Task<Relationship?> GetActiveAsync(Guid userId);
}
```

- [ ] Create `RelationshipService.cs`:

```csharp
using Mediator.Api.Data;
using Mediator.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Mediator.Api.Services;

public class RelationshipService : IRelationshipService
{
    private readonly AppDbContext _db;
    public RelationshipService(AppDbContext db) => _db = db;

    public async Task<Relationship> CreateInviteAsync(Guid initiatorId)
    {
        var hasActive = await _db.Relationships.AnyAsync(r =>
            (r.InitiatorId == initiatorId || r.PartnerId == initiatorId) &&
            (r.Status == RelationshipStatus.Active || r.Status == RelationshipStatus.Pending));
        if (hasActive)
            throw new InvalidOperationException("User already has an active or pending relationship.");
        var rel = new Relationship
        {
            InitiatorId = initiatorId,
            InviteExpiresAt = DateTime.UtcNow.AddHours(72),
        };
        _db.Relationships.Add(rel);
        await _db.SaveChangesAsync();
        return rel;
    }

    public async Task<Relationship?> AcceptInviteAsync(Guid inviteToken, Guid partnerId)
    {
        var rel = await _db.Relationships.FirstOrDefaultAsync(r =>
            r.InviteToken == inviteToken &&
            r.Status == RelationshipStatus.Pending &&
            r.InviteExpiresAt > DateTime.UtcNow);
        if (rel is null) return null;
        if (rel.InitiatorId == partnerId) return null;
        var hasActive = await _db.Relationships.AnyAsync(r =>
            (r.InitiatorId == partnerId || r.PartnerId == partnerId) &&
            (r.Status == RelationshipStatus.Active || r.Status == RelationshipStatus.Pending));
        if (hasActive) return null;
        rel.PartnerId = partnerId;
        rel.Status = RelationshipStatus.Active;
        await _db.SaveChangesAsync();
        return rel;
    }

    public async Task ArchiveAsync(Guid userId)
    {
        await _db.Relationships
            .Where(r => (r.InitiatorId == userId || r.PartnerId == userId) &&
                        r.Status == RelationshipStatus.Active)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RelationshipStatus.Archived));
    }

    public Task<Relationship?> GetActiveAsync(Guid userId) =>
        _db.Relationships
            .Include(r => r.Initiator)
            .Include(r => r.Partner)
            .Include(r => r.Sessions)
            .FirstOrDefaultAsync(r =>
                (r.InitiatorId == userId || r.PartnerId == userId) &&
                r.Status == RelationshipStatus.Active);
}
```

- [ ] Run tests:

```bash
cd mediator-api
dotnet test tests/Mediator.Api.Tests/ --filter "RelationshipService" -v
```

Expected: 5 tests PASS

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Services/ mediator-api/tests/
git commit -m "feat(api): add RelationshipService — invite, accept, archive"
```

---

### Task 10: RelationshipsController

**Files:**
- Create: `mediator-api/src/Mediator.Api/Controllers/RelationshipsController.cs`

- [ ] Create `RelationshipsController.cs`:

```csharp
using System.Security.Claims;
using Mediator.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mediator.Api.Controllers;

[ApiController, Route("api/relationships"), Authorize]
public class RelationshipsController : ControllerBase
{
    private readonly IRelationshipService _relationships;
    public RelationshipsController(IRelationshipService relationships) =>
        _relationships = relationships;

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);

    [HttpPost]
    public async Task<IActionResult> Create()
    {
        try
        {
            var rel = await _relationships.CreateInviteAsync(UserId);
            return Ok(new
            {
                relationshipId = rel.Id,
                inviteToken = rel.InviteToken,
                status = rel.Status.ToString(),
                inviteExpiresAt = rel.InviteExpiresAt,
            });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    [HttpPost("accept/{inviteToken}")]
    public async Task<IActionResult> Accept(Guid inviteToken)
    {
        var rel = await _relationships.AcceptInviteAsync(inviteToken, UserId);
        if (rel is null) return BadRequest(new { error = "Invite not found, expired, or invalid." });
        return Ok(new { relationshipId = rel.Id, status = rel.Status.ToString() });
    }

    [HttpPost("archive")]
    public async Task<IActionResult> Archive()
    {
        await _relationships.ArchiveAsync(UserId);
        return NoContent();
    }

    [HttpGet("active")]
    public async Task<IActionResult> GetActive()
    {
        var rel = await _relationships.GetActiveAsync(UserId);
        if (rel is null) return NotFound();
        return Ok(new
        {
            relationshipId = rel.Id,
            status = rel.Status.ToString(),
            roundCount = rel.Sessions.Count(s => s.Status.ToString() != "Failed"),
        });
    }
}
```

- [ ] Register in Program.cs (add after existing service registrations):

```csharp
builder.Services.AddScoped<IRelationshipService, RelationshipService>();
```

- [ ] Build:

```bash
cd mediator-api
dotnet build src/Mediator.Api/
```

Expected: Build succeeded

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/Controllers/ mediator-api/src/Mediator.Api/Program.cs
git commit -m "feat(api): add RelationshipsController + register RelationshipService"
```

---

### Task 11: Authenticated session creation

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Controllers/SessionsController.cs`
- Modify: `mediator-api/src/Mediator.Api/Services/ISessionService.cs`
- Modify: `mediator-api/src/Mediator.Api/Services/SessionService.cs`

- [ ] Add `CreateSessionForRelationshipAsync` to `ISessionService.cs`:

```csharp
Task<Session> CreateSessionForRelationshipAsync(Guid relationshipId, Guid userAId, Guid userBId, int roundNumber);
```

- [ ] Implement in `SessionService.cs` (add method):

```csharp
public async Task<Session> CreateSessionForRelationshipAsync(
    Guid relationshipId, Guid userAId, Guid userBId, int roundNumber)
{
    var session = new Session
    {
        RelationshipId = relationshipId,
        RoundNumber = roundNumber,
        Participants = [
            new Participant { UserId = userAId },
            new Participant { UserId = userBId },
        ]
    };
    _db.Sessions.Add(session);
    await _db.SaveChangesAsync();
    return await _db.Sessions.Include(s => s.Participants)
        .FirstAsync(s => s.Id == session.Id);
}
```

- [ ] Add authenticated `POST /api/sessions` to `SessionsController.cs`:

```csharp
[HttpPost, Authorize]
public async Task<IActionResult> CreateAuthenticated()
{
    var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue("sub")!);
    var rel = await _relationships.GetActiveAsync(userId);
    if (rel is null) return BadRequest(new { error = "No active relationship found." });
    if (rel.PartnerId is null) return BadRequest(new { error = "Partner has not accepted the invite yet." });
    var roundNumber = rel.Sessions.Count(s => s.Status.ToString() != "Failed") + 1;
    var userBId = rel.InitiatorId == userId ? rel.PartnerId.Value : rel.InitiatorId;
    var session = await _sessions.CreateSessionForRelationshipAsync(
        rel.Id, userId, userBId, roundNumber);
    var tokens = session.Participants.Select(p => p.Token).OrderBy(t => t).ToList();
    return Ok(new
    {
        sessionId = session.Id,
        tokenA = tokens[0],
        tokenB = tokens[1],
        roundNumber = session.RoundNumber,
    });
}
```

Also add `IRelationshipService` to `SessionsController` constructor:

```csharp
private readonly ISessionService _sessions;
private readonly IRelationshipService _relationships;

public SessionsController(ISessionService sessions, IRelationshipService relationships)
{
    _sessions = sessions; _relationships = relationships;
}
```

Note: The existing anonymous `POST /api/sessions` (`Create()`) is kept for backward compatibility but is unauthenticated. Both endpoints coexist — the authenticated one is used by new frontend flows.

- [ ] Build and run all tests:

```bash
cd mediator-api
dotnet build src/Mediator.Api/
dotnet test tests/Mediator.Api.Tests/ -v
```

Expected: All tests PASS, build succeeded

- [ ] Commit:

```bash
git add mediator-api/src/Mediator.Api/
git commit -m "feat(api): add authenticated session creation linked to relationship"
```

---

### Task 12: Final smoke test

- [ ] Run full test suite:

```bash
cd mediator-api
dotnet test tests/Mediator.Api.Tests/ -v
```

Expected: All tests PASS

- [ ] Run the app locally against a test DB and hit the health endpoint:

```bash
cd mediator-api
dotnet run --project src/Mediator.Api/ &
curl http://localhost:5000/health
```

Expected: `{"status":"ok"}`

- [ ] Commit (if any final fixes):

```bash
git commit -m "feat(api): Plan A complete — auth, relationships, authenticated sessions"
```

---

**Plan A complete.** Plan B (wiki infrastructure in mediator-ai) and Plan C (frontend) can now be started.

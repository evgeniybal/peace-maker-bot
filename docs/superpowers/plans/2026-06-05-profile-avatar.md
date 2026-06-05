# Profile Avatar Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Photo upload in profile; avatars replace letter circles on contact pages.

**Architecture:** `AvatarProcessor` (ImageSharp: validate → center-crop → 256×256 webp) + bytea columns on User + 3 endpoints in ProfileController (upload/delete/serve with shared-contact ACL). Web: `useAvatar` hook (Bearer fetch → blob URL, module cache), `Avatar` component with letter fallback, wiring into Profile/Contacts/Contact pages.

**Tech Stack:** .NET 8, EF Core (dotnet-ef 10.0.8 installed), SixLabors.ImageSharp (new), xunit; React 19 + TS, vitest.

**Spec:** `docs/superpowers/specs/2026-06-05-profile-avatar-design.md`

---

### Task 0: Worktree

- [x] **Step 1:**

```bash
cd /home/yevhenbal/github/mediator
git fetch origin
git worktree add /home/yevhenbal/github/mediator-avatar -b feat/profile-avatar origin/main
mkdir -p /home/yevhenbal/github/mediator-avatar/docs/superpowers/specs /home/yevhenbal/github/mediator-avatar/docs/superpowers/plans
mv docs/superpowers/specs/2026-06-05-profile-avatar-design.md /home/yevhenbal/github/mediator-avatar/docs/superpowers/specs/
mv docs/superpowers/plans/2026-06-05-profile-avatar.md /home/yevhenbal/github/mediator-avatar/docs/superpowers/plans/
cd /home/yevhenbal/github/mediator-avatar
git add docs/superpowers && git commit -m "docs: spec + plan for profile avatar"
```

**All subsequent tasks run inside `/home/yevhenbal/github/mediator-avatar`.**

---

### Task 1: AvatarProcessor (TDD)

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Mediator.Api.csproj` (via dotnet add)
- Create: `mediator-api/src/Mediator.Api/Services/AvatarProcessor.cs`
- Test: `mediator-api/tests/Mediator.Api.Tests/AvatarProcessorTests.cs`

- [x] **Step 1: Add ImageSharp**

```bash
cd /home/yevhenbal/github/mediator-avatar/mediator-api/src/Mediator.Api
dotnet add package SixLabors.ImageSharp
```

- [x] **Step 2: Write the failing tests**

```csharp
using Mediator.Api.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Mediator.Api.Tests;

public class AvatarProcessorTests
{
    private static MemoryStream Png(int w, int h)
    {
        using var img = new Image<Rgba32>(w, h);
        var ms = new MemoryStream();
        img.SaveAsPng(ms);
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task Process_ResizesToSquareWebp()
    {
        using var input = Png(800, 600);
        var result = await AvatarProcessor.ProcessAsync(input, "image/png", input.Length);
        // RIFF....WEBP container magic
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(result, 0, 4));
        Assert.Equal("WEBP", System.Text.Encoding.ASCII.GetString(result, 8, 4));
        using var output = Image.Load(result);
        Assert.Equal(256, output.Width);
        Assert.Equal(256, output.Height);
    }

    [Fact]
    public async Task Process_RejectsDisallowedContentType()
    {
        using var input = Png(100, 100);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AvatarProcessor.ProcessAsync(input, "image/gif", input.Length));
        Assert.Equal("avatar_bad_type", ex.Message);
    }

    [Fact]
    public async Task Process_RejectsOversize()
    {
        using var input = Png(100, 100);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AvatarProcessor.ProcessAsync(input, "image/png", AvatarProcessor.MaxBytes + 1));
        Assert.Equal("avatar_too_large", ex.Message);
    }

    [Fact]
    public async Task Process_RejectsGarbageBytes()
    {
        using var input = new MemoryStream("это не картинка"u8.ToArray());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AvatarProcessor.ProcessAsync(input, "image/png", input.Length));
        Assert.Equal("avatar_bad_type", ex.Message);
    }
}
```

- [x] **Step 3: Run — expect compilation error (class missing)**

`cd /home/yevhenbal/github/mediator-avatar/mediator-api && dotnet test --filter AvatarProcessorTests`

- [x] **Step 4: Implement `Services/AvatarProcessor.cs`**

```csharp
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace Mediator.Api.Services;

/// <summary>
/// Validates and normalizes profile photos: whitelist content type, 2 MB cap,
/// center-crop to a 256×256 webp. Re-encoding also strips EXIF (geolocation).
/// Throws InvalidOperationException with a wire-ready error code.
/// </summary>
public static class AvatarProcessor
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int Size = 256;
    private static readonly HashSet<string> AllowedTypes =
        ["image/jpeg", "image/png", "image/webp"];

    public static async Task<byte[]> ProcessAsync(
        Stream input, string contentType, long length)
    {
        if (!AllowedTypes.Contains(contentType))
            throw new InvalidOperationException("avatar_bad_type");
        if (length > MaxBytes)
            throw new InvalidOperationException("avatar_too_large");

        Image image;
        try
        {
            image = await Image.LoadAsync(input);
        }
        catch (ImageFormatException)
        {
            throw new InvalidOperationException("avatar_bad_type");
        }

        using (image)
        {
            image.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new SixLabors.ImageSharp.Size(Size, Size),
                Mode = ResizeMode.Crop,
            }));
            using var ms = new MemoryStream();
            await image.SaveAsWebpAsync(ms);
            return ms.ToArray();
        }
    }
}
```

- [x] **Step 5: Run tests** — `dotnet test --filter AvatarProcessorTests` → 4 passed; full `dotnet test` → 80 passed (76 + 4).

- [x] **Step 6: Commit**

```bash
cd /home/yevhenbal/github/mediator-avatar
git add mediator-api
git commit -m "feat(api): AvatarProcessor — validate, crop, 256px webp via ImageSharp"
```

---

### Task 2: Model + migration + endpoints + DTO

**Files:**
- Modify: `mediator-api/src/Mediator.Api/Models/User.cs`
- Create (generated): `mediator-api/src/Mediator.Api/Data/Migrations/*_AddUserAvatar.cs`
- Modify: `mediator-api/src/Mediator.Api/Controllers/ProfileController.cs`
- Modify: `mediator-api/src/Mediator.Api/Controllers/ContactsController.cs` (two `otherUserId` lines)

- [x] **Step 1: Add fields to `User.cs`** (after `Gender`):

```csharp
    public byte[]? AvatarBytes { get; set; }
    public string? AvatarContentType { get; set; }
```

- [x] **Step 2: Generate migration**

```bash
cd /home/yevhenbal/github/mediator-avatar/mediator-api/src/Mediator.Api
dotnet ef migrations add AddUserAvatar -o Data/Migrations
dotnet build
```

Inspect the generated migration: it must contain ONLY two AddColumn (bytea + text, both nullable) on "Users". It auto-applies on boot (Program.cs `db.Database.Migrate()`).

- [x] **Step 3: Endpoints in ProfileController** (add `using Mediator.Api.Services;` and `using Microsoft.EntityFrameworkCore;` if missing; append after `Update`):

```csharp
    [HttpPost("avatar")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar(IFormFile file)
    {
        var user = await _db.Users.FindAsync(UserId);
        if (user is null) return NotFound();
        try
        {
            await using var stream = file.OpenReadStream();
            user.AvatarBytes = await AvatarProcessor.ProcessAsync(
                stream, file.ContentType, file.Length);
            user.AvatarContentType = "image/webp";
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        await _db.SaveChangesAsync();
        return Ok(new { uploaded = true });
    }

    [HttpDelete("avatar")]
    public async Task<IActionResult> DeleteAvatar()
    {
        var user = await _db.Users.FindAsync(UserId);
        if (user is null) return NotFound();
        user.AvatarBytes = null;
        user.AvatarContentType = null;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // Avatars are private to the pair: only the owner and their contacts may
    // load one. Missing access and missing avatar are both 404 — existence
    // is not revealed.
    [HttpGet("/api/users/{id:guid}/avatar")]
    public async Task<IActionResult> GetAvatar(Guid id)
    {
        var allowed = id == UserId || await _db.Contacts.AnyAsync(c =>
            (c.UserAId == UserId && c.UserBId == id) ||
            (c.UserAId == id && c.UserBId == UserId));
        if (!allowed) return NotFound();

        var user = await _db.Users.FindAsync(id);
        if (user?.AvatarBytes is null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=300";
        return File(user.AvatarBytes, user.AvatarContentType ?? "image/webp");
    }
```

- [x] **Step 4: `otherUserId` in ContactsController.** In `List()` (anonymous object, after `otherName`):

```csharp
                otherUserId = other?.Id,
```

In `Get(Guid id)` find the returned anonymous object containing `otherName = other?.Name` and add the same line after it.

- [x] **Step 5:** `cd /home/yevhenbal/github/mediator-avatar/mediator-api && dotnet test` → 80 passed.

- [x] **Step 6: Commit**

```bash
cd /home/yevhenbal/github/mediator-avatar
git add mediator-api
git commit -m "feat(api): avatar endpoints (upload/delete/serve with contact ACL) + migration"
```

---

### Task 3: Web — client, useAvatar hook, Avatar component (TDD)

**Files:**
- Modify: `mediator-web/src/api/client.ts`
- Create: `mediator-web/src/hooks/useAvatar.ts`, `mediator-web/src/components/Avatar.tsx`
- Test: `mediator-web/src/components/Avatar.test.tsx`

- [x] **Step 1: Failing component test**

```tsx
import { describe, it, expect, vi } from 'vitest'
import { render, screen } from '@testing-library/react'
import { Avatar } from './Avatar'
import { useAvatar } from '../hooks/useAvatar'

vi.mock('../hooks/useAvatar', () => ({ useAvatar: vi.fn() }))

describe('Avatar', () => {
  it('falls back to first letter when no photo', () => {
    vi.mocked(useAvatar).mockReturnValue(null)
    render(<Avatar userId="u1" name="Ната" className="w-10 h-10" />)
    expect(screen.getByText('Н')).toBeInTheDocument()
  })

  it('renders img when photo is available', () => {
    vi.mocked(useAvatar).mockReturnValue('blob:fake-url')
    render(<Avatar userId="u1" name="Ната" className="w-10 h-10" />)
    const img = screen.getByRole('img')
    expect(img).toHaveAttribute('src', 'blob:fake-url')
  })
})
```

Run: `cd /home/yevhenbal/github/mediator-avatar/mediator-web && npm ci && npx vitest run src/components/Avatar.test.tsx` → FAIL (module missing).

- [x] **Step 2: client.ts additions.** In the `// Profile` section after `updateProfile`:

```ts
  avatarUrl: (userId: string) => `${BASE}/api/users/${userId}/avatar`,
  uploadAvatar: async (file: File) => {
    // req() forces a JSON Content-Type; FormData needs the browser-set
    // multipart boundary, so this one goes through raw fetch.
    const token = getAccessToken()
    const form = new FormData()
    form.append('file', file)
    const res = await fetch(`${BASE}/api/profile/avatar`, {
      method: 'POST',
      body: form,
      credentials: 'include',
      headers: token ? { Authorization: `Bearer ${token}` } : {},
    })
    if (!res.ok) {
      let err = `${res.status}`
      try { err = (await res.json()).error ?? err } catch { /* ignore */ }
      throw new Error(err)
    }
  },
  deleteAvatar: () => req('/api/profile/avatar', { method: 'DELETE' }),
```

(`getAccessToken` is already exported in this file; no import needed.)

- [x] **Step 3: `hooks/useAvatar.ts`**

```ts
import { useEffect, useState } from 'react'
import { api, getAccessToken } from '../api/client'

// Private images can't ride on <img src> — the API wants a Bearer header.
// Fetch once per user, keep the object URL in a module cache (null = no
// avatar, also cached to avoid re-fetching 404s every render).
const cache = new Map<string, string | null>()

export function invalidateAvatar(userId: string) {
  const url = cache.get(userId)
  if (url) URL.revokeObjectURL(url)
  cache.delete(userId)
}

export function useAvatar(userId?: string | null): string | null {
  const [url, setUrl] = useState<string | null>(
    userId ? cache.get(userId) ?? null : null)

  useEffect(() => {
    if (!userId) return
    if (cache.has(userId)) { setUrl(cache.get(userId)!); return }
    let ignore = false
    const token = getAccessToken()
    fetch(api.avatarUrl(userId), {
      credentials: 'include',
      headers: token ? { Authorization: `Bearer ${token}` } : {},
    })
      .then(async res => (res.ok ? URL.createObjectURL(await res.blob()) : null))
      .catch(() => null)
      .then(u => {
        cache.set(userId, u)
        if (!ignore) setUrl(u)
      })
    return () => { ignore = true }
  }, [userId])

  return url
}
```

- [x] **Step 4: `components/Avatar.tsx`**

```tsx
import { useAvatar } from '../hooks/useAvatar'

// Photo if the user has one, letter circle otherwise. Size via className
// (e.g. "w-10 h-10"); shape/colors match the old letter circles.
export function Avatar({ userId, name, className = '' }: {
  userId?: string | null
  name?: string | null
  className?: string
}) {
  const url = useAvatar(userId)
  if (url) {
    return <img src={url} alt={name ?? ''} className={`rounded-2xl object-cover ${className}`} />
  }
  return (
    <div className={`bg-blue-50 dark:bg-blue-950 rounded-2xl flex items-center justify-center font-semibold text-blue-600 dark:text-blue-400 ${className}`}>
      {(name ?? '?').charAt(0).toUpperCase()}
    </div>
  )
}
```

- [x] **Step 5:** `npx vitest run src/components/Avatar.test.tsx` → 2 passed; `npx tsc -b && npx vitest run` → 36 passed.

- [x] **Step 6: Commit**

```bash
cd /home/yevhenbal/github/mediator-avatar
git add mediator-web
git commit -m "feat(web): Avatar component + useAvatar hook (bearer-auth blob fetch) + client api"
```

---

### Task 4: Page wiring

**Files:**
- Modify: `mediator-web/src/pages/ProfilePage.tsx`, `mediator-web/src/pages/ContactsPage.tsx`, `mediator-web/src/pages/ContactPage.tsx`, `mediator-web/src/api/client.ts` (ContactDetail interface)

- [x] **Step 1: ProfilePage — photo card.** Add imports:

```tsx
import { useRef } from 'react'   // merge into the existing react import
import { useAuth } from '../context/AuthContext'
import { Avatar } from '../components/Avatar'
import { invalidateAvatar } from '../hooks/useAvatar'
```

Inside the component add state/handlers (after existing useState lines):

```tsx
  const { userId } = useAuth()
  const [avatarKey, setAvatarKey] = useState(0)
  const [avatarMsg, setAvatarMsg] = useState('')
  const fileRef = useRef<HTMLInputElement>(null)

  async function handleAvatarFile(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file || !userId) return
    setAvatarMsg('')
    try {
      await api.uploadAvatar(file)
      invalidateAvatar(userId)
      setAvatarKey(k => k + 1)
    } catch (err) {
      setAvatarMsg((err as Error).message === 'avatar_too_large'
        ? 'Файл больше 2 МБ'
        : 'Не удалось загрузить — нужна картинка JPEG/PNG/WebP')
    }
  }

  async function handleAvatarDelete() {
    if (!userId) return
    await api.deleteAvatar()
    invalidateAvatar(userId)
    setAvatarKey(k => k + 1)
    setAvatarMsg('')
  }
```

Add the card markup at the TOP of the profile form card's contents — insert this block right before the `<form ...>` element inside the first `bg-white dark:bg-slate-800` card:

```tsx
          <div className="flex items-center gap-4 mb-6">
            <Avatar key={avatarKey} userId={userId} name={name} className="w-16 h-16 text-xl" />
            <div className="space-y-1">
              <div className="flex gap-3">
                <button
                  type="button"
                  onClick={() => fileRef.current?.click()}
                  className="text-sm text-blue-600 dark:text-blue-400 hover:underline"
                >
                  Загрузить фото
                </button>
                <button
                  type="button"
                  onClick={handleAvatarDelete}
                  className="text-sm text-slate-400 hover:text-red-500 dark:hover:text-red-400"
                >
                  Убрать
                </button>
              </div>
              {avatarMsg && <p className="text-xs text-red-500 dark:text-red-400">{avatarMsg}</p>}
              <p className="text-xs text-slate-400">JPEG, PNG или WebP, до 2 МБ</p>
            </div>
            <input
              ref={fileRef}
              type="file"
              accept="image/jpeg,image/png,image/webp"
              className="hidden"
              onChange={handleAvatarFile}
            />
          </div>
```

- [x] **Step 2: ContactsPage.** Add `otherUserId: string | null` to the local `Contact`-shaped interface (top of file, after `otherName`). Import `Avatar`. Replace the letter circle (lines ~106-109):

```tsx
                  <div className="w-10 h-10 bg-blue-50 dark:bg-blue-950 rounded-2xl flex items-center justify-center font-semibold text-blue-600 dark:text-blue-400">
                    {(c.otherName ?? '?').charAt(0).toUpperCase()}
                  </div>
```

with:

```tsx
                  <Avatar userId={c.otherUserId} name={c.otherName} className="w-10 h-10" />
```

- [x] **Step 3: ContactPage + ContactDetail.** In `client.ts` add to `ContactDetail`:

```ts
  otherUserId: string | null
```

In `ContactPage.tsx` import `Avatar` and wrap the header name with it — replace:

```tsx
            <h1 className="text-2xl font-bold text-slate-800 dark:text-slate-100 mt-1">{name}</h1>
```

with:

```tsx
            <div className="flex items-center gap-3 mt-1">
              <Avatar userId={contact.otherUserId} name={contact.otherName} className="w-10 h-10" />
              <h1 className="text-2xl font-bold text-slate-800 dark:text-slate-100">{name}</h1>
            </div>
```

(If the h1 line differs slightly after the dark-theme merge, adapt to the actual line — the intent is: avatar to the left of the page title.)

- [x] **Step 4:** `npx tsc -b && npx vitest run` → 36 passed (existing ContactsPage test must stay green — it doesn't assert the letter circle). `npm run build` → OK.

- [x] **Step 5: Commit**

```bash
cd /home/yevhenbal/github/mediator-avatar
git add mediator-web
git commit -m "feat(web): avatar upload in profile, avatars on contact pages"
```

---

### Task 5: Verification + PR (no merge)

- [x] **Step 1:**

```bash
cd /home/yevhenbal/github/mediator-avatar/mediator-api && dotnet test
cd /home/yevhenbal/github/mediator-avatar/mediator-web && npx tsc -b && npx vitest run && npm run build
```

Expected: .NET 80, web 36, build OK.

- [x] **Step 2: Push + PR (DO NOT merge)**

```bash
cd /home/yevhenbal/github/mediator-avatar
git push -u origin feat/profile-avatar
gh pr create --title "feat: profile avatar — upload, processing, contact-page display" --body "..."
```

PR body: link spec; new dep SixLabors.ImageSharp; migration AddUserAvatar (auto-applies); ACL note (owner or shared contact, 404 otherwise); EXIF stripped by webp re-encode; manual smoke checklist (upload jpeg >2MB → error; upload normal → circle updates; partner sees avatar in contacts; delete → letter back).

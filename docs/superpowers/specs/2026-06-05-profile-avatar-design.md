# Аватар профиля

**Дата:** 2026-06-05
**Статус:** одобрено (дизайн подтверждён в сессии)

## Цель

Пользователь загружает фото в профиль; аватарки показываются вместо буквенных
кружков в списке контактов и на странице контакта.

## Скоуп v1 (решение пользователя)

Профиль (загрузка/удаление/превью) + ContactsPage + ContactPage.
JointChat — НЕ в этой версии.

## Бэкенд

**Модель:** `User` + два nullable-поля: `AvatarBytes (byte[])`,
`AvatarContentType (string?)`. EF-миграция `AddUserAvatar` (обычный AddColumn,
авто-apply на старте — Program.cs:93).

**Хранение в Postgres (bytea)** — после ресайза это 20–40 КБ; ноль новой
инфраструктуры, бэкапится с БД.

**Обработка — `AvatarProcessor` (static, Services/), пакет SixLabors.ImageSharp:**
- whitelist content-type: image/jpeg, image/png, image/webp → иначе
  `avatar_bad_type`
- лимит 2 МБ → `avatar_too_large`
- не-картинка (битые байты) → `avatar_bad_type`
- центр-кроп в квадрат + ресайз 256×256, пересохранение в **webp**
  (заодно гарантированно отрезается EXIF/геолокация)

**Эндпоинты:**
- `POST /api/profile/avatar` — multipart `file`, `[RequestSizeLimit(3 МБ)]`,
  ошибки 400 `{error: avatar_bad_type | avatar_too_large}`
- `DELETE /api/profile/avatar` — обнуляет поля
- `GET /api/users/{id}/avatar` — байты + Content-Type,
  `Cache-Control: private, max-age=300`. **ACL: сам пользователь или общий
  Contact** (любой статус; у Pending UserBId null — фактически Active).
  Нет доступа или нет аватара → 404 (не раскрываем существование)

**DTO:** в `GET /api/contacts` (List) и `GET /api/contacts/{id}` (Get)
добавить `otherUserId = other?.Id`.

## Фронтенд

**`<img>` не умеет Bearer** → хук `useAvatar(userId)`: fetch с токеном →
blob → `URL.createObjectURL`, module-level кэш `Map<userId, url|null>`;
`invalidateAvatar(userId)` (revoke + delete) для обновления после загрузки.
401-refresh в хуке не делаем (изображения не критичны, при протухшем токене
покажется буква).

**Компонент `Avatar`** (`components/Avatar.tsx`): фото (`rounded-2xl
object-cover`) или фолбэк — текущий буквенный кружок
(bg-blue-50 dark:bg-blue-950, первая буква имени). Размер через className.

**api client:** `avatarUrl(userId)` (строка URL), `uploadAvatar(file)`
(прямой fetch + FormData — `req()` не подходит, он ставит JSON Content-Type;
FormData boundary браузер ставит сам), `deleteAvatar()` (обычный req).

**ProfilePage:** карточка «Фото» над формой: `Avatar` 64px (свой
userId из useAuth) + кнопки «Загрузить фото» (скрытый file input,
accept по whitelist) и «Убрать»; после успеха — invalidateAvatar + re-mount
Avatar через key. Ошибки: avatar_too_large → «Файл больше 2 МБ»,
иначе → «Не удалось загрузить — нужна картинка JPEG/PNG/WebP».

**ContactsPage:** буквенный кружок (строки ~106-109) → `<Avatar
userId={c.otherUserId} name={c.otherName} className="w-10 h-10" />`;
в интерфейс контакта добавить `otherUserId: string | null`.

**ContactPage:** `Avatar` 40px рядом с именем в заголовке;
`otherUserId` в `ContactDetail`.

## Тесты

- .NET: `AvatarProcessorTests` — валидный png → webp 256×256 (RIFF/WEBP
  magic + размеры), bad type, too large, мусорные байты. Эндпоинты — тонкие
  обёртки, без тестов (конвенция проекта)
- Web: `Avatar.test.tsx` — фолбэк-буква при url=null, `<img>` при url
  (useAvatar мокается)

## Не делаем (YAGNI)

Аватарки в JointChat; кроп-редактор на фронте; hasAvatar в Profile GET;
401-refresh в useAvatar; CDN/объектное хранилище.

## Процесс

Worktree + ветка `feat/profile-avatar`, PR без мержа (ревью владельцем).

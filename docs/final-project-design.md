# ClubFlow final-project design

This document defines the implementation contract for the four demo use cases. The existing `docs/api.md` describes the Assignment 2 prototype. That submission is preserved at `984c8f9` on `assignment2-rest-api-for-kamila`.

## Architecture and scope

```mermaid
flowchart LR
    Browser[React / Vite] -->|REST /api/v1| API[ASP.NET Core]
    API -->|EF Core and Identity| DB[(SQLite)]
    API -->|Draft and revise| AI[AI provider]
    API -->|Metrics| Monitoring[Monitoring and alert rules]
    Monitoring -->|Bot notification| Telegram[Team Telegram channel]
```

React and ASP.NET Core run as separate services. The browser uses a same-origin `/api` path, proxied to the backend by Vite in development and by the hosting configuration if deployed. ASP.NET Core Identity manages hashed passwords, roles, and sessions. SQLite gives each teammate a local database with the same committed EF Core migrations.

The four flows are publishing an event, registering, cancelling a registration, and generating, revising, then approving a preparation checklist. Accounts are seeded in development. Roles are `Organizer` and `Attendee`. Volunteer scheduling, feedback, event cancellation, account management, and administration dashboards are deferred.

## SQLite schema

| Table | Fields and keys | Constraints |
| --- | --- | --- |
| Identity tables | Identity users, roles, and user-role links | Seed an organizer and two attendees. Load demo passwords from local development configuration. |
| `Events` | Integer `Id` PK, `OwnerId` FK to Identity user, `Title`, `Description`, `Location`, `StartTimeUtc`, `EndTimeUtc`, `Capacity`, `ExpectedAttendance`, `Status`, normalized title and location | Positive capacity, nonnegative expected attendance, end after start, and status in `Draft`/`Published`. Unique `(OwnerId, NormalizedTitle, NormalizedLocation, StartTimeUtc)`. Index `(Status, StartTimeUtc)` for the attendee list. |
| `Registrations` | Integer `Id` PK, `EventId` FK, `AttendeeId` FK to Identity user, `Status`, `RegisteredAtUtc`, nullable `CancelledAtUtc` | Unique `(EventId, AttendeeId)`. Status is `Active` or `Cancelled`; cancellation timestamp is present only for cancelled rows. Index `(EventId, Status)` for seat counts and `AttendeeId` for personal history. |
| `ChecklistItems` | Integer `Id` PK, `EventId` FK, `Position`, `Text`, nullable `DueAtUtc` | Position 1–15, unique `(EventId, Position)`, nonblank text of at most 200 characters. |

Normalize trimmed title and location with invariant casing in the application before writing the unique key. Store UTC instants as integer Unix milliseconds and exchange ISO 8601 timestamps with explicit offsets. Use a database file for integration tests that need multiple connections. Enable foreign-key enforcement, commit the migrations, and exclude local database files and credentials from Git.

### Write rules

- Creating an event always creates a draft. Only the owner can edit and publish it. Publishing requires a future start and is idempotent. A repeated publish returns the existing published event. Published events cannot move back to draft. Published event edits must preserve a future start; edits to title, description, location, times, and capacity follow the same validation as creation. Preserve existing text limits and `expectedAttendance` default of zero.
- A registration is available only for a published event before its start. An existing active registration returns `ALREADY_REGISTERED` before capacity is checked. Re-registering after cancellation reactivates the same row and updates its timestamps if there is a seat.
- Cancellation before the event starts releases one seat. Repeating a completed cancellation returns the cancelled row and makes no write. Keep cancelled rows in My Registrations.
- Register, cancel, and capacity edits take a SQLite write transaction before reading the event state or active count, then validate and write within that transaction. A capacity reduction below the active count returns `CAPACITY_BELOW_REGISTRATIONS`. A lock timeout is a temporary failure, and never counts as a full event. Test concurrent requests for the last seat. [SQLite transactions](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/transactions)
- Saving an approved checklist atomically replaces the event's ordered items. An empty list clears it. Optional deadlines must be at or before the event start. An event edit cannot move the start before an existing checklist deadline. Validate the deadline rule inside the save and event-edit transactions. AI draft and revision return suggestions without saving them.

## REST contract

All paths below start with `/api/v1`. Successful responses use `{ success, message, data }`. Event and registration lists accept `page` (default 1) and `perPage` (default 20, range 1–100), and add `meta: { total, page, perPage }`. Filter before paginating. Errors use `{ success: false, error: { code, message, details? } }`, where field errors are `{ field, message }`.

| Method and path | Caller and input | Success |
| --- | --- | --- |
| GET `/auth/csrf` | Anonymous or signed in | 200 `{ requestToken }` within `data`, and antiforgery cookie |
| POST `/auth/login` | Anonymous, `{ email, password }` | 200 session user and session cookie |
| GET `/auth/me` | Signed in | 200 session user |
| POST `/auth/logout` | Signed in | 200 with `data: null`; clears session |
| GET `/events` | Organizer gets own drafts and published events. Attendee gets published upcoming events. | 200 event array ordered by start and ID |
| GET `/events/{id}` | Organizer owns event, or attendee can browse it | 200 event |
| POST `/events` | Organizer, event fields | 201 draft event and `Location` pointing to event detail |
| PUT `/events/{id}` | Owner, full editable event fields | 200 updated event |
| PUT `/events/{id}/publish` | Owner, no body | 200 published event |
| POST `/events/{id}/registrations` | Attendee, no body | 201 new registration or 200 reactivated registration |
| GET `/registrations/me` | Attendee | 200 own active and cancelled registrations, ordered by most recent registration time then ID descending |
| PUT `/registrations/{id}/cancel` | Attendee who owns registration, no body | 200 cancelled registration |
| GET `/events/{id}/checklist` | Owner | 200 `{ items }` |
| PUT `/events/{id}/checklist` | Owner, `{ items }` after review | 200 saved `{ items }` |
| POST `/events/{id}/checklist/draft` | Owner, no body. Server reads event details. | 200 suggested `{ items }` |
| POST `/events/{id}/checklist/revise` | Owner, `{ items, instruction }`; instruction 1–500 characters after trimming | 200 revised `{ items }` |

- **Session user** has `id`, `email`, and `role`. Use an HTTP-only session cookie, HTTPS outside local development, and `Cache-Control: no-store` on auth responses. Send the request token from `/auth/csrf` as `X-CSRF-TOKEN` on every write, including sign-in and sign-out. Fetch a fresh token after either session change. [ASP.NET Core antiforgery](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0)
- **Event fields** are `title`, `description`, `location`, `startTimeUtc`, `endTimeUtc`, `capacity`, and optional `expectedAttendance`. Event responses add `id`, `status`, and `availableSeats` (capacity minus active registrations). The session supplies ownership.
- **Registration** has `id`, `status`, `registeredAtUtc`, `cancelledAtUtc`, and nested `event: { id, title, location, startTimeUtc, endTimeUtc }`. My Registrations displays historical events as well as upcoming ones.
- **Checklist item** has `text` and nullable `dueAtUtc`. Array order is display order. Draft and revise return 1–15 validated items. Manual approval accepts 0–15. Revise uses the current editor contents, including unsaved edits.

| Status | Codes and use |
| --- | --- |
| 400 | `VALIDATION_ERROR` for malformed or invalid input, `INVALID_PAGINATION` for out-of-range pagination, `INVALID_CSRF_TOKEN` for missing or invalid antiforgery token |
| 401 | `UNAUTHORIZED` for missing session or invalid credentials |
| 403 | `FORBIDDEN` when the role cannot perform the action |
| 404 | `NOT_FOUND` for missing resources or resources hidden by ownership or attendee visibility |
| 409 | `DUPLICATE_EVENT`, `EVENT_FULL`, `ALREADY_REGISTERED`, `REGISTRATION_CLOSED`, `CANCELLATION_CLOSED`, `CAPACITY_BELOW_REGISTRATIONS`, or `CHECKLIST_DEADLINE_CONFLICT` |
| 503 | `AI_UNAVAILABLE` for invalid provider output, timeout, or provider failure, and `DATABASE_BUSY` for exhausted SQLite contention timeout |

On `AI_UNAVAILABLE`, keep the current draft and let the organizer continue editing and saving manually. The backend uses Gemini 3.5 Flash-Lite by default for structured JSON suggestions. The API verifies item count, text, and deadlines after generation. The model and API key are backend settings. Automated tests use a deterministic provider. [Gemini structured output](https://ai.google.dev/gemini-api/docs/generate-content/structured-output)

## Work block handoffs

| Owner | Implementation and verification |
| --- | --- |
| Ismayil | Create the shared EF Core context, Identity tables, and domain migrations. Seed fixtures, implement event/registration/checklist persistence and API rules, and expose system and business metrics. Verify database and business rules with isolated test identities pending the real sign-in integration. |
| Toghrul | Wire real sessions to the shared Identity schema, enforce role and ownership rules, implement AI draft/revision behind the checklist contract, and expose the AI fallback metric. Verify through the real session API, including permission and provider-failure tests. |
| Zamin | First connect sign-in and publish to the React UI. Then connect registration, cancellation, and checklist review. Wire the metrics and the full-capacity alert to the team Telegram channel. Verify all four flows and document setup and demo steps. |

Monitoring uses API 5xx rate excluding health and metrics routes, full-capacity registration rejections, and the `clubflow_ai_checklist_fallbacks_total` counter. Count an `EVENT_FULL` outcome once per rejected request after identifying it as a capacity rejection. Seed a normal upcoming event and a full upcoming event. Use an attendee without an active registration on the full event to demonstrate the alert without counting duplicate registrations. The team still needs to provision the Gemini key and Telegram bot.

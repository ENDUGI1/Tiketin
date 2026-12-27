# Tiketin

Internal IT helpdesk ticketing system — employees report IT issues, technicians work a
priority queue with live SLA countdowns, and admins get operational reports. Built as a
single ASP.NET Core 8 application that serves both a Razor Pages UI (Bahasa Indonesia)
and a versioned REST API backed by the same service layer.

[![CI](https://github.com/ENDUGI1/Tiketin/actions/workflows/ci.yml/badge.svg)](https://github.com/ENDUGI1/Tiketin/actions)

**Live demo:** https://tiketin.onrender.com — log in as `admin@tiketin.local` /
`Tiketin123!` (admin), `bagus.prasetyo@tiketin.local` (technician), or
`andini.puspitasari@tiketin.local` (employee); Swagger UI at
[/swagger](https://tiketin.onrender.com/swagger). Hosted on Render's free tier, so
the first visit after an idle period takes ~30-60 seconds to wake up.

| | |
| --- | --- |
| ![Dashboard](docs/screenshots/dashboard.png) | ![Queue](docs/screenshots/queue.png) |
| Admin dashboard — SLA attainment, 30-day trend, technician performance | Technician queue — priority order, live SLA countdown |
| ![Ticket detail](docs/screenshots/ticket-detail.png) | ![KB article](docs/screenshots/kb-article.png) |
| Ticket detail — audit timeline, staff actions, SLA targets | Knowledge base — Markdown articles, Postgres full-text search |

## Features

- **Ticket lifecycle** with an enforced state machine
  (`Open → InProgress → Resolved → Closed`, reporter-initiated `Reopened`), monthly
  sequential ticket numbers (`TKT-202607-0001`), file attachments, internal staff notes,
  and a full audit timeline per ticket.
- **SLA tracking computed on read** — response and resolution deadlines derive from the
  category's targets; the queue shows a per-second countdown that escalates from quiet
  to warning to breach. Clocks run in working hours only (default Monday to Friday,
  08:00-17:00 WITA, minus holidays). No stored SLA state to drift or invalidate.
- **Live updates** over SignalR: the queue refreshes itself when a ticket changes, and an
  open ticket says when someone else has updated it.
- **Role-based access** (Employee / Technician / Admin) enforced in the service layer,
  not just the UI: employees only ever see their own tickets, technicians can't assign
  tickets to others, only admins manage users.
- **Knowledge base** with Indonesian-dictionary full-text search (Postgres `tsvector` +
  GIN index), Markdown rendering (raw HTML disabled), drafts, and view counters.
- **Admin reporting** — status/category totals, 30-day SLA attainment, technician
  performance, and a daily ticket trend chart (self-hosted Chart.js).
- **Excel export** of any period up to a year: tickets with SLA results, plus summaries per
  category and technician (ClosedXML).
- **Notifications** in the app (assigned, commented, resolved, reopened) with an unread
  badge, and by email on assignment and resolution (MailKit → Mailpit in dev). A failed
  notification logs a warning, never fails the action.
- **Abuse protection**: per-minute limits on sign-in, API calls and form posts, and account
  lockout after repeated wrong passwords on both the web and the API.
- **Phone layout**: tables become cards and every page works at 375 px.
- **Background job** auto-closes tickets resolved more than 7 days ago; a 5-point
  satisfaction rating gates on Resolved/Closed and feeds the reports.
- **Dual auth**: Identity cookies for the web UI, JWT bearer (with refresh tokens) for
  `/api/v1/*` — selected per request by a policy scheme, same user store.

## Architecture

One web project, layered by folder. Razor Pages and API controllers are thin: both call
the same `Services/` classes, which own every business rule (authorization scoping,
state transitions, SLA math). No page or controller touches `DbContext` directly.

```
src/Tiketin.Web
├── Domain/          entities + enums, no framework dependencies
├── Data/            DbContext, snake_case mapping, migrations, seeders
├── Services/        business logic (tickets, SLA, KB, reports, notifications)
├── Contracts/       request/response records shared by API and pages
├── Controllers/Api/ REST API v1 (JWT)
├── Pages/           Razor Pages UI (cookie auth, Bahasa Indonesia)
├── Infrastructure/  cross-cutting: auth schemes, storage, email, markdown
└── BackgroundJobs/  auto-close worker, demo refresh
```

```mermaid
erDiagram
    users ||--o{ tickets : "reports"
    users |o--o{ tickets : "assigned to"
    categories ||--o{ tickets : ""
    tickets ||--o{ ticket_comments : ""
    tickets ||--o{ ticket_attachments : ""
    tickets ||--o{ ticket_events : "audit trail"
    users ||--o{ ticket_comments : ""
    categories ||--o{ kb_articles : ""
    users ||--o{ kb_articles : "authors"

    tickets {
        uuid id PK
        text ticket_number UK "TKT-yyyyMM-seq"
        int category_id FK
        int priority "Low..Critical"
        int status "state machine"
        uuid reporter_id FK
        uuid assignee_id FK "nullable"
        timestamptz first_response_at "SLA response clock"
        timestamptz resolved_at "SLA resolution clock"
        smallint satisfaction_rating "1-5, nullable"
    }
    categories {
        int id PK
        text name
        int sla_response_minutes
        int sla_resolution_minutes
    }
    kb_articles {
        uuid id PK
        text slug UK
        text body_markdown "FTS: GIN(indonesian)"
        bool is_published
    }
```

Decisions worth calling out:

- **Ticket numbers** use one Postgres sequence per month, created on demand inside the
  insert transaction — atomic under concurrency, no counter-row locking, resets monthly
  by construction.
- **SLA on read**: given `created_at`, `first_response_at`, `resolved_at`, and the
  category targets, SLA state is pure arithmetic over a `BusinessCalendar`. The queue, the ticket page, and the
  30-day report all call the same `SlaService.Compute`, so they can never disagree.
- **Concurrency**: tickets use Postgres' `xmin` as an optimistic concurrency token, returned
  as `version`. A status, assignment, or priority change that sends back an outdated
  `version` is refused with a 409 (the pages always send it, and show the latest data with
  an explanation); overlapping saves are caught even when no `version` is sent. Posting a
  comment is never refused, but it does advance the `version`.
- **Live messages carry ids, not data**: a page that hears about a change re-reads itself
  through the normal routes, so access rules live in one place. Reporters are not told
  about internal notes, not even that one was written.
- **Attachments** go to local disk or, with `Storage:Provider=Database`, to Postgres. The
  second is for hosts whose disk is wiped on restart; `Storage:MaxTotalMegabytes` caps it.
- **Sign-ins survive restarts**: the keys behind cookies and form tokens live in Postgres,
  not on the container's disk.

## Running locally

Prereqs: .NET 8 SDK, Docker (for PostgreSQL 16 + Mailpit).

```bash
docker compose up -d          # postgres :5432, mailpit UI :8025
dotnet run --project src/Tiketin.Web
```

First run applies migrations and seeds demo data (~40 tickets over 60 days, 8 KB
articles, 12 users). Open http://localhost:5130 and log in — password for every demo
account is `Tiketin123!`, and the login page has buttons that fill in a demo account:

| Role | Account |
| --- | --- |
| Admin | `admin@tiketin.local` |
| Technician | `bagus.prasetyo@tiketin.local` (also: `dewi.anggraini`, `yoga.firmansyah`) |
| Employee | `andini.puspitasari@tiketin.local` (and 7 more) |

Demo hosts (Development, or `SeedDemo=true`) stay current: when the newest demo ticket is
over 12 hours old, a background job adds simulated tickets for the missing days (up to 60)
and finishes demo tickets that were left open. It deletes nothing and leaves tickets
created by visitors alone. Real deployments never run it.

Sent emails land in Mailpit at http://localhost:8025.

Settings worth knowing in `appsettings.json`: `BusinessHours` (time zone, hours, working
days, holidays as `MM-dd` or `yyyy-MM-dd`; holidays with moving dates must be added each
year), `RateLimits`, `Storage`, and `ClientIpHeader`. Set the last one only when a proxy in
front of the app always overwrites that header; otherwise visitors could fake their address.

## REST API

Versioned under `/api/v1`, JWT bearer auth, list responses wrapped as `{ data, meta }`,
errors as RFC 7807 problem details. Swagger UI at `/swagger` in development; the full
spec is exported to [docs/openapi.json](docs/openapi.json).

```
POST  /api/v1/auth/login | refresh
GET   /api/v1/tickets                       list (role-scoped, filter/search/paginate)
POST  /api/v1/tickets                       create
GET   /api/v1/tickets/{id}                  detail + comments + attachments
PATCH /api/v1/tickets/{id}/status           validated transition
PATCH /api/v1/tickets/{id}/assign           admin, or technician self-assign
PATCH /api/v1/tickets/{id}/priority         staff
POST  /api/v1/tickets/{id}/comments         public or internal note
POST  /api/v1/tickets/{id}/attachments      multipart upload
POST  /api/v1/tickets/{id}/rating           reporter, once, 1-5
POST  /api/v1/tickets/{id}/reopen           reporter, ≤7 days after resolve
GET   /api/v1/tickets/{id}/events           audit timeline
GET   /api/v1/kb/articles?search=...        full-text search
POST  /api/v1/kb/articles                   staff CRUD + publish
GET   /api/v1/reports/summary|sla|technicians|trends   admin
GET   /api/v1/reports/export?from=&to=      admin, Excel workbook
GET   /api/v1/notifications                 own notifications
GET   /api/v1/notifications/unread-count
POST  /api/v1/notifications/read-all
```

## Tests

```bash
dotnet test
```

- **Unit** — SLA computation (all clock states), working-hours arithmetic, the status transition table, ticket
  number formatting, KB slug generation. Pure, no I/O.
- **Integration** — the real HTTP pipeline against PostgreSQL 16 via Testcontainers:
  ticket creation writes the audit event, cross-user access returns 403, illegal
  transitions return 400 problem details, stale edits return 409, live messages reach only
  the right people, floods return 429, and an abandoned demo becomes current again. Without Docker, point `TIKETIN_TEST_POSTGRES` at a server whose
  user may create databases (each run uses throwaway ones); with neither, they are
  skipped. CI (GitHub Actions) always runs them.

## Deployment

Multi-stage `Dockerfile` (publish → non-root ASP.NET runtime image) plus
`docker-compose.prod.yml` for a single-host deployment. Production reads its secrets
(DB password, JWT signing key, bootstrap admin credentials, SMTP) from environment
variables; on first start it creates the admin account from
`Bootstrap__AdminEmail` / `Bootstrap__AdminPassword` if no admin exists.

```bash
cp .env.example .env   # fill in secrets
docker compose -f docker-compose.prod.yml up -d --build
```

## Stack

ASP.NET Core 8 · Razor Pages + REST API · EF Core 8 + Npgsql · PostgreSQL 16 ·
ASP.NET Identity (cookie + JWT) · MailKit · Markdig · Chart.js · xUnit +
Testcontainers · GitHub Actions

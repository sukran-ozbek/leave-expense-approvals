# ClearDesk · leave and expense approvals with a KPI dashboard

[![CI](https://github.com/sukran-ozbek/leave-expense-approvals/actions/workflows/ci.yml/badge.svg)](https://github.com/sukran-ozbek/leave-expense-approvals/actions/workflows/ci.yml)

An internal tool for companies of 20 to 200 people that still run leave and expenses on email and spreadsheets. Employees request time off and claim expenses with receipts; managers approve in one click; finance gives a second approval on large claims and marks them paid; HR sees everything on a KPI dashboard and covers requests that wait too long.

The demo company, **Kestrel Labs** (41 people in six departments), and every name, amount and receipt in it are made up.

> **Live demo:** _add your link here_ · **API docs:** _add your link here_/swagger
>
> **Demo logins** (password `demo1234`)
>
> | Who | Email | Try this |
> |---|---|---|
> | Employee | `sam@kestrel.example` | Request leave, submit a claim with a receipt |
> | Manager | `lena@kestrel.example` | Approve the three leave requests and two claims waiting |
> | Finance | `omar@kestrel.example` | Give the second approval on the Hamburg trip, pay out approved claims |
> | HR | `priya@kestrel.example` | Company-wide dashboard, escalated requests, the email log |

![Manager's approval queue](docs/approvals.png)

![HR dashboard](docs/dashboard.png)

| Team calendar | Expense claim | My leave |
|---|---|---|
| ![Team calendar](docs/calendar.png) | ![Expense claim](docs/expense.png) | ![My leave](docs/leave.png) |

## What it does

**Leave**
- Annual, sick and unpaid leave, full or half days. The form shows how many working days a request costs; weekends and public holidays are free.
- A balance per year: entitlement, approved and pending days, and what's left to request.
- Overlapping requests and requests over the balance are refused with a clear message.
- Sick leave doesn't wait for anyone: it's recorded at once (up to 14 days back) and the manager gets an email.
- Pending requests and approved leave that hasn't started can be cancelled; the manager is told.

**Expenses**
- A claim has one or more items: date, category, amount, description and a receipt (PDF, JPG or PNG up to 5 MB).
- Items over €25 need a receipt. Items over a category limit (meals €60, hotel €180 a night, …) are allowed but marked for the approver.
- Claims under €500 need the manager's approval. From €500, finance approves too, and the finance approver can't be the person who gave the first approval.
- Finance marks approved claims as paid. Every step is in the claim's history.

**Approvals**
- One queue per approver, with what they need to decide: days left after this request, who else in the team is away those days, policy warnings, how long it has waited.
- Declining needs a reason, which the employee sees.
- Requests that wait more than three days also appear in HR's queue. People with no manager (the CEO) are approved by HR.
- Every decision sends an email.

**Team calendar**
- A month grid of the department with leave, pending requests, weekends and public holidays.
- Colleagues see "Away"; only the person, their manager and HR see the leave type, because sick leave is health data.

**KPI dashboard** (the manager's screen)
- Date range filter, and a department filter for HR and finance.
- Tiles: waiting approvals and the oldest one, average and median time to decide, leave days taken, sick absence rate, approved spend, share of claims over policy, approved but not yet paid.
- Charts: leave days by month and type, time to decide by month, spend by category, spend by department. Each chart has a "Show data" table view.
- A sortable, paged table of every request with filters and search, and CSV export of the same rows.
- Managers see their direct reports. Finance sees all expenses but no leave. HR sees everything.

## Tech stack

| Layer | Choice |
|---|---|
| API | ASP.NET Core 10 (minimal APIs), C# |
| Database | PostgreSQL with Entity Framework Core 10 and migrations |
| Auth | JWT bearer tokens, four roles (Employee, Manager, Finance, Admin) and policy-based authorization, hashed passwords |
| Validation | FluentValidation, errors returned as ProblemDetails |
| Email | Outbox table and a background service; MailKit over any SMTP provider |
| API docs | Swagger / OpenAPI |
| Front end | Angular 22 (standalone components, signals, zoneless), PrimeNG 22, Chart.js |
| Tests | xUnit (unit + integration with `WebApplicationFactory`), Vitest |
| CI | GitHub Actions: build and tests for the API, format check, tests and build for the web app |
| Hosting | One Docker image: the Angular build is served by the API |

## Architecture

```
 Angular + PrimeNG (served from wwwroot)          ASP.NET Core API
 ┌──────────────────────────┐   HTTPS/JSON   ┌─────────────────────────────────────────┐
 │ /leave      my leave     │───────────────▶│ /api/leave       LeaveService           │
 │ /expenses   my claims    │   JWT bearer   │ /api/expenses    ExpenseService         │
 │ /approvals  queue        │                │ /api/receipts    file checks            │
 │ /calendar   team month   │                │ /api/approvals   ApprovalRules (pure)   │
 │ /dashboard  KPI panel    │                │ /api/dashboard   KpiCalculator (pure)   │
 │ /emails     HR only      │                │ /api/team        calendar               │
 └──────────────────────────┘                │        │ writes emails in the same      │
                                             │        ▼ transaction                    │
                                             │ Outbox ─▶ OutboxDispatcher ─▶ SMTP     │
                                             └────────┬────────────────────────────────┘
                                                      ▼
                                                 PostgreSQL
```

```
api/
  ClearDesk.Api/
    Domain/            entities, company settings
    Data/              DbContext, migrations, demo company
    Features/
      Leave/           WorkingDays and HolidayCalendar (pure), balance (pure), service, endpoints
      Expenses/        ExpensePolicy (pure), receipts, service, endpoints
      Approvals/       ApprovalRules (pure), queue, decisions
      Team/            team calendar, departments
      Dashboard/       KpiCalculator and RequestTable (pure), scoped queries, CSV
      Admin/           email log, people
      Auth/            login, JWT, roles
    Notifications/     email texts, outbox dispatcher, SMTP and log-only senders
    Infrastructure/    errors as ProblemDetails, validation filter, clock, CSV writer
  ClearDesk.Tests/     unit and integration tests
web/
  src/app/core/        API client, auth, guards, and the pure helpers behind the screens (unit tested)
  src/app/pages/       login, leave, expenses, approvals, calendar, dashboard, emails
  src/app/shell/       layout and role-based menu
```

## Decisions worth explaining

- **The rules are pure functions.** Who may approve what (`ApprovalRules`), working days and holidays, the leave balance, the expense policy and every dashboard number (`KpiCalculator`) take plain data and return plain data, so each rule has a fast unit test and the endpoints stay thin.
- **Four eyes on money.** Nobody approves their own request, HR included. Claims from €500 need a second approval from finance, and that person can't be the one who gave the first approval. Nobody marks their own claim as paid.
- **No double decisions.** Each request has a version number. The approval screen sends the version it showed; if someone else decided in the meantime, the API answers 409 with "someone else changed this request". Against PostgreSQL, six simultaneous decisions on one request gave one success and five conflicts, with one history entry.
- **Emails can't get lost or sent for a change that didn't happen.** Notifications are written to an outbox table in the same transaction as the decision. A background service sends them and retries up to five times; failures show on HR's email page.
- **Demo mode is safe.** Without SMTP settings, emails are only logged and shown on the "Emails sent" page, so a public demo never emails anyone.
- **Sick leave is recorded, not approved,** and colleagues only see "Away". Finance's dashboard has no leave data at all. The dashboard and the calendar decide what to show on the server, not in the browser.
- **Receipts are checked by their content.** The type comes from the file's first bytes, not its name, so an HTML file renamed to `.pdf` is refused. Files are capped at 5 MB, names are cleaned, and a receipt opens only for its owner, their manager, finance and HR. Receipts are stored in the database: small, backed up with everything else, and free hosts have no lasting disk. A bigger deployment would put them in blob storage behind the same endpoint.
- **CSV that's safe to open in Excel.** Cells starting with `=`, `+`, `-` or `@` get an apostrophe so a description like `=HYPERLINK(...)` can't run as a formula. The file has a UTF-8 BOM so names like "Zoë" look right.
- **Days are stored, not recomputed.** A request keeps the working days it was approved with, so adding a public holiday later doesn't change history. A request can't cross the year end, so it always draws on one year's allowance.
- **Charts follow the data's job.** Leave by type is a stacked bar with three fixed colours (the same colour always means the same type), spend is a single-colour bar sorted by size, and every chart has a table view for screen readers and exact numbers.
- **Dashboard data is loaded in one query and summed in memory.** A 200-person company makes a few thousand requests a year, which is far below where that matters; it keeps the KPI logic in one testable place.
- **Demo data is generated relative to today** with a fixed random seed: 15 months of history and a set of open requests, so every demo login finds work waiting whenever the app is started.

## Run it locally

You need the .NET 10 SDK, Node.js 22 and PostgreSQL 16 (or Docker).

**Everything with Docker**

```bash
docker compose up --build
```

Open http://localhost:8080. Swagger is at http://localhost:8080/swagger.

**Or run the parts yourself**

1. Database: `docker compose up -d db`, or your own PostgreSQL with a `clear` user (password `clear`) and a `cleardesk` database, which is what `appsettings.Development.json` expects.

2. API (applies migrations and creates the demo company on first start):

   ```bash
   cd api/ClearDesk.Api
   dotnet run
   ```

   Swagger: http://localhost:5080/swagger

3. Web (proxies `/api` to the API on port 5080):

   ```bash
   cd web
   npm install
   npm start
   ```

   Open http://localhost:4200.

## Tests

```bash
cd api && dotnet test ClearDesk.slnx   # 104 tests: rules, policy, KPIs, CSV, outbox, and full API flows per role
cd web && npm test                      # 37 tests: helpers, chart data, auth, and the main screens
cd web && npm run lint:format && npm run build
```

The API integration tests run the real app in memory with a frozen clock, an in-memory database seeded with the demo company, and the email dispatcher switched off so tests can read the outbox. Simultaneous decisions were also checked against a real PostgreSQL database.

## Deploy

One container runs the whole app. For example on Render, Railway or Fly.io, with PostgreSQL from the same host or Neon:

1. Create a PostgreSQL database and copy its connection string.
2. Create a web service from this repository using the `Dockerfile` in the root.
3. Set these environment variables:

| Variable | Example |
|---|---|
| `ConnectionStrings__Default` | `Host=…;Database=…;Username=…;Password=…;SSL Mode=Require` |
| `Jwt__SigningKey` | a random string of 32+ characters |
| `Company__PublicSiteUrl` | `https://your-app.onrender.com` (used in email links) |
| `Smtp__Host`, `Smtp__User`, `Smtp__Password`, `Smtp__FromAddress` | optional; leave empty to keep demo mode |
| `Demo__Seed` | `true` to create the demo company on first start |

Free tiers often sleep: the first request after a while can take 30 seconds or more.

Making the repository public, creating hosting accounts and connecting a real email provider are steps for the repository owner.

## Known limits and next steps

- One company per installation, with people created by the demo seeder. Next: an admin screen for people, departments, entitlements and holidays, and sign-in with Microsoft or Google.
- Annual leave isn't prorated for people who join mid-year, and unused days don't carry over.
- The token is kept in `sessionStorage` for simplicity. A production version should use an httpOnly cookie.
- One currency per company. Multi-currency claims would need exchange rates per item date.
- The outbox dispatcher assumes one running instance. With several, claim rows with `SELECT … FOR UPDATE SKIP LOCKED`.
- Anyone can sign in to the public demo and change demo data; empty the database to reseed.
- PrimeNG 22 is published under the PrimeUI License. Without a key it shows an "Invalid PrimeUI License" notice in the corner (hidden in the screenshots above). Individuals and small companies can get a free Community key; paste it into `web/src/app/primeui-license.ts`. A company that reuses this code needs a licence that fits its size.

## License

MIT

# BCAS_Integrated_System

BCAS Integrated Scholarship and Admissions Application and Screening System.

## Current features (updated December 2026)

This section describes what the system does today. The ticket-by-ticket notes further down are history and can be out of date.

| Area | What it does |
|---|---|
| Admission | 7-stage tracker, 5-step application with documents, on-screen signatures, exam fee paid by the school's QR code and verified by Accounting. |
| Entrance and scholarship exams | Support Staff (and Admin) encode scores, one at a time or in bulk, and release them; the Evaluator can only view. A released score can be corrected with a reason; every change is kept in a history. |
| Retake and appeal | One request per result within 7 days, decided by the Admin. Retake requests are for a Failed result. |
| Exam permit | Photo, verification code and QR code; staff scan it with a camera. Every permit issued is counted. |
| Scholarships | Benefit table per level (Grade 7, Grade 11, First Year College), editable by the Admin; waitlist with automatic promotion and an optional limit per level. |
| Accounts | Applicants sign in with an emailed 6-digit code (the Admin and staff only if they switch it on for themselves); a device can be remembered for 30 days (a password or email change forgets it). A new email address takes effect only after the code sent to it is entered. Signing out is remembered across restarts. Changes sent from another website are refused. |
| Reports and dashboards | Year-by-year comparison, weekly or monthly emailed summary, print / save as PDF, "Needs attention" counts per role. |
| Announcements | Managed by Admin and Academic Head; read by every other role. |
| Curriculum and quarters | High School applicants choose a curriculum (Regular or Science-Math); Grade 7 and Grade 11 scholarship applicants say which quarter their average is from. Both lists are edited under System Settings. |

Not included: an online payment gateway and SMS messages (both need paid accounts).

### Roles

Applicant, Evaluator, Support Staff, Accounting, Academic Head and Admin.

### Testing

```
dotnet test backend/BCAS.Api.Tests
cd frontend && npm ci && npm test && npm run build
```

The deployment workflow runs both test suites first; a failing test stops the deploy.

### Database changes

Add a numbered file to `backend/BCAS.Api/Data/Migrations` (for example `0002_add_column.sql`). The API applies each file once at startup and records it in `dbo.SchemaMigrations`. Never edit a file that has been released.

### Host settings

Required: `ConnectionStrings__BcasDb`, `Jwt__SigningKey` (32 characters or more), `Frontend__BaseUrl`, and the `Smtp__*` email settings. Missing ones are logged at startup and listed on the Admin's System Settings page.

**Locked out because email stopped working?** Set `Security__SignInCode=false` on the host and restart: people whose email was already confirmed then sign in with the password only. Remove the setting once email works again.

## Structure

- `backend/BCAS.Api/` - ASP.NET Core (C#) Web API (`Constants`, `Controllers`, `Data`, `Exceptions`, `Extensions`, `Mapping`, `Models`, `Services`)
- `backend/BCAS.Api.Tests/` - xUnit tests for the API
- `backend/BCAS.McpServer/` - MCP server that gives Claude access to the database (not part of the deployed site; its connection string and publish profiles stay out of git)
- `frontend/` - React (Vite) app (`src/components`, `src/pages`, `src/api`, `src/styles`)
- `database/` - SQL Server schema (`schema.sql`) and sample data
- `docs/` - screenshots (`docs/screenshots/`)
- `.github/` - the deploy workflow

## BISAASS-8: Applicant Self-Service Registration

Public signup flow that always creates an Applicant account. Staff roles
(Evaluator, SupportStaff, AcademicHead, Admin) are never self-served and must
be provisioned separately by an Admin.

### Setup

1. **Database**: run `database/schema.sql` against a SQL Server instance.
   It creates the `BCAS` database, the `Roles` table (seeded with
   `Applicant`, `Evaluator`, `SupportStaff`, `AcademicHead`, `Admin`), and the
   `Users` table with a unique constraint on `Email`.

2. **Backend**:
   ```
   cd backend/BCAS.Api
   dotnet restore
   dotnet run
   ```
   Update the `ConnectionStrings:BcasDb` value in `appsettings.json` (or via
   an environment variable / `dotnet user-secrets`) to point at your SQL
   Server instance. Swagger UI is available at `/swagger` in Development.

3. **Frontend**:
   ```
   cd frontend
   npm install
   npm run dev
   ```
   Copy `.env.example` to `.env` and set `VITE_API_BASE_URL` to the backend's
   URL if it differs from the default.

### API

`POST /api/auth/register`

Request body:
```json
{
  "firstName": "Jane",
  "lastName": "Doe",
  "email": "jane.doe@example.com",
  "password": "at-least-8-characters"
}
```

- `201 Created` with the new account (id, name, email, role = `Applicant`).
- `400 Bad Request` for invalid/missing fields.
- `409 Conflict` if the email is already registered.

Passwords are hashed with BCrypt before being stored; the role is always
forced to `Applicant` server-side regardless of any input.

## BISAASS-9: Secure Login (BCrypt + JWT HttpOnly Cookie)

Login endpoint verifies email/password against the stored BCrypt hash and, on
success, issues a JWT stored in an HttpOnly cookie.

Set a real `Jwt:SigningKey` (32+ random bytes) via configuration or an
environment variable before deploying anywhere beyond local dev - the
placeholder in `appsettings.json` is not a secret.

### API

`POST /api/auth/login`

Request body:
```json
{
  "email": "jane.doe@example.com",
  "password": "at-least-8-characters"
}
```

- `200 OK` with the user's profile (id, name, email, role) and a JWT set on
  an HttpOnly, Secure, SameSite cookie (`bcas_auth`). The JWT encodes the
  user's id, email and role as claims for downstream authorization.
- `400 Bad Request` for invalid/missing fields.
- `401 Unauthorized` with the same generic message for an unknown email, a
  wrong password, or an inactive account - the response never reveals which
  case occurred, and the unknown-email path runs a dummy BCrypt check so it
  isn't distinguishable by timing either.

`GET /api/auth/me` (requires the `bcas_auth` cookie) returns the signed-in
user's profile, or `401 Unauthorized` without one. It exists to demonstrate
that requests are authenticated via the cookie, and is what BISAASS-10 uses
to prove logout works.

## BISAASS-10: Logout (Server-Side Cookie Clear)

`POST /api/auth/logout` clears the `bcas_auth` cookie server-side (an
expired, empty replacement) and always returns `204 No Content` - it's safe
to call whether or not a cookie is present.

This is a stateless-JWT logout: it stops the *browser* from sending the
token on future requests, which is what "subsequent requests are treated as
unauthenticated" means for a normal client. It does not maintain a
server-side revocation list, so a copy of the raw JWT taken before logout
would still validate until it naturally expires (`Jwt:ExpiryMinutes`) if
replayed directly - the ticket scopes this to clearing the cookie, not
token revocation.

Manual verification with `curl`:
```sh
curl -c cookies.txt -b cookies.txt -k https://localhost:7100/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"jane.doe@example.com","password":"at-least-8-characters"}'

curl -b cookies.txt -k https://localhost:7100/api/auth/me   # 200 OK

curl -c cookies.txt -b cookies.txt -k -X POST https://localhost:7100/api/auth/logout

curl -b cookies.txt -k https://localhost:7100/api/auth/me   # 401 Unauthorized
```

## BISAASS-11: Session Check Endpoint (Current User Email & Role)

Backend-wise this ticket is already satisfied by `GET /api/auth/me` (added
while building BISAASS-10): it returns `401` with no valid `bcas_auth`
cookie, and the signed-in user's email + role when there is one. No new
backend or SQL work was needed.

The new work is on the frontend: on app load, `SessionProvider`
(`frontend/src/context/SessionContext.jsx`) calls `GET /api/auth/me` once
and holds the result (or `null`) in React context. `RequireAuth`
(`frontend/src/components/RequireAuth.jsx`) guards the `/portal` route,
redirecting to `/login` while unauthenticated. `PortalPage` reads the
session's `role` and renders the matching portal label (Applicant,
Evaluator, Support Staff, Academic Head, or Admin-Registrar) - the "route to
the correct portal" behavior the ticket asks for. `LoginPage` writes the
logged-in user into the same context and navigates to `/portal` on success,
and redirects there immediately if a valid session already exists (e.g. the
user reloads `/login` while still signed in).

## BISAASS-12: Admin Staff Provisioning (Evaluator / SupportStaff / AcademicHead / Admin)

Admin-only capability to create staff accounts. These roles are never
self-served via public registration (`POST /api/auth/register` always
creates an `Applicant`).

No SQL changes were needed - the `Roles` table already has all five roles
seeded, and `Users` was already role-agnostic.

### API

`POST /api/admin/staff` - requires the `bcas_auth` cookie for a user with
the `Admin` role (`[Authorize(Roles = "Admin")]`).

Request body:
```json
{
  "firstName": "Jane",
  "lastName": "Evaluator",
  "email": "jane.evaluator@example.com",
  "password": "at-least-8-characters",
  "role": "Evaluator"
}
```

- `201 Created` with the new account (id, name, email, role). The account's
  password is BCrypt-hashed the same way as self-service registration, and
  it's immediately usable for login.
- `400 Bad Request` if `role` isn't one of `Evaluator`, `SupportStaff`,
  `AcademicHead`, `Admin` (`Applicant` included - that's registration-only).
- `401 Unauthorized` with no valid cookie; `403 Forbidden` with a valid
  cookie for a non-Admin role.
- `409 Conflict` if the email is already registered.

`RegisterResponse` and `LoginResponse` were consolidated into a single
`UserProfileResponse` (same shape, used by register/login/me/provision) to
avoid a third near-identical DTO.

### Frontend

`/admin/staff` is nested under both `RequireAuth` and a new `RequireRole`
guard (`frontend/src/components/RequireRole.jsx`), so a signed-in non-Admin
is bounced back to `/portal` - the server-side `[Authorize(Roles=...)]`
check is what actually enforces this, the client-side guard just avoids
showing the form to someone who can't use it. `PortalPage` links to it only
when `session.role === "Admin"`.

## BISAASS-13: Account Activation / Deactivation Toggle

Admin can deactivate or reactivate any account without deleting it. No SQL
changes were needed: `Users.IsActive` already existed (from BISAASS-8), and
`AuthService.LoginAsync` already rejects `!user.IsActive` (from BISAASS-9) -
so a deactivated account already couldn't log in before this ticket. What
was missing was a way for an Admin to actually flip that flag, and to see
the accounts to flip it on.

Toggling is a plain `UPDATE ... SET IsActive = @IsActive`, never a delete,
so no row and nothing that might later reference it (applications,
documents, evaluations, etc., once those tables exist) is ever removed or
orphaned.

### API

Both endpoints require the `bcas_auth` cookie for a user with the `Admin`
role.

`GET /api/admin/users` - `200 OK` with every account (id, name, email,
role, `isActive`).

`PATCH /api/admin/users/{userId}/status`

Request body:
```json
{ "isActive": false }
```
- `200 OK` with the updated account.
- `400 Bad Request` if `isActive` is omitted (it's required precisely so a
  malformed request can't silently deactivate an account by defaulting to
  `false`).
- `404 Not Found` if no account has that id.

`RegisterResponse`/`LoginResponse`'s replacement, `UserProfileResponse`,
now also carries `isActive`. The `User` &rarr; `UserProfileResponse`
mapping, which by this point was duplicated in four places, was pulled into
one `ToProfileResponse()` extension
(`backend/BCAS.Api/Mapping/UserMappingExtensions.cs`).

### Frontend

`/admin/users` (also gated by `RequireRole`) lists every account in a table
with an Activate/Deactivate button per row, calling the endpoints above.
The signed-in Admin's own row has its button disabled client-side, purely
as a footgun guard against accidental self-lockout - the API itself doesn't
forbid it.

## BISAASS-14: Applicant Dashboard

Landing dashboard for logged-in applicants: a personalized greeting,
upcoming deadlines, and quick links to My Application, Documents, and
Announcements.

Added a `Deadlines` table (`database/schema.sql`) seeded with one row each
for `ScholarshipDeadline`, `DocumentDeadline`, and `EnrollmentPeriod` - it's
read-only for now since there's no admin-management ticket for it yet.

### API

`GET /api/dashboard/deadlines` - requires the `bcas_auth` cookie for any
authenticated role (deadline info isn't role-sensitive; the dashboard
*page* is what's Applicant-only, enforced client-side).

`200 OK`:
```json
[
  { "type": "ScholarshipDeadline", "title": "Scholarship Application Deadline", "date": "2026-10-15" },
  { "type": "DocumentDeadline", "title": "Document Submission Deadline", "date": "2026-10-31" },
  { "type": "EnrollmentPeriod", "title": "Enrollment Period Opens", "date": "2026-11-01" }
]
```
Only deadlines on or after today are returned, ordered soonest first.

### Frontend

`/portal` now renders through `PortalRouter`
(`frontend/src/pages/PortalRouter.jsx`): an `Applicant` gets
`ApplicantDashboardPage`, every other role keeps seeing the existing
generic `PortalPage` (which doesn't have a dedicated view yet). The
greeting reuses `session.firstName` already held by `SessionContext` -
no extra request needed for that part. The three quick links point to
`/applications`, `/documents`, `/announcements`, which for now render a
shared `ComingSoonPage` placeholder - those are separate, not-yet-built
tickets (BISAASS-16 covers admission applications).

The logout handler, until now copy-pasted between `LoginPage` and
`PortalPage`, was pulled into a `useLogout()` hook
(`frontend/src/hooks/useLogout.js`) since the dashboard needed it too.

## BISAASS-15: Applicant Profile Setup & Management

One-time profile setup, viewable/editable any time afterward. Adds an
`ApplicantProfiles` table (`database/schema.sql`), one-to-one with `Users`.
Every column is required to save, so a row's mere existence *is* "profile
setup complete" - no separate flag to keep in sync. `FirstName`/`LastName`
stay on `Users` as the single source of truth; saving the profile updates
them there instead of duplicating them.

### API

Both endpoints require the `bcas_auth` cookie for the `Applicant` role, and
always act on the caller's own id (from the JWT's `sub` claim, never a
request parameter) - one applicant can't read or write another's profile.

`GET /api/applicant/profile` - `200 OK` with the profile, or `404 Not
Found` if setup hasn't been completed yet.

`PUT /api/applicant/profile`

Request body:
```json
{
  "firstName": "Jane",
  "lastName": "Doe",
  "birthDate": "2005-03-12",
  "contactNumber": "+639171234567",
  "addressLine": "123 Sampaguita St., Brgy. San Roque",
  "city": "Balanga",
  "province": "Bataan",
  "postalCode": "2100",
  "isBcasian": false
}
```
- `200 OK` with the saved profile (create or update - same endpoint).
- `400 Bad Request` for missing fields or a `birthDate` in the future.

Updating both `Users` (name) and `ApplicantProfiles` (everything else) is
wrapped in one SQL transaction so the two never disagree.

Extracted a `ClaimsPrincipal.GetUserId()` extension
(`backend/BCAS.Api/Extensions/ClaimsPrincipalExtensions.cs`) for reading
the JWT `sub` claim, replacing the inline version in `AuthController.Me()`
now that a second controller needs the same thing.

### Frontend

`/profile` (gated by `RequireRole(["Applicant"])`) shows a form seeded from
the existing profile, or blank (with the name pre-filled from the session)
if none exists yet. Linked from the dashboard's quick links as "My
Profile".

## BISAASS-16: Submit Admission Application

Adds an `AdmissionApplications` table (`database/schema.sql`): applicant,
application type, course, previous school, and a `Status` that starts at
`Submitted`. Nothing in this ticket's acceptance criteria limits an
applicant to one application, so multiple are allowed - the response lists
them most-recent-first. The `Status` `CHECK` constraint already allows
`UnderReview`/`Approved`/`Rejected` too, anticipating the evaluator
workflow (a later ticket) without a future schema change; no endpoint
transitions a status away from `Submitted` yet.

### API

Both endpoints require the `bcas_auth` cookie for the `Applicant` role and
act only on the caller's own applications.

`GET /api/admission-applications` - `200 OK` with the caller's own
applications, most recent first.

`POST /api/admission-applications`

Request body:
```json
{
  "applicationType": "NewStudent",
  "courseAppliedFor": "BS Computer Science",
  "previousSchool": "Balanga National High School"
}
```
- `201 Created` with the new application (`status: "Submitted"`).
- `400 Bad Request` if `applicationType` isn't `NewStudent` or `Transferee`,
  or if the applicant's profile isn't complete yet (reuses
  `IApplicantProfileRepository.ExistsAsync`, added in BISAASS-15 for
  exactly this check).

### Frontend

`/applications` (gated by `RequireRole(["Applicant"])`, replacing its
former `ComingSoonPage` placeholder) has the submit form plus a list of the
applicant's past applications with status badges. A profile-incomplete
error surfaces a link straight to `/profile`.

## BISAASS-17: Submit Scholarship Application

Adds two tables (`database/schema.sql`):

- `Scholarships` - the catalog of "slots" applicants apply against (name,
  type, `TotalSlots`/`RemainingSlots`, active flag). No admin-management
  endpoint exists for it yet, so it's seeded with three sample scholarships,
  the same way `Deadlines` was in BISAASS-14.
- `ScholarshipApplications` - applicant, chosen scholarship, grade average,
  and a `ScholarshipType` that's a *snapshot* of the scholarship's type at
  submission time (not re-entered by the applicant), so a later catalog
  edit never rewrites an already-submitted application's history.

Like BISAASS-16, submission is blocked until the applicant's profile is
complete - BISAASS-17's own acceptance criteria don't restate that, but
BISAASS-15's does in general terms ("application submission is blocked"),
so this keeps the rule consistent across both application types rather
than being an admission-only quirk.

The remaining-slots check has to be race-safe: two applicants submitting
for the last slot at the same moment must not both succeed. The reservation
is one atomic conditional `UPDATE ... SET RemainingSlots = RemainingSlots -
1 WHERE ScholarshipId = @Id AND IsActive = 1 AND RemainingSlots > 0`, and
only if that actually matched a row does the same transaction insert the
application - there's no separate "check, then act" read that a second
request could race between (`backend/BCAS.Api/Data/ScholarshipApplicationRepository.cs`).

### API

All three endpoints require the `bcas_auth` cookie for the `Applicant`
role.

`GET /api/scholarships` - `200 OK` with active scholarships that still have
at least one remaining slot.

`GET /api/scholarship-applications` - `200 OK` with the caller's own
scholarship applications, most recent first.

`POST /api/scholarship-applications`

Request body:
```json
{ "scholarshipId": 1, "gradeAverage": 95.5 }
```
- `201 Created` with the new application (`status: "Submitted"`).
- `400 Bad Request` if the profile is incomplete, the scholarship is
  inactive, or it has no remaining slots.
- `404 Not Found` if `scholarshipId` doesn't exist.

### Frontend

`/scholarships` (gated by `RequireRole(["Applicant"])`) lists open
scholarships with remaining-slot counts in a picker, a grade-average field,
and the applicant's own past scholarship applications with status badges.
On a successful submit it decrements the picked scholarship's remaining
count locally (and drops it from the picker at zero) rather than
re-fetching - the server-side count is the one that's actually
authoritative. Linked from the dashboard's quick links as "Scholarship
Application".

## BISAASS-20: Entrance Exam Schedule Selection

Applicant picks an entrance-exam schedule from a list of slots. Adds two
tables (`database/schema.sql`):

- `ExamSchedules` - the catalog of selectable slots (`DayType` of
  `Saturday`/`Weekday`, `ExamDate`, `ExamTime`, `Venue`, `IsOffered`). No
  admin-management endpoint exists for it yet, so it's seeded the same way
  `Deadlines` and `Scholarships` were. `Saturday` rows are always
  selectable regardless of `IsOffered` - that flag only gates `Weekday`
  rows, standing in for the "set by Admin-Registrar based on teacher
  availability" rule from this ticket's acceptance criteria until an admin
  UI for it exists. (`Venue` was added in BISAASS-21 for the exam permit.)
- `ExamScheduleSelections` - one-to-one with `Users` (like
  `ApplicantProfiles`, enforced via a `UNIQUE` constraint on `UserId`): an
  applicant has a single confirmed exam schedule, and selecting again
  replaces it rather than accumulating history. Its own surrogate
  `ExamScheduleSelectionId` (added in BISAASS-21) is what the exam permit's
  permit number is derived from.

### API

All endpoints require the `bcas_auth` cookie for the `Applicant` role.

`GET /api/exam-schedules` - `200 OK` with selectable schedules (every
Saturday row, plus Weekday rows with `isOffered: true`), soonest first.

`GET /api/exam-schedules/selection` - `200 OK` with the caller's confirmed
schedule, or `404 Not Found` if none has been selected yet.

`PUT /api/exam-schedules/selection`

Request body:
```json
{ "examScheduleId": 1 }
```
- `200 OK` with the confirmed schedule (`examScheduleId`, `dayType`,
  `examDate`, `examTime`, `selectedAt`). Calling this again with a
  different id replaces the previous selection.
- `400 Bad Request` if the id is a Weekday slot that isn't currently
  offered.
- `404 Not Found` if `examScheduleId` doesn't exist.

### Frontend

`/exam-schedule` (gated by `RequireRole(["Applicant"])`) shows the
applicant's confirmed date and time (once one is selected) above a picker
of the currently available schedules. Linked from the dashboard's quick
links as "Entrance Exam Schedule".

## BISAASS-21: Exam Permit View, Download & Rescheduling Request

Applicant views/downloads the permit for their confirmed entrance exam,
and can request to be rescheduled off it. Builds directly on
BISAASS-20's `ExamScheduleSelections` row - there's no separate "issue the
permit" step; a confirmed schedule *is* an issued permit, identified by a
permit number derived from the selection's own id
(`EP-` + `ExamScheduleSelectionId` zero-padded to 6 digits, e.g.
`EP-000001` - see `ExamPermitMappingExtensions`), so there's no separate
counter to keep in sync.

Adds one table (`database/schema.sql`):

- `ExamRescheduleRequests` - an applicant's request to move off their
  confirmed schedule (`Reason`, `Status`). A filtered unique index allows
  at most one `Pending` request per applicant at the database level,
  backing up the same check in `ExamRescheduleRequestRepository`. The
  `Status` `CHECK` constraint already allows `Approved`/`Rejected` too,
  anticipating the Admin-Registrar approval workflow (a later ticket, no
  UI yet) the same way `AdmissionApplications`/`ScholarshipApplications`
  anticipated their own future workflows - so once that ticket lands and
  approves a request by updating the applicant's `ExamScheduleSelections`
  row to a new schedule, `GET /api/exam-permit` picks it up automatically
  without further changes here, since it always reads the current
  selection live. Until then a request only ever reaches `Pending`.

"Downloadable/printable" is handled entirely client-side (`window.print()`
plus a `@media print` stylesheet that hides everything but the permit
card) rather than generating a PDF server-side - consistent with the
project having no PDF-generation dependency anywhere else (`ApplicantDocuments`
stores PDFs applicants upload, it doesn't produce them).

### API

All endpoints require the `bcas_auth` cookie for the `Applicant` role.

`GET /api/exam-permit` - `200 OK` with the caller's permit
(`permitNumber`, `examScheduleId`, `dayType`, `examDate`, `examTime`,
`venue`, `issuedAt`), or `400 Bad Request` if no schedule has been
selected yet (reuses BISAASS-20's `ExamScheduleSelections` lookup).

`GET /api/exam-permit/reschedule-request` - `200 OK` with the caller's
most recently submitted reschedule request (`requestId`, `reason`,
`status`, `submittedAt`), or `404 Not Found` if they've never submitted
one.

`POST /api/exam-permit/reschedule-request`

Request body:
```json
{ "reason": "I have a scheduling conflict on that date." }
```
- `201 Created` with the new request (`status: "Pending"`).
- `400 Bad Request` if no schedule has been selected yet, or if the caller
  already has a request awaiting a decision.

### Frontend

`/exam-permit` (gated by `RequireRole(["Applicant"])`) shows the permit
card (permit number, schedule, date, time, venue) with a "Print / Save as
PDF" button, and below it a reschedule section: a reason form when there's
no request pending, or a status badge (Pending/Approved/Rejected) with the
submitted reason otherwise. Prompts to pick a schedule first
(linking to `/exam-schedule`) if the applicant hasn't selected one.
Linked from the dashboard's quick links as "Exam Permit", and from
`/exam-schedule`'s confirmation banner once a schedule is selected.

## BISAASS-22: Application Tracking (Status & Document Reasons)

Applicant sees each application's current step in its workflow, plus the
per-document verification status and flagged/rejected reasons already
built for BISAASS-19. No schema changes were needed - every step is
derived on read from existing tables (`AdmissionApplications.Status`,
`ScholarshipApplications.Status`, `ExamScheduleSelections`, and the
document checklist), the same way BISAASS-11/13 needed no new SQL either.

`ApplicationTrackingService` (`backend/BCAS.Api/Services/ApplicationTrackingService.cs`)
maps each application onto its named workflow:

- Admission: `Submitted` → `DocumentsReceived` → `UnderReview` →
  `ExamScheduled` → `ExamCompleted` → `DecisionReleased`.
- Scholarship: `Submitted` → `DocumentsVerified` → `EligibilityScreening`
  → `Evaluation` → `Result`.

`UnderReview`/`ExamCompleted`/`EligibilityScreening`/`Evaluation` can only
be *inferred* right now - `UnderReview`/`EligibilityScreening` fire once
`Status` reaches `UnderReview`, and `ExamCompleted`/`Evaluation` fire
together with `DecisionReleased`/`Result` once `Status` reaches
`Approved`/`Rejected` - because no Admin-Registrar/Evaluator workflow
exists yet to set anything finer-grained (the same gap called out for
BISAASS-16/17's `Status` values). Once that workflow lands and starts
moving `Status` through its fuller range, these steps reflect it
automatically with no change needed here. `DocumentsReceived` means every
required document has been uploaded (any status but `NotSubmitted`);
`DocumentsVerified` is the stricter bar of every one being `Verified` -
both reuse `IApplicantDocumentService.GetMyChecklistAsync`, since
`ApplicantDocuments` is one checklist per applicant, not per application.

### API

`GET /api/application-tracking` - requires the `bcas_auth` cookie for the
`Applicant` role. `200 OK` with:

```json
{
  "admissionApplications": [
    {
      "applicationId": "...",
      "applicationType": "NewStudent",
      "courseAppliedFor": "BS Computer Science",
      "status": "Submitted",
      "steps": [
        { "step": "Submitted", "isComplete": true, "isCurrent": false },
        { "step": "DocumentsReceived", "isComplete": false, "isCurrent": true },
        { "step": "UnderReview", "isComplete": false, "isCurrent": false },
        { "step": "ExamScheduled", "isComplete": false, "isCurrent": false },
        { "step": "ExamCompleted", "isComplete": false, "isCurrent": false },
        { "step": "DecisionReleased", "isComplete": false, "isCurrent": false }
      ],
      "submittedAt": "2026-09-10T02:14:00Z"
    }
  ],
  "scholarshipApplications": [ /* same shape, with scholarshipName and the Scholarship steps */ ],
  "documents": { "applicationType": "NewStudent", "requirements": [ /* BISAASS-19's checklist shape */ ] }
}
```

`documents` is `null` if the applicant has no admission application yet
(there's no checklist to compute without one).

### Frontend

`/application-tracking` (gated by `RequireRole(["Applicant"])`) lists
every admission and scholarship application with a step "pill" tracker
(completed steps in green, the current step in blue), followed by the
document checklist with status badges and flagged reasons - reusing the
same status vocabulary and labels as `/documents`. Linked from the
dashboard's quick links as "Application Tracking".

## BISAASS-23: View Active Announcements (Applicant)

Applicant browses Admission/Scholarship announcements posted by staff.
Adds one table (`database/schema.sql`):

- `Announcements` - `Category` (`Admission`/`Scholarship`), `Title`,
  `Body`, and `IsActive`, which is what "currently-active" filters on.
  No admin-management endpoint exists for it yet, so it's seeded the same
  way `Deadlines` and `Scholarships` were - including one seeded row with
  `IsActive = 0`, kept specifically to demonstrate that inactive
  announcements are filtered out.

### API

`GET /api/announcements` - requires the `bcas_auth` cookie for the
`Applicant` role. `200 OK` with active announcements
(`announcementId`, `category`, `title`, `body`, `postedAt`), most
recently posted first.

### Frontend

The `/announcements` route (previously a shared `ComingSoonPage`
placeholder for every role) now branches by role through a new
`AnnouncementsRouter`, the same pattern `PortalRouter` uses for `/portal`:
an `Applicant` gets the real `AnnouncementsPage` (a list of announcements
with a category badge and posted date), every other role still sees the
placeholder until their own view exists. Already linked from the
dashboard's quick links as "Announcements" (added in BISAASS-14, pointing
at the placeholder until now).

## BISAASS-25: Application Confirmation Receipt (Download/Print)

Printable/downloadable receipt shown immediately after a successful
admission or scholarship application submission, and retrievable later
from application history. No backend or SQL changes were needed -
BISAASS-18's `GET /api/applications/history` already returns every field
the receipt needs (`applicationId`, `applicationType`/`scholarshipName`,
`status`, `submittedAt`) for both application categories in one response,
so the receipt is built entirely on the frontend from that existing
endpoint, the same way BISAASS-11/13 needed no backend work either.
"Downloadable/printable" is handled the same way BISAASS-21's exam permit
was: `window.print()` plus a `@media print` stylesheet, no server-side
PDF generation.

### Frontend

`/applications/receipt/:applicationId` (gated by
`RequireRole(["Applicant"])`) fetches the applicant's full application
history and renders the matching item as a receipt (application id,
category, type-specific detail, status, and a full date+time submission
timestamp) with a "Print / Save as PDF" button. Because it's a real,
directly-loadable route rather than transient state, it works the same
whether reached right after submitting, from a saved link, or after a
page refresh.

`AdmissionApplicationPage` and `ScholarshipApplicationPage` now navigate
straight to this route on a successful submit instead of updating their
own local list, satisfying "immediately after submission." `/applications/history`
(BISAASS-18) gained a "View / Print Receipt" link in its detail panel,
satisfying "retrievable later from application history."

## BISAASS-26: Applicant Settings (Profile & Password Management)

Profile field updates were already fully built in BISAASS-15 - this
ticket's new work is password changing plus folding both under a single
"Settings" screen. No new tables were needed: `Users.PasswordHash`
(BISAASS-8) is what a change overwrites.

`IUserRepository` gained `GetByIdAsync` (profile lookups so far only ever
went by email, for login) and `UpdatePasswordHashAsync`.
`IAuthService.ChangePasswordAsync` verifies `CurrentPassword` against the
stored BCrypt hash with `BCrypt.Verify` - the same check `LoginAsync`
already does - before hashing and storing `NewPassword` with
`BCrypt.HashPassword(..., workFactor: 12)`, identical to registration's
hashing. It lives on `IAuthService` rather than
`IApplicantProfileService` since it's password/`IUserRepository` logic,
colocated with `RegisterApplicantAsync`/`LoginAsync` which already do the
same hashing and verification; `ApplicantController` takes a second
`IAuthService` dependency to call it.

Changing the password does not revoke the caller's current session - the
existing JWT stays valid until it naturally expires, the same
stateless-JWT tradeoff BISAASS-10's logout already has.

### API

`PUT /api/applicant/password` - requires the `bcas_auth` cookie for the
`Applicant` role.

Request body:
```json
{ "currentPassword": "old-password-here", "newPassword": "at-least-8-characters" }
```
- `204 No Content` on success.
- `400 Bad Request` if `newPassword` is under 8 characters, or if
  `currentPassword` doesn't match the account's stored hash.

### Frontend

`/profile` (still gated by `RequireRole(["Applicant"])`, its route
unchanged since other pages link to it directly for "complete your
profile") is now a "Settings" page with two sections: the existing
Profile form unchanged, and a new Change Password form (current password,
new password, confirm new password - client-side checked for a match and
8-character minimum before the request is even sent, mirroring
`RegisterPage`'s validation). The dashboard's quick link label changed
from "My Profile" to "Settings" to match.

## BISAASS-27: Admin Dashboard (Applicant Totals & Analytics)

Analytics dashboard for the Admin-Registrar Portal (the `Admin` role -
see BISAASS-11's `PORTAL_LABELS`). Scoped to admission applications
specifically, since that's what every acceptance-criteria bullet actually
describes ("applicants by program" only makes sense against
`CourseAppliedFor`); scholarship analytics would be a natural follow-up
ticket rather than something to force into the same view. No schema
changes were needed - it's aggregate `SELECT`s over `AdmissionApplications`
and `Users`, the same "no SQL needed" situation as BISAASS-11/13/22/25,
except the aggregation itself (`COUNT`/`SUM(CASE WHEN ...)`/`GROUP BY`)
is genuine new SQL, done in the database rather than pulled into C# and
summed there, since that's what SQL is for.

`AdminDashboardRepository` runs three queries: one conditional-aggregation
query for the totals (`COUNT(*)`, `COUNT(DISTINCT UserId)`, and three
`SUM(CASE WHEN Status IN (...) THEN 1 ELSE 0 END)` counts - `Pending`
collapses the existing `Submitted`/`UnderReview` statuses into one bucket
matching the ticket's three-way pending/approved/rejected split), one
`GROUP BY CourseAppliedFor` for the by-program breakdown, and one `TOP
(10)` joined against `Users` for recent applications (the only query here
that needs applicant names - no other endpoint in the app exposes another
user's name, since every other one is scoped to "my own").

### API

`GET /api/admin/dashboard` - requires the `bcas_auth` cookie for the
`Admin` role. `200 OK`:
```json
{
  "totalApplications": 42,
  "totalApplicants": 37,
  "pendingCount": 30,
  "approvedCount": 8,
  "rejectedCount": 4,
  "byProgram": [{ "program": "BS Computer Science", "count": 15 }],
  "recentApplications": [
    {
      "applicationId": "...",
      "applicantName": "Jane Doe",
      "applicationType": "NewStudent",
      "courseAppliedFor": "BS Computer Science",
      "status": "Submitted",
      "submittedAt": "2026-09-10T02:14:00Z"
    }
  ]
}
```

### Frontend

`PortalRouter` (`/portal`) now branches three ways instead of two: an
`Applicant` gets `ApplicantDashboardPage`, an `Admin` gets the new
`AdminDashboardPage`, every other staff role still gets the generic
`PortalPage`. `AdminDashboardPage` shows stat tiles (total applications,
total applicants, pending, approved, rejected), an "Applicants by
Program" list, and a "Recent Applications" list with status badges: it
also absorbed the "Create Staff Account"/"Manage Accounts" links and
Log Out button that used to live on the generic `PortalPage` (dead code
removed from there now that `Admin` never renders it).

## BISAASS-30: Exam Permit Generation & Release

Before this ticket, an applicant's confirmed entrance-exam schedule
(BISAASS-20) *was* their issued permit - visible and printable the moment
they selected a slot (BISAASS-21). This ticket adds an explicit
Admin-Registrar release gate: permit generation is now blocked until the
applicant's required documents are all verified, and the permit stays
hidden from the applicant until an Admin releases it.

Adds three columns to `ExamScheduleSelections` (`database/schema.sql`):
`IsPermitReleased` (defaults to `0`, so every existing selection starts
hidden again), `PermitReleasedAt`, and `PermitReleasedByUserId`. The
"documents verified" bar reuses the exact same check
`ApplicationTrackingService` already used for its `DocumentsVerified` step -
every required document type (from `DocumentConstants`, based on the
applicant's admission application type) has status `Verified` - via
`IApplicantDocumentService.GetMyChecklistAsync`, so no new document logic
was needed.

Releasing is idempotent: calling release again on an already-released
permit is a no-op rather than an error, since there's no "unrelease"
action in this ticket's acceptance criteria.

### API

`GET /api/admin/exam-permits` - requires the `bcas_auth` cookie for the
`Admin` role. `200 OK` with every applicant who has selected an exam
schedule, each with their document-verification status and release state:

```json
[
  {
    "userId": "...",
    "applicantName": "Jane Doe",
    "applicantEmail": "jane.doe@example.com",
    "permitNumber": "EP-000001",
    "dayType": "Saturday",
    "examDate": "2026-10-03",
    "examTime": "08:00:00",
    "venue": "BCAS Main Campus - Gymnasium",
    "documentsVerified": true,
    "isReleased": false,
    "releasedAt": null
  }
]
```

`POST /api/admin/exam-permits/{userId}/release` - Admin-only.

- `200 OK` with the released permit (`isReleased: true`, `releasedAt` set).
- `400 Bad Request` if the applicant has no exam schedule selected, or if
  their required documents aren't all verified yet.

`GET /api/exam-permit` (the existing applicant-facing endpoint, BISAASS-21)
now also returns `400 Bad Request` - with a distinct message the frontend
matches on - when a schedule is selected but its permit hasn't been
released yet, instead of always succeeding once a schedule was picked.

### Frontend

`/admin/exam-permits` (gated by `RequireRole(["Admin"])`, linked from the
Admin Dashboard as "Exam Permits") lists applicants in two sections -
Pending Release and Released - with a document-verification badge and a
"Generate & Release Permit" button that's disabled until documents are
verified.

`/exam-permit` (`ExamPermitPage`) now distinguishes two states that
previously looked identical: no schedule selected yet (prompts to pick
one, unchanged from BISAASS-21) versus a schedule selected but the permit
not yet released (a new message pointing to the Documents checklist),
told apart by matching on the API error message the same way
`AdmissionApplicationPage`/`ScholarshipApplicationPage` already
distinguish a profile-incomplete error.

## BISAASS-31: Application Status Workflow Oversight & Update

Full visibility into, and direct control over, any application's guided
workflow for authorized staff (Admin-Registrar) - on top of the read-only,
"my own applications" view BISAASS-22 already built, and the Evaluator's
own forward-only scholarship workflow (BISAASS-43).

No status column needed widening: `AdmissionApplications.Status` already
allowed `Submitted`/`UnderReview`/`Approved`/`Rejected` (BISAASS-16 widened
it up front, anticipating exactly this), and `ScholarshipApplications.Status`
already allowed its full seven-value range (BISAASS-43/47). What was
missing was a way for staff to actually set either one directly, and
somewhere to put an optional remark. Adds `Remarks` to both tables plus
`UpdatedAt` to `AdmissionApplications` (`ScholarshipApplications` already
had one from BISAASS-43) via `database/schema.sql`, and re-creates
`vw_ApplicationHistory` to surface both. Like
`ScholarshipEligibilityScreenings`/`ScholarshipFinalDecisions`, `Remarks`
holds only the latest remark, not a history.

The six-step Admission view and five-step Scholarship view (BISAASS-22)
were pulled out of `ApplicationTrackingService` into a shared static
`ApplicationWorkflowSteps` class so `AdminApplicationsService` could reuse
the exact same derivation for *any* application, not just the signed-in
applicant's own - the two can never drift apart.

### API

`PATCH /api/admin/applications/{applicationId}/status` - requires the
`bcas_auth` cookie for the `Admin` role.

Request body:
```json
{ "category": "Admission", "status": "UnderReview", "remarks": "Documents look complete, moving to review." }
```
- `200 OK` with the updated application - same shape as
  `GET /api/admin/applications`' list items, now also carrying `remarks`,
  `updatedAt`, and `steps` (the workflow step-pill view).
- `400 Bad Request` if `category` isn't `Admission`/`Scholarship`, or if
  `status` isn't one of that category's allowed values.
- `404 Not Found` if no application with that id exists in the given
  category.

`GET /api/admin/applications` (BISAASS-28) now also returns `remarks`,
`updatedAt`, and `steps` on every item, computed the same way for a
system-wide list as `GET /api/application-tracking` computes it for an
applicant's own (documents-signal calls are cached per applicant within
one request, since the same applicant can have more than one application).

### Frontend

`AdminApplicationDetailPage` (`/admin/applications/:applicationId`) gained
two new sections: a read-only "Workflow Status" card showing the same
step-pill tracker applicants see on `/application-tracking` (extracted
into a shared `WorkflowStepper` component so the two views can't diverge)
plus any existing remark, and an "Update Status" form - a dropdown scoped
to the application's own category's allowed statuses, an optional remarks
textarea, and a save button hitting the endpoint above.

## BISAASS-32: Scholarship Slot Management

Admin-Registrar create/update/deactivate for the `Scholarships` catalog
(BISAASS-17), which until now was seed-data only - no admin endpoint
existed, matching BISAASS-45's read-only Evaluator slots view ("slot
management stays wherever an Admin-facing catalog endpoint eventually
lands"). This is that endpoint. No schema changes were needed:
`TotalSlots`/`RemainingSlots`/`IsActive` (BISAASS-17) and
`MinimumGradeAverage`/`IsTopOne` (BISAASS-42/44) already existed - the
`Scholarship` model just hadn't mapped the latter two yet.

"Deactivated slots are no longer selectable during scholarship
application submission" needed no new code either:
`IScholarshipRepository.GetAvailableAsync` (the applicant-facing catalog)
already filters `IsActive = 1`, and `ScholarshipApplicationService`
already rejects submissions against an inactive scholarship - both from
BISAASS-17.

Editing `TotalSlots` preserves however many slots are currently occupied
(`TotalSlots - RemainingSlots`) rather than resetting `RemainingSlots`:
`ScholarshipRepository.UpdateAsync` shifts `RemainingSlots` by the same
delta as `TotalSlots` in one atomic `UPDATE`, and
`AdminScholarshipsService.UpdateAsync` rejects (`400`) a `TotalSlots`
below the current occupied count before that update ever runs, so it can
never go negative for a normal single-admin edit - the same
belt-and-suspenders relationship BISAASS-32's own `CK_Scholarships_RemainingSlots`
check has always provided as a backstop.

### API

All endpoints require the `bcas_auth` cookie for the `Admin` role.

`GET /api/admin/scholarships` - `200 OK` with every scholarship regardless
of active status:
```json
[
  {
    "scholarshipId": 1,
    "name": "Academic Excellence Scholarship",
    "scholarshipType": "Academic",
    "totalSlots": 20,
    "remainingSlots": 18,
    "occupiedSlots": 2,
    "isActive": true,
    "minimumGradeAverage": 90.00,
    "isTopOne": false,
    "createdAt": "2026-09-01T00:00:00Z"
  }
]
```

`POST /api/admin/scholarships`

Request body:
```json
{ "name": "STEM Grant", "scholarshipType": "Academic", "totalSlots": 10, "minimumGradeAverage": 85.0 }
```
- `201 Created` with the new scholarship (`remainingSlots` equal to
  `totalSlots`, `isActive: true`).
- `400 Bad Request` for missing/invalid fields (`totalSlots` must be at
  least 1).

`PUT /api/admin/scholarships/{scholarshipId}` - same request body as
create.
- `200 OK` with the updated scholarship.
- `400 Bad Request` if `totalSlots` would fall below the number of slots
  already occupied.
- `404 Not Found` if no scholarship has that id.

`PATCH /api/admin/scholarships/{scholarshipId}/status`

Request body:
```json
{ "isActive": false }
```
- `200 OK` with the updated scholarship. `404 Not Found` if no
  scholarship has that id.

### Frontend

`/admin/scholarships` (gated by `RequireRole(["Admin"])`, linked from the
Admin Dashboard as "Scholarship Slots") has a create form plus a table of
every scholarship - total/remaining/occupied slots, minimum grade, and
status - with inline Edit (name/type/total slots/minimum grade, mirroring
`ManageUsersPage`'s inline-edit row pattern) and an Activate/Deactivate
toggle per row.

## BISAASS-33: Reservation Management

Admin-Registrar records whether an Approved admission applicant has
reserved their slot (the school's ₱2,500 reservation fee), and monitors
reserved vs. unreserved applicants. Adds one table (`database/schema.sql`):

- `AdmissionReservations` - one row per admission application (`IsReserved`,
  `ReservationFee`, `Remarks`, who recorded it, when). Like
  `ScholarshipEligibilityScreenings`, re-recording (a correction, or an
  applicant who reserved later cancels) replaces the row in place via
  `MERGE` rather than accumulating history.

Reservations only apply to `Approved` admission applications -
`AdminReservationsService.RecordAsync` rejects (`400`) any other status.

The acceptance criteria's guarantee - "the system does not process the
₱2,500 payment unless online payment is specifically required/enabled" -
is backed by a new `SystemSettings` row, `ReservationOnlinePaymentRequired`
(seeded `IsEnabled = 0`, the only setting so far that defaults *off*, so
unlike `AdmissionsApplicationsOpen`/`ScholarshipApplicationsOpen` it needs
an explicit row rather than relying on `ISystemSettingsRepository`'s
fail-open "missing row = enabled" behavior). While it's off, staff record
a reservation manually with no payment step - this system has no online
payment gateway anywhere, so there's nothing for the setting to actually
turn on yet; turning it on simply blocks manual recording
(`OnlinePaymentRequiredException`) until an online-payment integration
exists to satisfy it, which this ticket deliberately doesn't build. The
setting shows up automatically on the existing `/admin/settings` page
(BISAASS-40) alongside the other two - that page already renders whatever
`GET /api/admin/system-settings` returns, so no frontend change was needed
for it.

### API

Both endpoints require the `bcas_auth` cookie for the `Admin` role.

`GET /api/admin/reservations` - `200 OK` with every `Approved` admission
application, most recently submitted first, reserved and unreserved alike:
```json
[
  {
    "applicationId": "...",
    "applicantName": "Jane Doe",
    "applicantEmail": "jane.doe@example.com",
    "applicationType": "NewStudent",
    "courseAppliedFor": "BS Computer Science",
    "submittedAt": "2026-09-10T02:14:00Z",
    "isReserved": false,
    "reservationFee": null,
    "remarks": null,
    "recordedAt": null,
    "recordedByName": null
  }
]
```

`PUT /api/admin/reservations/{applicationId}`

Request body:
```json
{ "isReserved": true, "remarks": "Paid via bank deposit, receipt #1234" }
```
- `200 OK` with the recorded reservation (`reservationFee` set to the
  school's standard ₱2,500, `recordedAt`/`recordedByName` set to now/the
  signed-in Admin).
- `400 Bad Request` if the admission application isn't `Approved`, or if
  `ReservationOnlinePaymentRequired` is on.
- `404 Not Found` if no admission application has that id.

### Frontend

`/admin/reservations` (gated by `RequireRole(["Admin"])`, linked from the
Admin Dashboard as "Reservations") lists Approved applicants split into
Unreserved/Reserved sections; each row has a Reserved/Unreserved toggle,
an optional remarks field, and a Save button hitting the endpoint above.

## Admission redesign (7-stage tracker, payment, results, interview)

Run the whole of `database/schema.sql` against the database before starting this version of the API; the new
sections at the end are idempotent and add: structured academic fields (year level, term, academic year, mother's
maiden name, Returnee), `SchoolConfig` (academic year, Pre-Kinder/Kindergarten age policy, exam fee, QR payment),
`ExamPayments`, `Notifications` (in-app), exam slot `Capacity`, `ExamResults`, `InterviewSchedules` and
`ApplicationSeq` (application numbers like `BCAS-2026-00042`). On startup the API logs anything still missing.

How the applicant-facing tracker maps onto the staff statuses (staff keep the finer `AdmissionWorkflowConstants` statuses):

| Stage | Staff statuses |
| --- | --- |
| 1 Submitted | Submitted |
| 2 Under Review | UnderReview, PendingDocuments, DocumentsCompleted |
| 3 Payment for Entrance Exam | DocumentsCleared until the payment is verified |
| 4 Exam Permit | DocumentsCleared (payment verified), ExamScheduled, DidNotTakeExam |
| 5 Exam Result | ExamDone |
| 6 Interview Schedule | Registration |
| 7 Enrollment | Approved |

Payment is required before choosing an exam schedule or receiving a permit while the **Entrance Exam Payment
Required** system setting is on (turn it off under System Settings to bypass).

### Scholarship tracker

The applicant-facing scholarship tracker has six stages, derived from the existing staff workflow (which is unchanged):

| Stage | Staff workflow |
| --- | --- |
| 1 Application | Submitted, Waitlisted |
| 2 Evaluation | DocumentsVerified, EligibilityScreening |
| 3 Scholarship Exam | Evaluation, until the exam result is recorded |
| 4 Exam Result | Failed closes the scholarship and points to regular admission |
| 5 Interview / Essay | Passed applicants are scored (`ScholarshipInterviewEvaluations`) |
| 6 Scholarship Result | Result, then the Academic Head's Approved / Rejected |

Evaluators and Admins record the exam result and the interview / essay scores
(`/api/staff/scholarship-pipeline`); Academic Heads see their own department. The Top 10 grantees are approved
scholars ranked by the average of their exam, interview and essay scores. The scholarship exam has no entrance fee and
is held to the scholarship documents, not the admission ones.

### Academic lists in Settings

The year levels, terms (academic paths), semesters, Senior High strands and College programs are edited by an Admin
under **System Settings → Academic structure**. They are stored as JSON in `dbo.SchoolConfig` (`Academic.*` keys) and
read through `AcademicCatalog.Current`, a snapshot the API refreshes at start-up, every minute and right after a save,
so a change reaches new applications without a deploy. The frontend loads them from `GET /api/academic-catalog` before
it renders and applies them to `config/academicStructure.js` and `config/departments.js`.

- Pre-Kinder, Kindergarten, Grade 7, Grade 11 and 1st Year can't be removed: the age policy and the scholarship levels depend on them.
- Removing a program or level stops new applications to it; applications already filed keep their value.
- The database no longer carries a `CK_AdmissionApplications_CollegeProgram` check (it hard-coded the four original
  programs); the API validates every application against the list. Run the updated `database/schema.sql` to drop it.

### Notifications sent by hand

Support Staff and Admin can write to one applicant from **Applicant Records → Notify** (`POST /api/staff/notifications`).
The applicant gets a system notification and an email. It is always delivered (no applicant preference or Admin switch
applies to a hand-written message) and is recorded in the activity log as `ApplicantNotified`.

### Email (password reset links and notifications)

Mail goes out through MailKit using the `Smtp` settings: `Host`, `Port` (587), `EnableSsl`, `Username`, `Password`,
`FromAddress`. The password must never be committed: set them on the server that runs the API as environment variables
(`Smtp__Username`, `Smtp__Password`, `Smtp__FromAddress`; `Smtp__Host` is `smtp.gmail.com` by default) or in that
server's own `appsettings.Production.json`, which is git-ignored.

For Gmail: turn on 2-Step Verification, create an app password (myaccount.google.com/apppasswords) and use the Gmail
address as both the username and the sender.

**System Settings → Email** shows whether anything is still missing and has a "Send a test email" button that reports the
mail server's real answer (for example "Username and Password not accepted"). The API also logs a warning at start-up while
email isn't set up.

### Password changes

- A new password can't be the current one, on the reset link or the change-password form.
- Changing or resetting a password signs out every other session: each login carries a fingerprint of the password
  it was issued under and stops working once that changes. The person changing it gets a fresh cookie and stays
  signed in. (The first deploy of this signs everyone out once, because older logins have no fingerprint.)
- The owner gets an email ("Your BCAS password was changed") after every change or reset, so one they didn't make is noticed.
- Five wrong current passwords in 15 minutes lock the change-password form for that account for the rest of the window (429).

### Protecting accounts from being taken over

- **Admin accounts:** only an active Admin (who has full control; there is no separate Super Admin) can change an Admin
  account's email or role, make someone an Admin, create an Admin account, or switch another Admin on or off. The last
  active Admin can't be deactivated, deleted or moved to another role. An Admin can still fix their own name.
  The audit log entry names the account by id and records what the email and role were before.
- **Email changes:** a staff member changing their own email must type their current password (it shares the five-try
  limit above), and the old address is emailed. An Admin changing someone's email also emails the old address.
- **Reset links:** the link is built from `Frontend__BaseUrl`. Outside local development, with it unset, no reset email is
  sent (a link built from the Host header could be forged) and the log says so. **Set `Frontend__BaseUrl` on the host to
  the site's address before deploying this.**
- **Sign out:** logging out marks the login as revoked until it would have expired, so a copied cookie stops working
  too. The mark is held in memory, so an app restart forgets it; the 60-minute login lifetime is the backstop.
- **Deny by default:** an endpoint with no `[Authorize]` still needs a signed-in user. The public ones (register, login,
  forgot/reset password, logout, the academic catalog) carry `[AllowAnonymous]`.
- **Sign-in throttling:** one address is stopped after 5 wrong tries on an email (10 minutes). Past 30 failures on an
  email from everywhere, that account's attempts are spaced 20 seconds apart instead of refused, so a stranger can't lock
  the owner out, and a correct sign-in clears the count.
- Staff accounts created by an Admin must meet the same password rules (no very common passwords).

### Admin academic year filter and applicant search

The Admin top bar has an **academic year** filter (all years, or the school's current year and the four before it, taken
from the academic year in Settings; the choice is remembered in the browser). It limits every dashboard figure, for both
Admission and Scholarship, plus the enrollment panel, the admission summary and the search results
(`GET /api/admin/dashboard?academicYear=2025-2026`, `GET /api/admin/reports/admission/enrollment-summary?academicYear=...`).
An admission application belongs to the academic year saved on it, or, for an older one with none, to the school year
(June to May) of its submission date; a scholarship application to the school year of its submission date.

The search next to it suggests applicant names (with their email and program) from the first letter typed.
Both are for the Admin role only.

### Security settings the server depends on

- **`Jwt__SigningKey`** (required outside local development): a long random secret, at least 32 characters. The key in
  `appsettings.json` is a public placeholder, so the site refuses to start with it (or with a short key). Set it on the
  server, never in a committed file.
- **`Frontend__BaseUrl`** and **`AllowedHosts`**: set at least one to this site's address, otherwise password-reset links
  are built from the request's Host header (the API logs a warning at start-up while neither is set).
- **Sign-in cookie**: Secure whenever the request is HTTPS, `SameSite=Lax` by default. Set `AuthCookie__SameSite=None`
  only if the frontend is hosted on a different site than the API.
- **Throttling** (per server instance, in memory): 5 failed sign-ins per address and email per 10 minutes (and 30 per
  email, 40 per address), 10 registrations per address per hour, 5 forgot-password requests per address per 15 minutes
  and 3 reset emails per email address per hour, 10 reset attempts per address per 15 minutes. Over a limit the API
  answers 429 with a `Retry-After`.
- **Sessions** are re-checked against the database every 30 seconds, so a deactivated account or a changed role stops
  working within that time instead of when its login expires.
- **Headers**: `X-Content-Type-Options`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`, a
  `Content-Security-Policy` (own scripts and styles only; blob previews allowed) and HSTS are sent outside development.


## UI/UX Smoothness Requirements

- The system shall provide smooth page and component transitions.
- The system shall provide loading indicators or skeleton screens when retrieving data.
- The system shall provide immediate visual feedback after user actions.
- The system shall provide clear and specific validation/error messages.
- The system shall prevent accidental duplicate submissions.
- The system shall maintain responsive layouts across desktop, tablet, and mobile devices.
- The system shall use consistent buttons, forms, colors, typography, spacing, and animations.
- The application tracking status shall update smoothly without unnecessary page reloads.
- File uploads shall display progress and upload status.
- Forms shall preserve user-entered information whenever possible.
- Important actions such as submission, payment, deletion, and status changes shall provide confirmation or success feedback.

### How the frontend meets them

| Requirement | Where |
| --- | --- |
| Page and component transitions | `frontend/src/styles/motion.css` (page entrance, press feedback); modals, dropdowns and the sidebar drawer in their own component CSS |
| Skeleton screens | `components/ui/Skeleton.jsx` (`lines`, `table`, `dashboard`, `form`), used by every page that loads data |
| Immediate feedback | Toasts (`context/ToastContext.jsx`) for saved, uploaded, submitted and failed actions |
| Specific validation | Inline errors under each field (`Field` in the admission form, the My Profile form), plus the file checks in `config/requiredDocuments.js` |
| No duplicate submissions | Submit buttons are disabled while a request is running; confirmation dialogs lock while submitting |
| Tracking without reloads | `hooks/usePolling.js` refreshes Application Tracking and Payment every 30 seconds while the tab is visible |
| Upload progress | `api/uploadWithProgress.js` and `components/ui/UploadProgress.jsx` for documents and proof of payment |
| Preserved input | The admission application draft is saved as you type ("Draft saved") for the length of the browser tab |
| Reduced motion | `base.css` collapses every animation and transition for people who ask their device for less motion |

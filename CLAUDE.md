BCAS PROJECT RULES AND GUIDELINES
1. Project Overview

This project is BCAS Integration.

Backend: C# / ASP.NET Core
Frontend: Vite
Database: Existing project database
2. Folder Structure Rules

Always follow this project structure:

Backend
BCAS.Api/Constants/ – Fixed values and constants.
BCAS.Api/Controllers/ – API controllers.
BCAS.Api/Data/ – Database connections and data access.
BCAS.Api/Exceptions/ – Custom exception handling.
BCAS.Api/Extensions/ – Extension methods.
BCAS.Api/Mapping/ – Object and data mapping.
BCAS.Api/Models/ – Data models.
BCAS.Api/Services/ – Business logic and services.
Frontend
src/components/ – Reusable UI components.
src/pages/ – Main system pages.
src/assets/ – Images, icons, and other assets.
src/styles/ – CSS and styling files.
3. Coding Standards
Write clean, readable, and maintainable code.
Use meaningful and consistent naming conventions.
Avoid unnecessary code duplication.
Keep components and functions organized.
Separate responsibilities properly.
Reuse existing components and services whenever possible.
4. Important Rules
Always follow the existing folder structure.
Do not create unnecessary folders.
Do not place unrelated files in random directories.
Do not duplicate existing functionality.
Do not modify unrelated modules.
Do not delete existing files without checking their purpose.
Preserve existing API endpoints and database connections.
Do not break existing features when implementing changes.
5. Before Making Changes
Inspect the existing code before editing.
Identify the correct folder for new files.
Check existing components and services before creating new ones.
Explain significant structural changes before implementing them.
6. After Making Changes
Check for errors.
Verify frontend functionality.
Verify backend functionality.
Check API connections.
Ensure existing features continue working.
7. Main Objective

Keep the BCAS project simple, organized, consistent, scalable, and easy to understand and maintain.

Always follow these instructions when working on this project.

---

# Project notes for Claude Code sessions

Everything below was added to the rules above and does not replace them.

## 8. How the project is built

- **Backend:** ASP.NET Core 8 Web API. SQL is written by hand in `Data/` repositories (Microsoft.Data.SqlClient, no Entity Framework). Controllers use `[Authorize(Roles = "...")]`. Sign-in is a JWT in an HttpOnly cookie, passwords use BCrypt.
- **Frontend:** React 18 with Vite 5, plain JSX and CSS (no TypeScript). Shared building blocks are `DataTable`, `Modal`, `ConfirmDialog`, `StatusBadge`, `Notice` and `Icon`. Reuse them.
- **Assets:** images and fonts live in `frontend/public/`. `src/assets/` does not exist yet, so do not create it unless the code imports an asset from it.
- **Live site:** https://renzdetorres.runasp.net. Every push to `main` redeploys it through GitHub Actions in about 3 minutes. The deploy runs both test suites first, and does **not** run `database/schema.sql`.
- **Commands:** `dotnet test backend/BCAS.Api.Tests` (if a running dev server locks `bin`, add `--artifacts-path <some temp folder>`), and `cd frontend && npm ci && npm test && npm run build`.
- **Tools that are missing here:** Python is not installed (use Node). Long quoted shell strings with `\n` or `$1` get mangled, so write scripts to a file instead.

## 9. Roles and who does what

| Role | Responsibility |
|---|---|
| Applicant | Applies for admission and scholarships, pays, books the exam, sees results and interview. |
| Evaluator | Screens scholarship applications, verifies documents, views exam results. |
| Support Staff | Encodes and releases exam scores, releases exam permits, keeps applicant records, answers inquiries, prints the exam roster. |
| Accounting | Verifies entrance exam payments and records the SI number. |
| Academic Head | Scholarship oversight, and interviews for their own department. |
| Admin | Everything, plus accounts, role access, reports and the activity log. There is no separate Super Admin concept going forward. |

Support Staff (or Admin) encode a score and release it, in one step or two. Nothing reaches the applicant before the release.

## 10. Things that must be changed together

- **A new page or role:** the route in `frontend/src/App.jsx`, the menu in `frontend/src/config/navigation.js`, and the entry in `backend/BCAS.Api/Constants/FeatureCatalog.cs` (its API prefix is what the server enforces). A new staff role also needs `AuthConstants.AllowedStaffRoles`, `PortalRouter.jsx`, `STAFF_ROLES` in `api/adminApi.js`, `ManageUsersPage.jsx` and a row in the `Roles` table.
- **A database change:** add a numbered file to `backend/BCAS.Api/Data/Migrations/` (see `Data/MigrationRunner.cs`); the site applies each once at startup. Mirror it in `database/schema.sql`. Never edit a released migration. Existing data must keep working.
- **The password rule:** `Models/StrongPasswordAttribute.cs` and `frontend/src/utils/passwordStrength.js` are two copies of one rule. Change both and re-run the parity check.
- **Styles:** a component's CSS must be imported by the page that uses it (CSS is split per page). Use the colour tokens (`--color-primary-text`, `--color-paper`, and so on) so dark mode works. Keep `frontend/build/appearanceScale.js` wired in `vite.config.js`, because the font-size and layout-scale settings stop working without it.

## 11. Safety rules

- **Never start the API locally** (`dotnet run`). Its reminder service emails real staff from the local database. Check SQL inside a transaction that is rolled back. Check the UI against a mock API or a read-only relay.
- **Do not change or delete live data.** If you create test rows, delete only your own.
- **Secrets stay out of the repo and out of chat.** Never print or commit connection strings, `Jwt__SigningKey`, `appsettings.Development.json`, `appsettings.Production.json`, publish profiles (`*.pubxml*`) or API keys. They are git-ignored. Look at `git diff --cached` before every commit.
- **Confirm before anything outward-facing:** pushing, deploying, sending email, or changing the live site or its database.

## 12. Git: more than one session works in this folder

Another Claude session often has unfinished edits in the same working tree. So:

- Run `git fetch` and `git status` first. Never use `git add .` or `git commit -a`.
- Commit only your own changes. Files both sessions edit (such as `FeatureCatalog.cs`, `navigation.js`, `App.jsx`, `schema.sql`, `DatabaseStartupCheck.cs`, `Program.cs`, `UserRepository.cs`, `ManageUsersPage.jsx`, `README.md`) must be committed as `git show HEAD:<file>` plus only your edits.
- The safe way to do that: build a temporary index (`GIT_INDEX_FILE`, `git read-tree HEAD`, `git update-index --cacheinfo`), then `git write-tree`, `git commit-tree` and `git update-ref`. Extract that tree with `git archive`, run the backend tests and the frontend build on it, and only then push.
- Do not commit the screenshots that are not yet tracked, build output, or anything under a `publish-production` folder.
- The user says "push and commit" once per batch of work. A push redeploys the live site.

## 13. The MCP server (`backend/BCAS.McpServer/`)

A separate .NET 10 app that gives Claude database tools. The GitHub workflow does not build or deploy it. It is published by hand with WebDeploy.

- It needs two environment variables on every machine that runs it: `Mcp__ApiKey` (the access key) and `ConnectionStrings__BcasDb`. With no key set, it refuses every request. Never weaken or remove that check, and never put either value in a file that is committed.
- `query_database` must stay read-only: the keyword block plus the transaction that is always rolled back. The seed tools write test data to whichever database the connection string points at.
- Keep its NuGet packages free of known vulnerabilities (`dotnet list package --vulnerable --include-transitive`).
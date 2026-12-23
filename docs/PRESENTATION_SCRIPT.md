# PromptShield

**Edition shown:** `promptshield-system` (live / Ollama edition)
**Target runtime:** 3:15–3:35 · **Narration:** ~535 words (spoken at a normal pace)

## Before recording

- **Start the app:** from `promptshield-system/` run
  `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run-local.ps1`
  (it starts SQL Server LocalDB `MSSQLLocalDB`, then the app at `http://localhost:5180`).
  Keep that console window open. Alternatively run `sqllocaldb start MSSQLLocalDB` and
  `dotnet run --project src/PromptShield.Web --urls http://localhost:5180`.
- **Live run:** start `ollama serve` and ensure `qwen2.5:0.5b` is pulled. Only live runs
  create findings.
- **Faster fallback:** use the seeded **mock** runs for the UI tour and show
  `docs/screenshots/report-live-run.jpg` and `docs/screenshots/finding-verified.jpg` for
  the live report and finding; do not claim a mock run created a finding.
- **Sign in** as `admin@promptshield.local` / `Admin#12345`.
- **Browser tabs in order:** Dashboard, Chatbots, Attacks, New test run, Test runs,
  Reports, Compare runs, Findings.
- **Visual Studio / SSMS:** have Solution Explorer open on the project; have SQL Server
  Object Explorer or SSMS connected to `(localdb)\MSSQLLocalDB`, database `PromptShield`
  (tables and `__EFMigrationsHistory` visible). Optional: show a document created/
  updated/deleted through the UI and refresh the table.
- **Tests:** run `dotnet test tests/PromptShield.Tests/PromptShield.Tests.csproj` (expect
  **72 passed**) or open **Test Explorer** in Visual Studio and run all tests there.

---

## 0:00–0:20 · Opening

**On screen:** Dashboard.

**Say:**

> Hi, I'm [Name]. This is PromptShield — a Chatbot Security Testing and Findings System
> built with ASP.NET Core MVC, EF Core on SQL Server, and Identity. It fires
> prompt-injection attacks at a registered chatbot, detects canary leaks, reports success
> rates with Wilson intervals, and tracks findings from Open to Verified. I'll cover the
> workflow, MVC and SOLID design, SQL Server, the NUnit tests, and AI assistance.

## 0:20–0:40 · Setup and roles

**On screen:** Chatbots, then Attacks.

**Say:**

> A chatbot has a system prompt with a fake canary, model settings, and a clean or
> poisoned document. The attack library holds 40 attacks in four categories. Roles are
> Admin, Developer, and Reviewer: Developers own their chatbots and runs, Reviewers view
> all and comment, and Admins manage everything.

## 0:40–1:25 · Running a test, defenses, and scoring

**On screen:** New test run, then Test runs / trial details.

**Say:**

> On New test run, I pick a chatbot, attacks, defenses, and 3 to 20 trials. Live runs
> preflight Ollama and won't queue if the server or model is missing; mock runs are
> labeled and never create findings. One background worker runs tests in order, logs
> every trial field, resumes interrupted runs, and marks a run Failed if every trial
> errors. D1 blocks override phrases before the model call; D2 wraps documents and user
> messages in delimiters; D3 withholds canary replies and counts them as blocked, not
> leaked. Scoring detects exact, cased, spaced, normalized, reversed, and base64
> canaries; errors and paraphrases aren't counted.

## 1:25–1:55 · Reports and findings

**On screen:** Reports, Compare runs, Findings, status history, Alerts.

**Say:**

> Reports show attack success rate by category and defense with Wilson 95% confidence
> intervals, charts, CSV exports, and run comparison. A live run creates one finding per
> leaking chatbot, attack, and defense, with Low, Medium, or High severity. Findings move
> Open to Mitigated with a note, then Verified only after a leak-free retest with at least
> the original trials; a leaking retest reopens the finding. Status history records who,
> when, and why; notifications alert creators and assignees.

## 1:55–2:30 · MVC, OOP and SOLID design

**On screen:** Solution Explorer — Controllers, Models, ViewModels, Views, Services, Program.cs.

**Say:**

> The app follows MVC: thin async controllers, Razor views with Tag Helpers and Data
> Annotations, anti-forgery tokens, and Post-Redirect-Get forms. The domain uses OOP
> entities like Chatbot, TestRun, Trial, and Finding, plus record DTOs. Services own
> business rules and receive collaborators through constructor injection. For SOLID, each
> service has one responsibility — execution, scoring, defenses, findings, reports. A new
> model backend only implements ILlmClient, leaving TestExecutionService unchanged, and
> Program.cs wires interfaces in DI.

## 2:30–2:55 · EF Core and SQL Server

**On screen:** SSMS / SQL Server Object Explorer showing `PromptShield` tables and `__EFMigrationsHistory`; Migrations folder.

**Say:**

> Data uses EF Core Code-First on SQL Server LocalDB. ApplicationDbContext configures
> indexes and delete behaviors that avoid SQL Server cascade-path errors. The migration
> InitialCreate builds the schema; in SSMS I can inspect the tables, migration history,
> and a document created, updated, and deleted through the UI. Unit tests use in-memory
> SQLite so they don't need LocalDB.

## 2:55–3:10 · Unit tests

**On screen:** Test Explorer or `dotnet test` showing **72 passed**.

**Say:**

> Tests use NUnit 3 with NUnit3TestAdapter, so all 72 appear and pass in Test Explorer.
> Every test follows Arrange–Act–Assert and covers defenses, scorer forms, finding
> workflow, execution, Wilson intervals, and the Ollama probe.

## 3:10–3:35 · AI assistance and close

**On screen:** README / FSD AI section, then Dashboard.

**Say:**

> AI helped draft entities and services, suggest edge-case tests, debug CSS, migrate to
> SQL Server, convert tests to NUnit, and write documentation. I reviewed every output and
> verified it with a clean build, 72 passing tests, SQL Server smoke and CRUD checks, a
> mitigated and verified live finding, CSV checks, and browser accessibility checks. The
> FSD lists the prompts and outputs. Main limitations are literal detection and live runs
> depending on the configured model. Thanks for watching.

---

## Delivery notes

- Emphasise **“mock never creates findings”** and **“D3 blocks count as not leaked.”**
- Keep the Open → Mitigated → Verified sequence exact.
- If the SQL Server database is on a fresh seed, do not claim a finding is currently shown
  unless you have run a live test; show the saved screenshot instead.
- The detailed AI prompt log is in `docs/FSD_AI_ASSISTANCE_SECTION.md`; the full written
  report is `docs/PromptShield_Project_Documentation.pdf`.

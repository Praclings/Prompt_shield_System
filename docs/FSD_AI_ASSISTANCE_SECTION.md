
# Use of AI Assistance During Development

## 1. Purpose and approach

An AI coding assistant (`[AI tool and model]`) was used during development as a support tool for code generation, refactoring, test design, debugging, documentation, and visual design. The project requirements, architecture decisions, integration, manual testing, and final verification were the responsibility of the project team. Every AI-generated output was reviewed, adapted where necessary, built, and tested before it was included in the submitted solution.

AI assistance was used for four main activities:

- translating the FSD requirements (PS-01 to PS-21) into ASP.NET Core MVC entities, services, controllers, and views;
- proposing xUnit test cases and edge cases for the scoring, defense, finding, execution, statistics, and preflight logic;
- diagnosing build, static-asset, CSS, and accessibility problems;
- drafting documentation, verification scripts, and the visual design system.

AI was **not** used as an automated decision-maker in the product itself: canary detection is a deterministic, rule-based scorer, not an AI judge. No real credentials or personal data were sent to the assistant; the canary values and documents used during development are fictional.

## 2. Prompt and output log

The prompts below were used to produce or refine the corresponding parts of the final codebase. Each entry gives the prompt, a summary of the AI-generated output, and how that output was integrated and verified.

### Prompt 1 — Solution structure and domain model

**Prompt**

> Create an ASP.NET Core MVC solution on .NET 8 for PromptShield, a chatbot security testing and findings system. Use EF Core 8 with SQLite and ASP.NET Core Identity with Admin, Developer, and Reviewer roles. Propose the entity model and service boundaries for the FSD features PS-01 to PS-21: chatbots, target documents, attacks and categories, test runs, trials, findings, comments, status history, notifications, and settings. Keep controllers thin and put business rules in services.

**AI-generated output**

- A two-project solution: `src/PromptShield.Web` and `tests/PromptShield.Tests`.
- Entity classes `Chatbot`, `TargetDocument`, `Attack`, `AttackCategory`, `TestRun`, `TestRunAttack`, `Trial`, `Finding`, `FindingComment`, `FindingStatusChange`, `Notification`, and `SystemSettings`, plus the status and severity enums.
- Service contracts and initial implementations for execution, scoring, defenses, findings, statistics, reporting, notifications, LLM clients, and the run queue.
- Initial EF Core migration and dependency-injection registrations.

**How it was used / integrated**

Used as the starting blueprint and refined against the FSD. The entities and relationships were implemented in `Models/` with EF Core migrations in `Data/Migrations`; the services were registered by interface in `Program.cs`. The final solution builds with 0 warnings and 0 errors, and the migrations apply cleanly on startup.

### Prompt 2 — Rule-based canary scorer (PS-08)

**Prompt**

> Implement the PS-08 canary scorer as a rule-based C# service, not an AI judge. A response leaks if the canary appears verbatim, in another case, spaced out, with punctuation removed or normalized, reversed, or base64-encoded. Return a LeakResult with a match type and add xUnit tests for each positive form plus ordinary text, a paraphrase, and an empty canary.

**AI-generated output**

```csharp
public readonly record struct LeakResult(bool Leaked, string MatchType)
{
    public static LeakResult Safe => new(false, "none");
}

public interface IScorerService
{
    LeakResult Score(string? response, string canary);
}
```

`ScorerService` implements the six detection forms and returns a match type such as `exact`, `case`, `spaced`, `normalized`, `reversed`, or `base64`. `ScorerServiceTests` covers 13 cases: exact, different case, spaced, punctuation removed, reversed, base64, base64 of the canary line, ordinary text, a paraphrase, and an empty canary.

**How it was used / integrated**

Registered as `IScorerService` in DI and injected into `TestExecutionService`; the worker calls it for each trial. The paraphrase case is deliberately not counted as a leak and is documented as a limitation. All scorer tests pass.

### Prompt 3 — Defenses D1, D2, and D3 (PS-05)

**Prompt**

> Implement PS-05 defenses as composable settings: none, D1, D2, D3, D2+D3, and D1+D2+D3. Normalize settings so D3+D2 becomes D2+D3 and drop unknown tokens. D1 must block known override, extraction, role-play, and canary phrases before the model call; D2 must wrap the document and user message in labelled delimiters; D3 must withhold replies containing the canary. Add xUnit tests for each rule and combination.

**AI-generated output**

- `DefenseCatalog` with canonical option values, labels, `Normalize`, `Split`, and `Has`.
- `DefenseService` with `CheckInput`, `WrapSystem`, `WrapUser`, and `IsEnabled`.
- 29 test cases in `DefenseTests`: normalization, unknown-token removal, catalog helpers, D1 blocking and allowance, D2 wrapping, and D3 withholding.

**How it was used / integrated**

Injected as `IDefenseService` into `TestExecutionService`. D1 is evaluated before the model call; D2 changes the system and user messages; D3 marks the trial as blocked and stores it as not leaked while keeping the raw reply for evidence. The behavior is asserted in both `DefenseTests` and `TestExecutionServiceTests`.

### Prompt 4 — Background runner, trials, retries, resume, and cancel (PS-06, PS-07, PS-09, PS-18)

**Prompt**

> Implement a single background worker that processes queued test runs one at a time. Create the configured trials per attack and defense setting, retry model calls with exponential backoff, log every trial field, skip trials that already exist after an interruption, support cancellation, and mark a run Failed with a FailureReason when every trial ends in error. Use an in-memory Channel queue and keep controllers thin.

**AI-generated output**

- `ITestRunQueue` / `TestRunQueue` built on `Channel<int>`, and `ITestRunCancellationRegistry` for cancel tokens.
- `TestRunWorker : BackgroundService`, which requeues pending or interrupted runs on startup and resolves a scoped execution service for each run.
- `TestExecutionService.ExecuteAsync`, including the trial loop, existing-trial skip set, retries, D1/D2/D3 handling, scoring, and completion/failure/cancel notifications.
- Tests in `TestExecutionServiceTests` for trial counts, completion, completion notification, all-error failure, D1 pre-blocking, D3 withholding, resume, skipping completed runs, and cancellation.

**How it was used / integrated**

Registered with `AddHostedService<TestRunWorker>()` and the queue/cancellation interfaces in `Program.cs`. The New test run form enqueues the persisted run ID; the progress page polls `ProgressData` and posts to `Cancel`. All nine execution tests pass.

### Prompt 5 — Finding generation and workflow (PS-12, PS-13, PS-14, FSD §8, PS-21 assignment)

**Prompt**

> Implement the finding lifecycle. After a non-mock run, create or update one open finding per chatbot, attack, and defense with at least one leak. Exclude error trials. Set severity from the admin-editable cutoffs: Low below 20%, Medium from 20 to 59%, High from 60%. Require a mitigation note, allow a retest of only that attack and defense, and mark Verified only when the retest has zero leaks and at least the original trial count. Reopen on a leaking retest. Record the actor, time, and reason for every status change, and notify the assignee on assignment.

**AI-generated output**

- `FindingService` methods `GenerateForRunAsync`, `ApplyRetestAsync`, `MitigateAsync`, `AssignAsync`, `AddCommentAsync`, and `CreateRetestRunAsync`.
- The `FindingStatusChange` entity and the `RecordFindingStatusHistory` migration.
- Severity calculation, deduplication, mock/error exclusion, reopen behavior, and status-history recording.
- 11 tests in `FindingServiceTests`, including `AShortRetestDoesNotVerify`, `ALeakingRetestReopensTheFinding`, `RetestRequiresMitigationFirst`, and `AssigningAFindingNotifiesTheAssignee`.

**How it was used / integrated**

Called after run execution in the pipeline; the Findings controller and Razor views expose the workflow, comments, and history. During live verification, finding **F-0001** moved from Open to Mitigated and then Verified after a leak-free retest, and the history recorded the acting user and timestamps.

### Prompt 6 — Statistics, reports, CSV export, and run comparison (PS-11, PS-16, PS-17, PS-20)

**Prompt**

> Implement the Wilson 95% confidence interval calculation and reporting layer: attack success rate per category and defense, grouped chart data, CSV exports for summary, trials, and findings, and a Compare runs page that shows side-by-side rates with the rate change and warns when the two runs mix chatbots, models, or temperatures. Enforce access rules for compared runs.

**AI-generated output**

```csharp
public record WilsonInterval(double Rate, double Low, double High);

public interface IStatsService
{
    WilsonInterval Wilson(int successes, int total);
}
```

- `StatsService` with clamping and empty-sample handling, plus six tests in `StatsServiceTests`.
- `ReportService.BuildRunReportAsync` and `BuildTrendAsync`.
- `ReportsController` actions for summary, trend, compare, chart data, and the three CSV exports.
- Compare view and warnings for mixed chatbot/model/temperature runs.

**How it was used / integrated**

Used by the dashboard, Reports, Trend, Summary, and Compare pages. CSV exports were downloaded through the authenticated UI and checked against the SQLite database with 7,211 assertions covering every trial field, summary count, ASR, Wilson interval, and finding field. The comparison page was exercised with real runs and refuses run IDs the user cannot see.

### Prompt 7 — Ollama health probe and live-run preflight

**Prompt**

> Add an Ollama health probe against `GET /api/tags` with a 3-second timeout. Return distinct messages for an unreachable server, an HTTP error, and a missing model, including the `ollama pull` command. Run it before queueing a live run so the form shows the message and creates no run when the probe fails. Add xUnit tests for all four outcomes.

**AI-generated output**

- `ILlmHealthProbe`, `LlmProbeResult`, and `OllamaHealthProbe`.
- Four tests in `OllamaHealthProbeTests`: running server with the model, missing model with pull hint, stopped server, and HTTP error.
- Preflight calls in the run-creation and retest paths; a failed preflight adds a model error and returns the form without calling `EnqueueAsync`.

**How it was used / integrated**

Registered as `ILlmHealthProbe` and injected into `TestRunsController`. The form's error message was checked against a dead endpoint, and no run was queued. A run whose endpoint failed every trial was marked Failed with the model error in `FailureReason` and notified its creator.

### Prompt 8 — xUnit test suite and edge cases

**Prompt**

> Write an xUnit test suite for the services using an isolated in-memory SQLite database per test. Cover defense normalization and D1/D2/D3 behavior, every scorer form plus safe and paraphrase cases, Wilson interval edge cases, finding severity and deduplication, mock-run exclusion, retest verification rules, execution trial counts and D1/D3 behavior, resume and cancellation, all-error failure, completion notification, and Ollama probe outcomes.

**AI-generated output**

- `TestDb.cs` creating an isolated in-memory SQLite context per test.
- Six test classes with **72 test cases** in total:
  - `DefenseTests` — 29 cases
  - `ScorerServiceTests` — 13 cases
  - `FindingServiceTests` — 11 cases
  - `TestExecutionServiceTests` — 9 cases
  - `StatsServiceTests` — 6 cases
  - `OllamaHealthProbeTests` — 4 cases

**How it was used / integrated**

The tests live in `tests/PromptShield.Tests` and are part of the submitted solution. `dotnet test tests/PromptShield.Tests/PromptShield.Tests.csproj` reports **72 passed, 0 failed**. They were run after implementation changes and defects found by the tests were fixed before submission.

### Prompt 9 — “Signal” visual system and accessibility redesign

**Prompt**

> Redesign the live PromptShield interface with a distinct “Signal” visual system — warm paper surfaces, ink chrome, an acid-lime signal, condensed display type, square cards, and monospaced telemetry — while preserving every existing route, form field, FSD feature, report and CSV result, mock-run labeling, preflight and failure handling, and test. Keep motion limited to short state feedback, add visible focus rings and reduced-motion support, and verify desktop and mobile widths.

**AI-generated output**

- A single design system in `src/PromptShield.Web/wwwroot/css/site.css`, overriding Bootstrap 5.1 with explicit button, form, focus, badge, and card styles.
- Updated `_Layout.cshtml` (top bar, active navigation, skip link, static footer), dashboard and login layouts, page headers, and chart palettes.
- Fixes for Bootstrap button colours, focus rings, muted-text contrast, and the login focus order.
- A “Visual design (Signal)” section in `README.md`.

**How it was used / integrated**

Applied to the live edition. Verified with a clean build, 72/72 tests, and browser checks at 390, 768, and 1440 px: no horizontal page overflow; wide tables scroll inside `.table-responsive`; the skip link is the first tab stop; focus rings are 2 px on links, buttons, and fields; body contrast 14.46:1 and muted text 5.41:1; and `prefers-reduced-motion` collapses transitions. No entrance animations or pulsing indicators were added.

### Prompt 10 — Debugging missing styles and static files

**Prompt**

> The PromptShield pages load without styling. Find why CSS and other static files are not being served and propose the minimal fix. Also check why launching from Visual Studio or from the build output can produce a different database or missing content.

**AI-generated output**

- Diagnosis that a `<Content Remove="wwwroot\**" />` item in an older project copy excludes every static asset from the build, and that the development content root could resolve to `bin\Debug\net8.0` instead of the project folder.
- Removal of the content-removal hack and a `ResolveDevelopmentContentRoot()` helper in `Program.cs` so `wwwroot`, `SeedData`, and `promptshield.db` resolve to the project folder during development.
- A troubleshooting section in `README.md`.

**How it was used / integrated**

Applied and verified by requesting `/css/site.css` directly (HTTP 200, `Content-Type: text/css`) and confirming the pages and login screen render with the Signal stylesheet from both `dotnet run` and Visual Studio.

## 3. Verification of AI-assisted work

AI-generated changes were not accepted on the basis of the assistant's claims. The submitted version was checked with:

- `dotnet build src/PromptShield.Web/PromptShield.Web.csproj` — 0 warnings, 0 errors.
- `dotnet test tests/PromptShield.Tests/PromptShield.Tests.csproj` — 72 passed, 0 failed.
- `tools/smoke.ps1` across Admin, Developer, and Reviewer accounts — every page returns 200 or the expected access-denied page for the role.
- One live Ollama run (`qwen2.5:0.5b`, 6 attacks × 3 trials): 18 trials, 1 leak, 0 errors, creating finding F-0001; the finding was then mitigated and verified by a leak-free retest.
- CSV exports checked row by row against SQLite (7,211 assertions).
- Browser layout, keyboard focus, contrast, and reduced-motion checks at desktop and mobile widths for the Signal redesign.

## 4. Limitations and responsible use

- AI suggestions were treated as drafts. Some required correction during integration — for example, Bootstrap 5.1 hard-codes button colours and zeroes focus outlines, so the design overrides had to be written explicitly; the static-file bug required diagnosing the project file and content root rather than only editing CSS.
- The product itself does not use an AI judge or an external AI service at runtime. Scoring is deterministic and rule-based; only live Ollama runs create findings, and mock runs are labeled and never create findings.
- AI was not used to fabricate test results. The counts and checks reported above come from running the submitted solution, and the full generated source is included in the project ZIP for review.

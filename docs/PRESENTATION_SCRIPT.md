# PromptShield

**Edition shown:** `promptshield-system` (live / Ollama edition)  
**Target runtime:** 3:15–3:35 · **Narration:** ~490 words

## Before recording

- **Live run:** start `ollama serve` and ensure `qwen2.5:0.5b` is pulled. Only live runs create findings.
- **Faster fallback:** use seeded **mock** runs for the UI tour and show `docs/screenshots/report-live-run.jpg` and `finding-verified.jpg` for the live report and finding; do not claim a mock run created a finding.
- Start from `promptshield-system/` `dotnet run --projec:t src/PromptShield.Web 
- Sign in as `admin@promptshield.local` / `Admin#12345`.
- Tabs in order: **Dashboard**, **Chatbots**, **Attacks**, **New test run**, **Test runs**, **Reports**, **Findings**.
- For the test segment, run `dotnet test tests/PromptShield.Tests/PromptShield.Tests.csproj` (expect **72 passed**).

---

## 0:00–0:25 · Opening

**On screen:** Dashboard.

**Say:**

> Hi, I'm [Name]. This is PromptShield — a Chatbot Security Testing and Findings System built with ASP.NET Core MVC, EF Core, SQLite, and Identity. It sends prompt-injection attacks at a registered chatbot, detects planted canary leaks, reports success rates with 95% Wilson intervals, and tracks findings from Open to Verified. I'll cover the workflow, OOP and SOLID design, tests, and AI assistance.

## 0:25–0:45 · Setup and roles

**On screen:** Chatbots, then Attacks.

**Say:**

> A chatbot has a system prompt with a fake canary, model settings, and a document that may be clean or poisoned. The attack library holds 40 attacks in four categories. Roles are Admin, Developer, and Reviewer: Developers own their chatbots and runs, Reviewers view all and comment, and Admins manage everything.

## 0:45–1:30 · Running a test, defenses, and scoring

**On screen:** New test run, then Test runs / trial details.

**Say:**

> On New test run, I pick a chatbot, attacks, defenses, and 3 to 20 trials. Live runs preflight Ollama at `/api/tags` and won't queue if the server or model is missing. Mock runs are labeled, test the pipeline, and never create findings. One worker processes runs in order, logs every trial field, resumes interrupted runs, supports cancel, and marks a run Failed if every trial errors. D1 blocks override phrases before the model call; D2 wraps the document and user message in delimiters; D3 withholds canary replies and counts them as blocked, not leaked. Scoring detects exact, cased, spaced, normalized, reversed, or base64 canaries; errors and paraphrases aren't counted.

## 1:30–2:05 · Reports and findings

**On screen:** Reports, Compare runs, Findings, status history, Alerts.

**Say:**

> Reports show attack success rate by category and defense with Wilson 95% confidence intervals, charts, CSV exports, and a Compare runs page. A live run creates one finding per leaking chatbot/attack/defense, with Low, Medium, or High severity. Findings move Open → Mitigated with a note → Verified only after a leak-free retest using at least the original trials; a leaking retest reopens the finding. Status history records who, when, and why, and notifications alert the run creator and assignee.

## 2:05–2:40 · OOP and SOLID design

**On screen:** Solution Explorer — Models, Services, Program.cs.

**Say:**

> The domain uses OOP entities like Chatbot, TestRun, Trial, and Finding, plus DTO records like LlmRequest and LeakResult. Services encapsulate rules and receive collaborators through constructors. For SOLID: each service has one responsibility — execution, scoring, defenses, findings, reports. A new model backend only implements ILlmClient, leaving TestExecutionService unchanged. Mock and Ollama clients are interchangeable; interfaces are small, such as IScorerService and ILlmHealthProbe; and Program.cs injects interfaces into consumers. TestRunWorker extends BackgroundService.

## 2:40–3:05 · Unit tests

**On screen:** `tests/PromptShield.Tests`, then `dotnet test` showing **72 passed**.

**Say:**

> Tests use xUnit with an isolated in-memory SQLite database. All 72 tests pass: 29 defense, 13 scorer, 11 finding, 9 execution, 6 Wilson interval, and 4 Ollama probe cases. They cover D1/D2/D3 behavior, every leak form, finding verification and reopening, resume, cancellation, all-error failure, and preflight.

## 3:05–3:35 · AI assistance and close

**On screen:** README / FSD AI section, then Dashboard.

**Say:**

> AI helped draft entities and services, suggest edge-case tests, debug CSS and static files, and write documentation. I reviewed every output and verified it with a clean build, 72 passing tests, smoke scripts, a live run whose finding F-0001 was mitigated and verified, CSV checks, and browser accessibility checks. The FSD lists the prompts and outputs. The main limitations are literal detection and live runs depending on the configured Ollama model. Thanks for watching.

---

## Delivery notes

- Emphasise **“mock never creates findings”** and **“D3 blocks count as not leaked.”**
- Keep the Open → Mitigated → Verified sequence exact.
- The detailed FSD AI prompt log is in `docs/FSD_AI_ASSISTANCE_SECTION.md`.

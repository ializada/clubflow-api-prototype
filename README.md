# ClubFlow

ClubFlow helps a student club publish events, manage registrations, and prepare event checklists. The backend uses ASP.NET Core, EF Core, and SQLite.

## Run ClubFlow

Use the .NET 10 SDK, Node.js 20.11 or later, and PowerShell 7. From the repository root:

```powershell
$env:Demo__Password = Read-Host 'Enter a local demo password' -MaskInput
dotnet run --project src/ClubFlow.Api
```

Choose a local password with at least six characters, including upper- and lowercase letters, a number, and a symbol. The development startup creates the SQLite database in `src/ClubFlow.Api/App_Data`, applies migrations, and seeds sample events and accounts when a demo password is supplied. Seeded accounts are `organizer@example.test`, `attendee1@example.test`, and `attendee2@example.test`. The seed password is used at account creation. Set `ConnectionStrings__ClubFlow` to use a different SQLite file.

In a second terminal:

```powershell
cd frontend
npm ci
npm run dev
```

Open [ClubFlow at localhost:5173](http://localhost:5173). The browser uses the Vite proxy to reach the API on port 5024.

Set `$env:Ai__ApiKey = Read-Host 'Enter the Gemini API key' -MaskInput` in the backend terminal before starting the API to test AI draft and revision. The default model is `gemini-3.5-flash-lite`, which can be overridden with `Ai__Model`. When suggestions are unavailable, organizers can still edit and save manually. [Gemini API key setup](https://ai.google.dev/gemini-api/docs/api-key)

The development greeting is at [localhost:5024/api/v1/greeting](http://localhost:5024/api/v1/greeting). Prometheus metrics are served at `/metrics`. The API has session sign-in, event management, registrations, and AI-assisted checklists.

## Run the tests

```powershell
dotnet test ClubFlow.sln
```

The integration suite uses temporary SQLite databases, real Identity sessions, and a deterministic AI provider. It checks persistence, registration concurrency, permissions, antiforgery, checklist approval, and provider fallback.

Run the production frontend build and browser tests from `frontend`:

```powershell
npm ci
npm run build
npx playwright install chromium
npm run test:e2e
```

Set `CLUBFLOW_BROWSER_CHANNEL=chrome` to use an installed Chrome. The browser suite starts its own API and frontend on ports 15204 and 15173. It verifies the event, registration, and cancellation flows through the real API, plus checklist approval and manual fallback.

With the backend running on a seeded demo database, run `pwsh -File scripts/Measure-ChecklistAi.ps1` to evaluate six fixed draft and revision cases. The script prints valid-output rate, median successful latency, and the suggestions for review. Record the configured model and check whether each output is relevant to the event and revision request.

For the dashboard, alerting, Telegram setup, and demo sequence, see the [monitoring and demo runbook](docs/demo-runbook.md).

See the [final-project design](docs/final-project-design.md) for the API contract, schema, and work owners. The [Assignment 2 preservation branch](https://github.com/ializada/clubflow-api-prototype/tree/assignment2-rest-api-for-kamila) contains the original API, mock bearer tokens, and HTTP verification scripts. See [CONTRIBUTORS.md](CONTRIBUTORS.md) for credits.

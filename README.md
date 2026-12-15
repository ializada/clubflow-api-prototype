# ClubFlow

ClubFlow helps a student club publish events, manage registrations, and prepare event checklists. The backend uses ASP.NET Core, EF Core, and SQLite.

## Run the backend

Use the .NET 10 SDK. From the repository root in PowerShell:

```powershell
$env:Demo__Password = Read-Host 'Enter a local demo password' -MaskInput
dotnet run --project src/ClubFlow.Api
```

Choose a local password with at least six characters, including upper- and lowercase letters, a number, and a symbol. The development startup creates the SQLite database in `src/ClubFlow.Api/App_Data`, applies migrations, and seeds sample events and accounts when a demo password is supplied. Seeded accounts are `organizer@example.test`, `attendee1@example.test`, and `attendee2@example.test`. The seed password is used at account creation. Set `ConnectionStrings__ClubFlow` to use a different SQLite file.

The development greeting is at [localhost:5024/api/v1/greeting](http://localhost:5024/api/v1/greeting). Prometheus metrics are served at `/metrics`. The database milestone includes event creation, editing and publishing, registration and cancellation, and approved checklist storage. Browser sign-in and AI actions are the next integration block. The backend suite uses isolated test identities.

## Run the tests

```powershell
dotnet test ClubFlow.sln
```

The integration suite uses temporary SQLite databases. It checks persisted data after restart, role and registration ownership boundaries, and competition for the last seat.

See the [final-project design](docs/final-project-design.md) for the API contract, schema, and work owners. The [Assignment 2 preservation branch](https://github.com/ializada/clubflow-api-prototype/tree/assignment2-rest-api-for-kamila) contains the original API, mock bearer tokens, and HTTP verification scripts. See [CONTRIBUTORS.md](CONTRIBUTORS.md) for credits.

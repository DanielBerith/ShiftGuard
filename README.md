# ShiftGuard

Backend for staff rosters that checks every assignment against labour rules before it is saved.

.NET 10 minimal APIs · EF Core 10 + SQLite · Domain / Application / Infrastructure / Api · xUnit.

## Run it

Prerequisite: .NET 10 SDK (pinned to the 10.0.3xx band by `global.json`).

```bash
dotnet tool restore                                   # installs the repo-local dotnet-ef
dotnet build ShiftGuard.slnx                          # warnings are errors
dotnet test ShiftGuard.slnx                           # unit + integration tests
dotnet run --project src/ShiftGuard.Api               # http://localhost:5263
```

On startup the API applies migrations to `src/ShiftGuard.Api/shiftguard.db` and, in Development,
seeds sample data (six employees in three roles, next week's roster with three uncovered shifts).
Delete the `.db` file to start fresh. The OpenAPI document is at `/openapi/v1.json` in Development,
and `src/ShiftGuard.Api/ShiftGuard.Api.http` has ready-made requests.

Add a migration after changing the model:

```bash
dotnet dotnet-ef migrations add <Name> --project src/ShiftGuard.Infrastructure --output-dir Persistence/Migrations
```

## API

| Method | Route | Notes |
|---|---|---|
| GET/POST | `/api/employees` | |
| GET/PUT | `/api/employees/{id}` | |
| GET | `/api/shifts?from=&to=` | inclusive, by start date |
| POST | `/api/shifts` | new shifts are unassigned; 409 inside a published week |
| GET/PUT/DELETE | `/api/shifts/{id}` | editing an assigned shift re-runs the rules |
| PUT/DELETE | `/api/shifts/{id}/assignment` | 422 lists every broken rule |
| GET | `/api/weeks/{date}/validation` | all violations + uncovered shifts |
| POST | `/api/weeks/{date}/publish` | only when validation is clean; locks the week |
| GET | `/api/weeks/{date}/hours` | regular vs overtime per employee |
| GET/PUT | `/api/settings` | rule limits |
| GET | `/api/audit?entityId=&take=` | newest first |

`{date}` can be any day; the endpoint works on the roster week containing it. Errors are RFC 7807
problem details with a stable `code`: 400 invalid input, 404 not found, 409 conflicts with state
(published), 422 roster rules broken (with `violations`, and `uncoveredShifts` on publish).

## Rule semantics

| Rule | Seed value | How it is measured |
|---|---|---|
| No overlapping shifts | – | actual clock time; back-to-back is not an overlap |
| Role must match | – | case-insensitive (`nurse` = `Nurse`) |
| Max hours per day | 12h | all of a shift's hours count on the day it **starts** |
| Max hours per week | 48h | roster week from `WeekStartsOn` (Monday); shifts count in the week they start |
| Min rest between shifts | 11h | gap to the nearest previous and next shift, on clock time |
| Max consecutive days | 6 | a day is worked if a shift starts on it; runs cross week, month and year ends |

A shift whose end time is earlier than its start time finishes the next day (22:00-06:00).
Start time equal to end time is rejected. All times are local in a single time zone.

## Architecture

- **Domain** – entities, the six rules, roster validation, publishing, hours split. No dependencies.
  Rules work on `ShiftSlot` values, so proposed changes are checked before anything is modified.
- **Application** – use-case services, repository and unit-of-work ports, `Result` errors, audit handlers.
- **Infrastructure** – EF Core/SQLite, repositories, domain event dispatch, migrations, seeding.
- **Api** – thin endpoint groups that bind input, call a service and map the result to HTTP.

Time always comes from `TimeProvider` (the tests use `FakeTimeProvider`).

### Extension points

- **New rule**: add a class implementing `IAssignmentRule` in `ShiftGuard.Domain/Rules`. It is
  registered automatically and used by both assignment checks and week validation. Declare the dates
  it needs in `RequiredWindow`; the application loads exactly that history.
- **Rules that need more facts** (leave, availability, public holidays): add properties to
  `AssignmentContext` and have `AssignmentChecker` / `RosterService` load them.
- **Domain events**: `ShiftAssignmentChanged` and `RosterPublished`. Implement
  `IDomainEventHandler<T>` in the Application assembly and it is picked up automatically. Handlers
  run inside the unit of work just before commit (audit uses this to save atomically). For email or
  push notifications, write an outbox row in the handler and send after commit.
- **User accounts**: replace the `ICurrentUser` default; audit and publish already record the actor.
- **Multiple sites / time zones**: `RosterSettings` is a single row keyed by id, ready for a site key;
  all time maths lives in `ShiftSlot.StartsAt/EndsAt`.

## Known limitations (v1)

- Every write runs its rule checks and save in one transaction (`IUnitOfWork.InTransactionAsync`). On SQLite
  that is `BEGIN IMMEDIATE`, which serialises writers, so simultaneous conflicting assignments cannot both
  pass (see `ConcurrencyApiTests`). Moving to another database needs an equivalent lock or isolation level.
- There is no optimistic concurrency on edits: if two managers edit the same shift, the last save wins.
- Changing settings or an employee's role does not revalidate existing assignments; week validation
  reports them and publishing is blocked until they are fixed.
- Employees cannot be deleted yet (shifts reference them).

## License

[MIT](LICENSE)

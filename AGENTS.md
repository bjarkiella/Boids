# Boids

Flocking simulation and predator game. .NET 8, MonoGame 3.8 (DesktopGL), Gum for UI.

## Commands
- Build: `dotnet build`
- Run: `dotnet run`
- Test: `dotnet test` (xUnit, `Boids.Tests/`)
- Benchmark: `dotnet run -c Release --project Boids.Bench [-- 500 5000]` times `BoidManager.Update` headless. Run before and after changes to flocking or boid update code.

`Boids.csproj` sits at the repo root and compiles every `**/*.cs` below it. A new project under the root needs a `<Compile Remove="<Folder>/**" />` entry in `Boids.csproj`, like `Boids.Tests` and `Boids.Bench` have. Classes are `internal`; tests reach them through `InternalsVisibleTo`.

## Code style
- **Namespaces** mirror the folder structure (`Boids.Boids`, `Boids.Shared`, `Boids.Player`).
- **Naming**: PascalCase for public/internal members, `_camelCase` for private fields.
- **Access**: prefer `internal` for classes and methods.
- **Types**: expression-bodied members for simple getters; properties over public fields.
- **Primary constructors** for entity classes (see `BoidEntity`, `PlayerEntity`).
- **Errors**: throw descriptive exceptions with messages (see `SteerFromEdge`).
- **Constants** live in static classes per domain (`BoidConstants`, `PlayerConstants`).
- **Imports**: MonoGame types first, then internal namespaces in logical order.
- **Comments**: minimal; only for non-obvious logic, or commented-out code under consideration.

## Architecture
- Entities inherit from `BaseEntity` for shared kinematics.
- Static helpers sit in `Utils` (math, random).
- Managers own collections (`BoidManager`).

## `.agent/`
Local, gitignored notes from the user:
- `Resources/`: docs, reference material, diagrams
- `Screenshot/`: visual artifacts for debugging or requirements
- `Tasks/`: work-in-progress notes for multi-session efforts
- `Learning/`: architecture lessons and task drafts
- `obsolete/`: parked material; read only when asked

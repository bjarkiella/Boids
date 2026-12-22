# Agent Instructions for Boids Project

## Build/Run/Test Commands
- **Build**: `dotnet build`
- **Run**: `dotnet run`
- **Clean**: `dotnet clean`
- **No tests configured** - project has no test suite

## Technology Stack
- **Framework**: .NET 8.0 / MonoGame 3.8 (DesktopGL)
- **Language**: C# with modern features (primary constructors, expression bodies)

## Code Style & Conventions
- **Namespaces**: Mirror folder structure (e.g., `Boids.Boids`, `Boids.Shared`, `Boids.Player`)
- **Naming**: PascalCase for public/internal members, _camelCase for private fields
- **Access modifiers**: Prefer `internal` for classes/methods, use private fields with underscore prefix
- **Types**: Use expression-bodied members for simple getters, properties over public fields
- **Primary constructors**: Use for entity classes (see `BoidEntity`, `PlayerEntity`)
- **Error handling**: Throw descriptive exceptions with messages (see `SteerFromEdge` validation)
- **Constants**: Static classes for grouped constants (e.g., `BoidConstants`, `PlayerConstants`)
- **Imports**: MonoGame types first, then internal namespaces in logical order
- **Comments**: Minimal - only for non-obvious logic or commented-out code under consideration

## Architecture Patterns
- Entity inheritance from `BaseEntity` (composition for shared behavior)
- Static utilities in `Utils` class for math/random operations
- Manager pattern for collections (`BoidManager`)

## Additional notes
- This repo contains a folder called .agent/ This folder contains further information from the user.
- Only read the two latest summaries when requested
- When I write summaries, I try to keep it short

## Additional Instructions

**Folder structure:**
```
.agent/
├── Resources/   # Documentation, reference materials, diagrams
├── Screenshot/  # Visual artifacts for debugging or requirements
└── Tasks/       # Work-in-progress notes for multi-session efforts
```

**Git policy:** The user handles all git operations (commits, pushes, branching, merging) manually. The agent should NEVER run git commit, git push, git merge, git rebase, or any other git write commands. Read-only git commands (git status, git diff, git log) are allowed.

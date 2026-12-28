# AGENTS.md — MtgSoloSports

Instructions for coding agents. The AutonomousWork task specification defines **what** to build; this file defines repository-level constraints for **how** to build it.

## Project overview

MtgSoloSports is a local single-user sports simulation using MTG creature cards as athletes. It runs as an ASP.NET Core application on localhost with a React/Vite frontend and will persist independent universes in SQLite.

## Project facts

**General rules:** when a read-only `control/` checkout is present, read
`control/rules/coder.md` before planning or coding. The facts below say what those
rules mean in this project. If you find a fact is wrong, report it. Don't change it
as part of another task.

| Fact | Here |
|---|---|
| Who uses it, and where | One person, on their own computer |
| What grows | Everything recorded per season: rounds, stages, standings, cups, honours, records and story events. About 15 MB a season |
| Realistic large size | 50 seasons in one save. Pages must stay quick to open at that size |
| Stays small | Rules, leagues and the number of saves |
| What the user sees | Web pages, used daily. Dashboard, Live and Records matter most |
| What must never break | Saved universes, repeatable simulation results and recorded history |
| CI time target | 15 minutes. It was about 22 in December 2026 |

## Architecture — normative

1. **Vertical slices are mandatory.** Organize application code by feature/use case, not Domain/Application/Infrastructure layers.
2. **No MediatR.** Endpoints call feature handlers directly (`Endpoint -> Handler`). Do not add mediator/CQRS frameworks.
3. Do not add generic repository, generic service, UnitOfWork, message bus, microservice or distributed-cache abstractions.
4. A feature should keep endpoint/contracts/handler/feature-specific query or persistence logic close together under `Features/<Area>/<UseCase>`.
5. Shared code is allowed only for genuinely global concepts. The main deliberate shared area is `SimulationKernel`.
6. `SimulationKernel` must remain pure: no HTTP, React, EF Core, SQLite, filesystem, clock or network dependencies.
7. All sporting randomness must come from the versioned simulation RNG. Never use `Random.Shared`, `new Random()`, GUID ordering, current time or database ordering as game randomness.
8. Sporting math uses fixed-point integers. Never use `double`/`float` for points, bonus, rankings or selection scores.
9. Rules affecting sporting outcomes are stored/versioned with each save. Changing defaults must not silently change existing universes.
10. Simulation and presentation are separate. Animated reveal/replay must consume persisted immutable results and must never resimulate a round.
11. Fundamental invariant failures abort the mutation; never silently repair corrupted sporting state.

## Expected backend layout

```text
src/MtgSoloSports/
  Features/
    Saves/
    Catalog/
    Universe/
    Simulation/
    Leagues/
    Superleague/
    Cups/
    Athletes/
    History/
    Dashboard/
    Records/
  SimulationKernel/
  Persistence/
  Shared/
```

Tests mirror feature paths under `tests/MtgSoloSports.Tests/Features/...` when the test project is introduced.

## Build / verification

Repository-wide verification, once the foundation task adds the test project and lock files:

```bash
dotnet restore MtgSoloSports.slnx --locked-mode
dotnet build MtgSoloSports.slnx --configuration Release --no-restore
dotnet test MtgSoloSports.slnx --configuration Release --no-build --no-restore
dotnet format MtgSoloSports.slnx --verify-no-changes --no-restore
npm ci --prefix src/MtgSoloSports.Web
npm run typecheck --prefix src/MtgSoloSports.Web
npm run lint --prefix src/MtgSoloSports.Web
npm run build --prefix src/MtgSoloSports.Web
```

Before lock files exist, use ordinary restore/install only for the repository-bootstrap task.

## Quality gates

- .NET 10, nullable and implicit usings are repository-wide.
- Warnings are errors.
- Keep `AnalysisLevel` numerically pinned.
- Centralize NuGet package versions in `Directory.Packages.props`.
- Use a small curated analyzer set rather than a huge opinionated rule pack.
- Add/update deterministic tests for behavior changes.
- Do not depend on wall clock, network or external MTG services in simulation tests.

## Persistence

- One SQLite database per save.
- RNG state commits in the same transaction as generated simulation results.
- Frequently queried statistics should be normalized/projection data.
- Detailed historical round replay should use immutable compact payloads rather than one database row per athlete placement.
- Database-schema migration and game-rule migration are separate concepts.

## Frontend

- Organize React by feature under `src/MtgSoloSports.Web/src/features` as functionality appears.
- Animation-only state stays in React and is never persisted as sporting state.
- Prefer local feature components; move to shared UI only after real reuse emerges.
- Dark presentation is the default direction, with sports-database screens for history and expressive card-based presentation for live rounds.

## Testing — normative

- Test selection is mandatory: pure kernel tests for sporting math, handler/database tests for single events, HTTP contract tests through the real pipeline, and from-scratch lifecycle proofs only when the simulated history is the subject. See `docs/testing.md`.
- Never add avoidable full-season/multi-season/qualifier setup. Fork the cheapest applicable prepared save in `SharedSaveTemplates` when that history is incidental setup; keep the named action, regression trigger, seeds, RNG expectations and assertions executing in each test.
- Seed-specific golden, rule-version and determinism coverage stays pinned; a canonical template must not silently replace those seeds or versions.
- Templates are built once per test process through production handlers and forked into isolated temp roots; consumers mutate only their fork and delete their root. Do not copy live WAL state, share live contexts, or commit SQLite snapshots.
- Keep at least one normal-suite from-scratch path per critical lifecycle transition. Do not hide, skip, gate, or thin ordinary correctness coverage to improve timing.
- Verify with `dotnet test ... --logger "trx;LogFileName=timing.trx"` plus `python3 scripts/test-timing.py <trx> --top 20`, and run changed classes alone from a fresh process. Full backend suite remains a PR check.

## Project agent skills

Reusable skills live in `.opencode/skills/` and are discovered by OpenCode on demand. Use them alongside, never instead of, the repository's architecture, deterministic-simulation, and autonomous-worker rules above.

- **`ponytail`** (DietrichGebert/ponytail): load for implementation, bug fixes, refactoring, dependency choices, and code review. Prefer its **full** (default) mode: solve the entire task with the smallest maintainable change, without skipping tests, validation, accessibility, or sporting invariants.
- **`frontend-design`** (anthropics/skills): load for new React UI and visual/UX refinements. Preserve the game's existing dark, sports-statistics aesthetic unless a task explicitly calls for a redesign. Make information hierarchy, legibility, responsiveness, and intentional interaction the focus; do not redesign unrelated panes.
- **`web-design-guidelines`** (vercel-labs/agent-skills): load when reviewing frontend changes and before considering a significant UI task complete. Check keyboard/focus behavior, semantic markup, contrast, reduced motion, overflow, responsive layout, and usable empty/loading/error states. The upstream skill fetches current guidelines; if they cannot be retrieved, still perform the local checks and report the limitation.

For frontend work, prefer existing CSS, React components and native browser features. Do not introduce Tailwind, shadcn/ui, animation libraries, or a new component library solely because a design skill suggests one. The design skills guide choices; the task scope and repository constraints control implementation.

Upstream references: [Ponytail](https://github.com/DietrichGebert/ponytail/tree/main/skills/ponytail), [Frontend Design](https://github.com/anthropics/skills/tree/main/skills/frontend-design), [Web Design Guidelines](https://github.com/vercel-labs/agent-skills/tree/main/skills/web-design-guidelines). The Ponytail MIT and Frontend Design Apache 2.0 license texts are included beside those skills.

## Autonomous worker rules

- Implement exactly one dispatched task from the read-only `control/` checkout.
- Never edit `control/`, task requirements, priorities or future tasks.
- Work on the workflow-prepared `autonomous/<TASK-ID>` branch from `main`; reuse its existing local/remote work on retries.
- During the OpenCode model session, GitHub publication is intentionally separated from implementation. Make meaningful **local commits**, but never run `git push`, create/reopen/ready/merge a PR, or mutate remote refs.
- The post-worker recovery step is the only normal publisher. It pushes the committed HEAD to `autonomous/<TASK-ID>`, creates/reuses the PR, and controls PR readiness.
- Use `gh` read-only during normal implementation. The only model-session GitHub mutation allowed is the protocol-defined machine-readable disagreement comment in correction mode when a trusted blocking review is genuinely wrong.
- Before finishing, leave all intended changes committed locally and the working tree clean (excluding the read-only `control/` checkout). Do not create a second branch for publication.
- Load and follow the `autonomous-worker-git-boundary` repo skill before git/GitHub operations.
- Never merge, force-push or inspect/reconstruct workflow credentials.
- Changes outside the dispatched vertical slice should be rare and explicitly justified.

## Documentation

The authoritative product/design context is in `docs/`. Keep docs synchronized when a task intentionally changes rules, architectural constraints or the data model.

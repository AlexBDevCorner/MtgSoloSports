# Technical Design v1

## 1. Architectural style

MtgSoloSports is a **vertical-slice modular monolith**. It is intentionally not split into horizontal Domain/Application/Infrastructure projects.

A coding agent implementing one use case should normally find the endpoint, contracts, handler, feature-specific query/persistence code and tests together under one feature directory. Shared abstractions are introduced only after genuine cross-feature reuse.

**MediatR is explicitly prohibited.** The standard control flow is direct `Endpoint -> Handler`.

## 2. Technology baseline

- .NET 10 / ASP.NET Core Minimal APIs
- React + TypeScript + Vite
- SQLite via EF Core (introduced by implementation task)
- System.Text.Json
- localhost/browser; no desktop shell
- no auth, accounts, cloud, multiplayer or remote database

Production/local packaging serves the built React UI from ASP.NET Core. During development Vite proxies `/api` to the backend.

## 3. Backend organization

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
    Random/
    Scoring/
    Bonus/
    TieBreaking/
    Rules/
    Invariants/
  Persistence/
  Shared/
```

A typical slice:

```text
Features/Superleague/RunQualifier/
  Endpoint.cs
  Request.cs
  Response.cs
  Handler.cs
  QualifierResult.cs
  Persistence.cs
```

A slice may use EF Core directly. Do not create generic repositories, generic service layers, UnitOfWork abstractions or framework-driven CQRS.

## 4. Simulation kernel

`SimulationKernel` contains deterministic pure sporting mathematics and does not reference HTTP, EF Core, SQLite, filesystem, React, clock or network.

Core operations include round scoring, stage ranking, bonus/decay, tie-breaking, Cup selection/allocation and invariant checks.

## 5. RNG

Do not persist the behavior of `System.Random` as part of a save format. Implement a small explicit versioned deterministic PRNG, e.g. `Pcg32V1`, and persist algorithm + state.

No feature may use `Random.Shared`, create ad-hoc `Random`, shuffle by GUID, use current time, or rely on database row order for sporting randomness.

RNG state and generated result are committed in the same database transaction.

## 6. Fixed-point math

Do not use `double`/`float` for sporting calculations.

Recommended representation:

- bonus in thousandths of a percent (`100 == 0.100%`);
- points in thousandths (`77 points == 77_000`).

Example: `77_000 * 100_370 / 100_000 = 77_284` for a 0.370% bonus (truncated to thousandths).

This keeps simulation deterministic across runtime/database behavior.

## 7. Versioned rules snapshot

Each save owns an immutable rules snapshot containing at least league size, stages/rounds, scoring table, bonus tables, Superleague bonus multiplier, bonus decay and Cup selection weights.

Rules v2 (tiered feeder model) keeps the same sporting core and replaces the single integer Superleague multiplier with an explicit per-tier rational scale (Superleague 2/1, Feeder 1 1/1, Feeder 2 1/2, Feeder 3 1/4) stored in the snapshot. v1 snapshots stay readable through the v1 compatibility path; new saves use v2. League rows carry an explicit feeder division (None/First/Second/Third) with a unique index on (season, kind, division, color) so tiers never depend on league-name parsing. New tiered saves start Season 1 with 24 feeders (F1/F2/F3 per color, 96 active / 160 pool per color, 768 active globally); the inaugural Superleague still forms from F1 only (8 × 4 = 32) with F2/F3 carrying over. Existing v1 saves (8 feeders, 256 active) stay openable and enter tiered rules only via the explicit v1→tiered sporting upgrade at a CupComplete boundary, which persists new rules, F2/F3 leagues, memberships, RNG-after and 512 TierUpgradeSeed movements atomically and is idempotent across retry.

Application defaults may evolve, but existing saves do not silently change sporting mathematics.

## 8. Storage model

Each save is a separate SQLite database file. A separate application catalog database may hold imported global MTG metadata.

The save copies the metadata required for its 2,048 selected athletes so future catalog changes cannot rewrite history.

Catalog schema lifecycle (MSS-147):

- The catalog database is created and migrated through EF Core migrations (`CatalogSchemaMigrator`) on two paths only: the import path (the only path that creates the file) and a once-per-process read gate — the first read against an existing file adopts or migrates it before any query can hit a raw schema error. Every later read opens a plain connection with no schema round-trip and treats a missing file as an empty catalog; a failed verification is never cached, so reads stay loud until the file is fixed.
- Catalogs created before migrations existed (plain `EnsureCreated` schema, no history table) are adopted by verifying the pre-migration column set and baselining them onto the initial migration, without data loss and without a silent auto-recreate. Both creation and migration paths verify the persisted shape against the current model, so a stale migration fails loudly instead of surfacing later as runtime errors.
- A catalog containing migrations this application does not know (created by a newer version), or whose persisted shape cannot serve the current model, fails loudly with `CatalogSchemaIncompatibleException` (HTTP 500 carrying delete-and-re-import guidance) on import, catalog stats and save creation; the catalog is fully re-importable and saves keep their own snapshots.
- Catalog connections run the same per-connection pragmas as saves (foreign keys on, bounded busy timeout) through a catalog connection interceptor; saves additionally re-apply the WAL-recommended `synchronous=NORMAL` on every open because SQLite resets it to `FULL` per connection, making the save interceptor the single owner of that documented intent. WAL journal mode is a file-persisted property applied once at schema creation/baselining — identical to saves, which also set WAL per file at creation — so per-connection code only re-applies settings SQLite resets on each connection.

Important durable concepts:

- SaveMetadata / RulesSnapshot
- Athlete / AthleteCreatureType
- Season / Competition / SeasonMembership
- Stage / StageStanding / SeasonStanding
- Round (one row per round with detailed compact payload)
- AthleteSeasonBonus
- AthleteSeasonSummary / career projections
- Movement
- CupTeam / CupAppearance
- Honour
- StoryEvent
- SimulationOperation

## 9. Historical round storage

Do **not** create one SQL row per athlete placement. A normal post-Season-1 year already contains roughly 147k league placements.

Persist one `Round` row plus a compact immutable compressed payload containing each athlete's shuffle position, base points, active bonus, final points, cumulative before/after score and rank movement. JSON + Brotli is acceptable for v1.

Frequently queried aggregates/standings/career totals stay normalized so ordinary statistics never need to decompress raw round history.

## 10. Bonus persistence

Aggregate bonus per athlete per season rather than persisting every +0.01 contribution as its own row. Current-stage earned bonus remains pending until the next-stage activation boundary. Only the most recent five seasons contribute to effective bonus under v1 decay.

## 11. State machine and commands

The backend owns legal progression. Representative states/transitions:

`SeasonInProgress -> StageCompleted -> NextStage/SeasonCompleted -> ChaosCup (eligible seasons: SelectChaosCup -> RunChaosCup) -> SuperleagueMovement -> Qualifier -> Rebalance -> Cup -> SeasonFinalization -> NextSeason`

Season 1 has a special inaugural-Superleague transition. Chaos activation is save-specific (new saves from Season 1; pre-Chaos saves backfill to max season + 1) with format version 1.

Canonical commands:

- AdvanceRound
- CompleteCurrentStage
- CompleteStageForAllLeagues
- AdvanceToNextEvent
- CompleteSeason
- SimulateSeasons

Higher-level commands must be behaviorally equivalent to executing the same underlying lower-level operations one by one.

## 12. Transactions and concurrency

Interactive round: one transaction. Fast stage: all 16 rounds + stage standing + bonus award in one transaction. Bulk simulation commits at safe stage/postseason boundaries.

Only one mutating simulation operation may run per save at a time (simple in-process per-save lock). Read-only queries may run concurrently.

## 13. Operation journal and recovery

Every mutating command records a `SimulationOperation` with operation type, state boundary, rules version and RNG before/after. This is diagnostic/recovery data, not user-facing undo.

SQLite transactions protect against crash partial writes. A technical checkpoint may be added for large operations/migrations; normal gameplay does not rewind sporting results.

Save portability and technical checkpoints (MSS-030):

- A save exports as a portable ZIP artifact containing the SQLite save database (`save.db`) plus `manifest.json` version metadata (save id, schema/rules versions, RNG algorithm/version, checksum). The artwork cache is not embedded.
- Import validates archive shape, checksum, identity, and schema/rules compatibility in staging before touching live files, migrates older database schemas forward on the staged copy, and never silently overwrites another save (an existing save id requires explicit overwrite, which first creates a verified checkpoint).
- Technical recovery checkpoints (`{savesRoot}/checkpoints/{saveId}/{checkpointId}.db` plus a checksum/identity sidecar) are created and verified before destructive schema migrations, import overwrites, and for large operations; restore re-verifies the checkpoint, backs up current state first, and is technical crash/migration recovery, not gameplay rewind. The normal UI exposes export/import only and never checkpoint restore.
- Database-schema migration (EF Core tables, `SaveSchemaMigrator`) and game-rule migration (sporting mathematics, `SaveRulesCompatibility`) are separate: schema migration proves the rules snapshot is byte-identical before/after and rolls back to the verified checkpoint on failure.
- New saves are created at the current schema baseline (MSS-149, `SaveSchemaBaseline`): one committed DDL batch captured from a full chain replay produces the exact chain-result schema (columns in chain order, indexes, checks, EF bookkeeping tables) in a single step, and stamps the covered `__EFMigrationsHistory` rows, so fresh saves never replay the historical migration chain and are indistinguishable from fully migrated saves afterwards. Existing saves keep migrating through the full chain with the checkpoint/rollback flow unchanged. A stale baseline — migrations defined newer than the artifact — fails loudly at save creation, and the baseline is proven schema-identical to a full chain replay by an ordinary suite test. The migration artifact policy (toolchain-generated snapshot, a `.Designer.cs` companion for every migration, baseline regeneration) is documented where migrations live (`Persistence/Saves/Migrations/README.md`).

File-replacement ordering (MSS-148):

- Every path that replaces or removes a live save file holds the per-save gates in one fixed order — mutation, then migration, then snapshot — with snapshot captures nesting inside the mutation/migration holders (restore, import overwrite, delete). No read or snapshot ever observes a half-replaced file through these gates, and gateless metadata readers are safe because the file bytes on the path are always a complete database.
- Within that gate order, the discarded live file's SQLite companion files (`-wal`, `-shm`, `-journal`) are deleted immediately before the new main database moves in (restore staging move, import copy, fresh import move). A reader that opens the path while a new main sits beside the previous file's stale `-wal` pairs them, which SQLite documents as undefined behavior: stale committed frames replay over the new pages. Deleting companions first can only drop frames the pre-replacement safety checkpoint already captured, so the landed content is always the intended checkpoint and no stale WAL can outlive the replaced main file.

## 14. Invariants

Cheap structural invariants run before mutation commit, including league sizes, no duplicate active athlete, no active athlete in pool, qualifier counts, valid season phase and valid color/nationality rules.

Invariant failure aborts. Never silently repair impossible sporting state.

Corrupted sporting state has its own HTTP failure class (MSS-144): handlers/persistence throw `Shared/SaveCorruptionException` and every endpoint catch chain maps it to `500` with the corruption message, while argument validation stays `ArgumentException`->`400`, user-retryable lifecycle conflicts stay feature `ConflictException`->`409`, and a missing save stays `404`. Pure-kernel calls whose inputs are persisted rows (stage-round and season accumulation/ranking) are wrapped at the handler boundary so kernel invariant failures over saved data also surface as `SaveCorruptionException` instead of escaping as client errors. Legacy-save signals are typed rather than message-sniffed: an exact `no such table` condition on a pre-feature schema (for example `SavePredatesChaosActivationException`) keeps the legacy chain/defaults, while a missing-column defect on an already-migrated save propagates loudly and is never swallowed by an activation backfill. `SaveCorruptionException` deliberately does not derive from `InvalidOperationException` so an un-audited catch filter can never downgrade a corruption signal to a client error.

## 15. Superleague/rebalancing slices

Keep postseason movement split into focused slices such as:

- ResolveAutomaticMovement
- RunQualifier
- BuildNextSeasonRoster
- RebalanceFeederLeague

The core identity is always `16 safe + 8 champions + 8 qualifier = 32`.

### Postseason events played round by round

The qualifier (`qualifier`, 32 × 16 rounds), Color Cup individual
(`color-cup-individual`, legacy 32 × 16; phased 16×32 + 16×16 with full
carryover via the Cup-specific two-phase orchestrator in MSS-120, per-round
`FormatVersion` 0 legacy versus 1 phased), Color Cup team (`color-cup-team`, 4 groups ×
8 rounds) and Type Cup team (`type-cup-team`, 4 groups × 8 rounds) can be
played one round at a time, exactly like league rounds. The Type Cup team event
uses explicit tournament identity (`TournamentPhase` 0/1/2 plus
`QualificationGroup` alongside rank `GroupNumber`) so future qualification and
Final stages cannot collide; current single-field rows store legacy 0/0.
Tiered saves resolve
16 additional feeder qualifiers (8 F1↔F2 plus 8 F2↔F3, each 16 athletes × 16
rounds) as one-shot events in canonical order via `POST
…/qualifiers/{boundary}/{color}` or together via `POST …/qualifiers/run-all`;
all 17 read back through `GET …/qualifiers` with boundary/color identity for
the MSS-060 overview. The Dashboard lifecycle keeps one `RunQualifier` step
for the whole phase in both modes. Round-by-round play:

- Step slices `POST …/superleague/qualifier/rounds/next`,
  `…/cups/color/individual/rounds/next`, `…/cups/color/team/rounds/next` and
  `…/cups/type/team/rounds/next` play exactly one round under the per-save
  lock and commit the round payload with the RNG-after state in one
  transaction. For team events, the step that plays a group's last round (other
  than the final group) also draws that group's leg tie-break, so the next
  group starts from the same RNG state as a one-shot run. The step that plays
  the event's final round runs the normal completion (ranking with tie-break,
  standings/results, medals and titles, next-roster application, stories,
  persisted phase) in the same transaction, deriving results from the stored
  payloads.
- The existing one-shot runners (and `AdvanceToNextEvent`/`SimulateSeasons`)
  play all remaining rounds and complete, so they resume a partly played
  event. Stepping, one-shot and mixed runs produce byte-identical payloads,
  checksums, results, stories and final RNG state (tests pin this, including
  golden values from the pre-stepping runners).
- A partly played event is a validated in-progress state: rounds contiguous in
  (group, round) order and fewer than the total, no results rows, each round's
  RNG-before equal to the previous RNG-after (or the recomputed group
  tie-break state at a group boundary), and the save RNG row equal to the
  state after the last step. Any violation aborts.
- A partly played event owns the save RNG until it completes: a step or
  one-shot run of any other postseason event is refused as a conflict while
  one is partly played, so nothing can move the RNG under it.
- Season status and `AdvanceToNextEvent` responses carry `eventProgress`
  (`event`, `sourceSeasonNumber`, `roundsPlayed`, `totalRounds`, `groupCount`,
  `roundsPerGroup`, next `group`/`roundInGroup`) when the next legal action is
  one of these events; once rounds exist the computed phase is
  `QualifierInProgress`, `ColorCupIndividualInProgress`,
  `ColorCupTeamInProgress` or `TypeCupTeamInProgress` (computed only; the
  persisted phase changes at completion). Legal actions are unchanged.
  For normal pending transitions they also carry authoritative
  `qualifierProgress` (`completedEvents`/`totalEvents`,
  `roundsPlayed`/`totalRounds` from persisted qualifier standings and rounds),
  including after the last qualifier completes when the next legal action is
  `RebalanceFeeders` and `eventProgress` is null, so the completed Qualifier
  step keeps its totals (for example 17/17 and 272/272).
- History reads (no lock): `GET …/history/seasons/{n}/events`,
  `…/events/{event}/rounds`, `…/events/{event}/rounds/{round}?group=` (league
  replay shape) and `…/events/{event}/team-standings` (persisted final ranking,
  or a provisional display sum of stored points over every round played so far).
  With `?beforeGroup=&beforeRound=` the sum covers only the rounds ahead of that
  round; the response also lists each athlete's team, so the live view shows
  team standings that follow the round reveal (totals before the round plus the
  stored points of the athletes revealed so far).

## 16. Color Cup selection

Calculate the versioned Cup selection formula with fixed-point normalized values (MSS-105: 35/30/20/5/10 with Chaos form; legacy saves keep 35/30/25/10 until MSS-132 activation). Effective bonus is accumulated career advantage; completed-season performance and recent form are current results adjusted by current competition strength. Recent form uses exactly the completed source season's final ten league stages with simple increasing recency weights 1..10. Career-prestige constants belong in the save rules snapshot and can be calibrated before rules v1 is frozen for production saves.

Competition strength (MSS-064, Rules v2): Superleague 1000, Feeder 1 800, Feeder 2 600, Feeder 3 400 permille, stored in every tiered snapshot and validated as Super > F1 > F2 > F3 > 0. The softer factor deliberately avoids counting tier strength three times at bonus severity. One shared pure `SimulationKernel/Cups/CupSelectionMetrics` component resolves the explicit persisted league level (never league-name parsing) and scales performance (`points × factor / 1000`) and form (final-ten weighted aggregate × factor / 1000) with checked truncation. Color Cup candidates are source-season active athletes only (MSS-097); pool never participates there. Active requires a complete final window (generalized from `StagesPerSeason`/`RecentFormStageCount`) or selection aborts. Type Cup uses the same metrics but, from the MSS-159 boundary, also considers common-pool source-season members; their null league level yields zero raw performance and form while historical bonus, Chaos form and career prestige still apply. Both Color and Type Cup use the same raw calculation; normalization (per-color vs global) is unchanged while the outer weights are versioned per source season (MSS-132).

MSS-132 activation: a small save-specific `CupSelectionFormulaActivations` single-row record (`EffectiveFromSeasonNumber`, `FormulaVersion = 1`) plus shared `Features/Cups/SelectionFormula/CupSelectionFormulaLifecycle` resolution used by both Cup selectors and their report/read paths. The original snapshot stays intact; only the five outer weights change at activation (legacy 350/300/250/0/100 before, current 350/300/200/50/100 at or past activation). Effective rules are cloned per source season via the versioned snapshot documents (`with` weights, same version/core), so pure kernel signatures keep working and save/version resolution stays outside `SimulationKernel`. Lifecycle `NextActionDetail` for pending Color selection reflects the effective weights (never hard-coded new for legacy); `GetSeasonStatus`/`AdvanceToNextEvent` expose the boundary plus effective weights and the Dashboard shows the scheduled formula with its effective season.

### Selection as an event

Selection stays one saved lifecycle step (no RNG), but it is presented as an
event of its own. In the same transaction as the 32 selection rows the slice
stores one `CupSelectionReports` row (one per source season, compact
Brotli-compressed payload): per color the top 12 of the ranking with raw
inputs, normalized components and final ratings, the field size and the
weights used, plus v2 strength explanation (source league name/level or Pool,
factor, unadjusted points, adjusted performance, unadjusted form aggregate,
adjusted form). `GET /api/saves/{saveId}/cups/color/selection-report?sourceSeason=`
returns it with names and artwork; it never recomputes ratings, because
honours and bonus keep changing after the selection. Selections saved before
the table existed fall back to the selection rows (selected athletes only,
`hasFullRanking: false`). v1 report payloads remain readable (missing v2 fields
decode to defaults) and are never rewritten. The report must agree with the
selection rows or the read aborts.

## 17. Type Cup allocation

Treat team formation as a deterministic matching problem because multi-type athletes can collide across teams. Capped athletes can only represent their permanent nationality. Uncapped athletes prefer the type where they have the stronger relative rank. Allocation should maximize the number of valid four-athlete teams while respecting nationality and deterministic tie-breaking.

### Allocation as an event

`TypeCupAllocationInsight` runs the same scoring and matching as
`TypeCupAllocation.Allocate` and also returns every viable type's ranking with
where each athlete ended up. The select slice stores it in `CupSelectionReports`
alongside the selection rows: per fielded team the top 12 of the type ranking
plus the four members, each with capped state at selection time and the other
viable types it could represent; plus viable types that fielded no team.
Ratings reuse the same versioned strength-aware performance/form calculation as
the Color Cup via shared `CupSelectionMetrics` (normalized globally; outer
weights 35/30/20/5/10 at or past MSS-132 activation, legacy 35/30/25/10
before), with v2
strength explanation per candidate. `GET /api/saves/{saveId}/cups/type/selection-report?sourceSeason=` adds a
reason per member: `Capped`, `OnlyType`, `BestRank` or `Balanced` (placed away
from its best-ranked type so the most teams take part).

### Common-pool eligibility (MSS-159)

The Type Cup candidate query reads the source season's `SeasonMemberships`
directly, never the current successor, so a prepared but unstarted season is
irrelevant. League rows are always candidates; rows with `LeagueId == null`
join the same candidate set once the edition's source season is at or past the
persisted activation. Duplicate memberships, unknown athletes and invalid
league references still abort rather than being repaired silently.

A save-specific single-row `TypeCupPoolEligibilityActivations` record
(`EffectiveFromSeasonNumber`, `EligibilityVersion = 1`) is resolved by the
shared `Features/Cups/TypeCupEligibility/TypeCupPoolEligibilityLifecycle`.
New saves seed `EffectiveFrom = 1`. An initialized save backfills to the first
even source season after `SaveMetadata.CurrentSeason`, so the currently
started source season keeps its policy and a prepared but unstarted successor
counts as future. The activation is independent of the Chaos and MSS-132
selection-formula records; changing it consumes no sporting RNG and never
rewrites the rules snapshot. `SelectTypeCupTeamsHandler` uses the same
activation for preview, direct selection and lifecycle-driven selection, so
the persisted roster is identical across those paths.

Pool candidates reuse `CupSelectionMetrics` with a null league level: raw
source-season performance and recent form are exactly zero, while historical
bonus/decay, source-season Chaos form and career prestige load through the
normal paths. The expanded candidate set feeds the existing deterministic
maximum-team allocation and report; there is no separate Pool quota or draw.
Selection still never sets permanent nationality; the runner caps actual
participants exactly as for league athletes, and no league standings, points,
promotion or bonus are written.

### Scalable tournament format (MSS-061, MSS-071 wildcards)

The Type Cup rules snapshot carries a versioned tournament-format rule
(`TypeCupTournamentFormatVersion`: 0 legacy unbounded single-field, 1 scalable
qualification plus fixed 32-team Final, 2 scalable qualification plus guaranteed
plus performance wildcards; `TypeCupMaxDirectFinalTeams = 32`,
`TypeCupFinalTeamCount = 32`). New saves use format 2; historical snapshots
with 0 or 1 stay readable and their persisted editions keep their original
qualifiers without rewriting results. Existing v1 saves host v2 editions at an
edition boundary via the per-edition draw version.

Tournament-format math lives in pure `SimulationKernel/Cups/TypeCupTournamentFormat`:
group count `ceil(N / 32)` (0 for direct Finals), balanced sizes differing by at
most one, deterministic random draw via only `Pcg32V1` (ordinal-canonicalized
input, Fisher-Yates shuffle, contiguous balanced chunks numbered after the draw),
v1 fixed quotas totalling exactly 32 (larger groups first, ties by group number,
retained only for old draws) and v2 guaranteed quotas (`floor(32 / G)` per group)
plus global `wildcardCount = 32 - G * base` decided by adjusted team points, draw
checksum fingerprint, and a 32-team ceiling guard so new-format rounds never touch
the legacy greater-than-32 minimum-point extension (kept only for historical reads
via `ScoringCalculator.TypeCupBasePointsForPosition`; new fields use the strict
`TypeCupBasePointsForNewFormatPosition`).

Wildcard comparison is exact integer math: `teamScore * groupSize / sum(base 1..groupSize)`
(team totals are official final points with active bonus, so bonus advantage is
preserved; the 4×8 factor cancels; equal sizes reduce to raw totals). Exactly tied
adjusted scores at the cutoff shuffle once with `Pcg32V1` (name-ordered input, only
the split tie consumes RNG), never preferring group numbers. The single
authoritative `TypeCupTournamentPlan.SelectWildcardFinalists` is shared by one-shot
and step-by-step runners with the same standings plus RNG giving the same finalists
and RNG-after; reads/replay never consume RNG.

Persistence keeps selection and draw as separate concepts. `TypeCupTournamentDraws`
(one row per team) stores source season, creature type, qualification group,
group size and field metadata, Final-place quota (fixed quotas for v1, guaranteed
for v2), rules/per-edition format versions, RNG before/after and draw checksum;
the RNG commit and the draw share one transaction and squad membership is verified
unchanged. Round, leg and team tables carry explicit `TournamentPhase` (0 legacy, 1 qualification, 2 Final) plus
`QualificationGroup` (0 outside qualification) alongside the athlete rank
`GroupNumber`, so qualification and Final rounds never collide; legacy rows store
0/0. The draw slice exposes `POST/GET /api/saves/{saveId}/cups/type/draw` with
guaranteed plus wildcard counts for v2 (never misleading 11/11/10 fixed quotas).
MSS-062 runs the tournament around the existing team-event kernel: direct
Finals (1-32 teams) persist one 4x8 competition as phase 2; larger fields play
every qualification group in draw order (each 4x8, standard table, medals
None) then a fresh 32-team Final from zero (medals/honours Final-only, qualification
points never carry). The Final cannot start before every qualifier plus wildcard
resolution is complete.
Step-by-step and one-shot share one RNG chain with rank-group, stage tie-break
and wildcard-tie boundaries; qualification standings plus nationality persist per
completed group so eliminated teams retain history. Completion, lifecycle
progress and history treat the Cup as one competition complete only with Final
standings. `GET /api/saves/{saveId}/cups/type/tournament` exposes the draw,
each qualification result with guaranteed/wildcard/eliminated status, wildcard
provenance (team scores and normalized comparison, tie-draw flag), the 32 finalists,
the Final and the champion; `cups/type/team` stays the convenient Final result and old phase-0 saves read
unchanged.

## 17a. Cup history read model

Three read-only slices under `Features/Cups` serve the Cups pages. None of
them touch rules, RNG or schema.

- `ListCupEditions` — `GET /api/saves/{saveId}/cups/editions`. Every edition
  that has stored squad selections, newest first, with state (`Selected`,
  `InProgress`, `Completed`), team count, team podium and the Color Cup
  individual champion; plus the all-time team table of each Cup, and (Color
  only, MSS-081 additive) the all-time individual and combined medal tables
  by color. Individual medals credit the persisted representation color of
  each edition; combined is the exact per-color sum of team plus individual.
  A Color edition is `Completed` only when both the team and the individual event
  have stored standings.
- `GetColorCupTeamHistory` / `GetTypeCupTeamHistory` —
  `GET /api/saves/{saveId}/cups/{color|type}/teams/{teamKey}/history`. One
  team across every edition it was selected for: honours, each season's squad
  with rating, group leg and (Color) individual result, the all-time roster and
  (Color) individual medals. Both slices load their own tables and share
  `CupHistory/CupTeamHistoryBuilder`, which aborts when a squad does not have
  the Cup's team size, a leg belongs to an athlete outside the squad, or a
  standing has no selection. The Type Cup reason comes from the stored
  selection report and is absent for editions selected before reports existed.

Team keys: Color = lower-case sporting-color name (names only, never the
numeric value); Type = the stored creature type, exact case.

Edition pages reuse the existing per-season endpoints (`cups/color/team`,
`cups/color/individual`, `cups/type/team`, `cups/*/selection-report`) with
`sourceSeason`. Their leg and individual rows now carry `imageUrl`; checksums
are unchanged.

## 18. Story events and projections

Simulation slices emit structured story events; wording is rendered separately. Examples include first stage win, first Superleague appearance, title streak, relegation, comeback, Cup selection and new record.

Maintain athlete projections transactionally. Stage completion refreshes the current league's season summaries. Season finalization and roster transitions refresh the affected season. Career totals use the earlier season summaries, and effective bonuses still use individual contributions within the decay window. Saves missing historical summaries fall back to a source-history rebuild.

Dashboard previews and the Career Records tab use normalized career records. Honours reads recent record-break stories directly. The Scoring Records tab keeps round leaders in a derived per-save projection. It processes new league rounds in ID order and rebuilds qualifier or Cup editions when they have new rounds. The first scoring request on an existing save builds the projection from immutable results in batches. The leaders and their cursors commit together, preserving tied holders and their earliest occurrences.

## 19. Frontend architecture

React uses matching vertical feature folders: dashboard, league standings, live round, athlete profile, Superleague, Cups, history, records, save management.

League tables compare each athlete’s cumulative season rank after consecutive completed stages in the same league. Stage 1 has no comparison. For a provisional table, an exact tie uses a read-only fork of that league’s final round RNG checkpoint for the stage. This keeps the rank reproducible when later stages are played. The final table compares the persisted season rank with the cumulative rank after Stage 31.

Live simulation flow:

`click -> backend fully simulates/persists -> immutable presentation payload -> React reveal animation`.

Animation speed/pause/highlight state is presentation-only and never persisted as sporting state.

Fast simulation skips animation DTO work but must consume the identical sporting RNG/math sequence.

## 20. Long-run targets

The data model must support hundreds and potentially thousands of seasons. Validate with explicit long-run tests/benchmarks rather than speculative optimization.

## 21. Repository quality gates

Repository baseline:

- `Directory.Build.props`
- Central Package Management
- numeric analyzer level
- warnings as errors
- `.editorconfig`
- small curated analyzers
- package lock files once dependencies are introduced
- deterministic unit/feature/invariant/golden-simulation tests

Turn mechanical requirements into build failures when practical. Keep subjective architecture judgment in review rather than installing huge rule packs.

## 22. Architectural success criteria

The architecture succeeds when a feature usually fits one feature folder plus mirrored tests/UI, identical seeds reproduce results, animation cannot change sporting outcomes, exact old rounds can be replayed, common statistics do not scan raw history, corrupted state fails before commit, and save upgrades do not silently change sporting rules.

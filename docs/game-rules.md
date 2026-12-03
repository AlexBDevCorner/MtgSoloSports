# Game Rules Specification v1

## 1. Concept

MtgSoloSports is a single-player, self-running sports simulation using Magic: The Gathering creature cards as athletes. The player observes a persistent universe rather than controlling a team. Randomness determines a round's base finishing order; accumulated historical bonus changes the value of that position, not the probability of receiving it.

## 2. Athletes and sporting colors

Only MTG **Creature** cards participate. Tokens and all non-creature cards are excluded.

One unique card name is one athlete. Different printings of the same card name are the same athlete; different card names representing the same lore character are separate athletes.

MTG gameplay strength, power/toughness, rarity, mana value, abilities and legendary status have no sporting effect.

There are eight sporting colors based on **printed card color**, not color identity:

1. White
2. Blue
3. Black
4. Red
5. Green
6. Multicolor
7. Hybrid
8. Colorless

Rules:

- mono-color -> matching league;
- two or more colors -> Multicolor;
- hybrid mana -> Hybrid (Hybrid takes precedence over Multicolor);
- Devoid -> Colorless;
- colorless artifact creature -> Colorless;
- colored artifact creature -> printed color;
- double-faced/transform cards use the front face.

## 3. Save universe

A new save contains exactly **2,048 athletes**, equally distributed: **256 per sporting color**. The selection is random from the available creature catalog while satisfying those quotas. Cards outside the selected 2,048 do not exist in that save in v1.

## 4. Leagues

Eight regular leagues correspond to the eight sporting colors. Each contains **32 athletes**.

Starting in Season 2, Superleague also contains **32 athletes**. An athlete belongs to only one active league per season. All other save athletes belong to the common pool.

## 5. Season structure

Each league season has **32 stages**. Each stage has **16 rounds**. All leagues progress stage-by-stage: Stage N+1 cannot begin until Stage N is complete for every active league, though the UI may simulate the leagues one by one.

## 6. Round simulation

All 32 league athletes are randomly shuffled to create the base finishing order. Historical bonus does not affect the shuffle.

### Scoring table

| Position | Points | Position | Points |
|---:|---:|---:|---:|
| 1 | 77 | 17 | 16 |
| 2 | 67 | 18 | 15 |
| 3 | 58 | 19 | 14 |
| 4 | 50 | 20 | 13 |
| 5 | 43 | 21 | 12 |
| 6 | 37 | 22 | 11 |
| 7 | 32 | 23 | 10 |
| 8 | 28 | 24 | 9 |
| 9 | 25 | 25 | 8 |
| 10 | 23 | 26 | 7 |
| 11 | 22 | 27 | 6 |
| 12 | 21 | 28 | 5 |
| 13 | 20 | 29 | 4 |
| 14 | 19 | 30 | 3 |
| 15 | 18 | 31 | 2 |
| 16 | 17 | 32 | 1 |

Final round points:

`base points × (1 + active bonus / 100)`

Active bonus is a percentage: an athlete on +7.552% who wins a round scores 77 × 1.07552 = 82.815 points. Results are computed with fixed-point integers and truncated to thousandths of a point.

## 7. Stage and season standings

A stage score is the sum of final round points from its 16 rounds. At stage completion, athletes receive championship points using the same 32-position scoring table, with no bonus multiplier applied to those championship points.

The season champion is the athlete with the greatest total championship points across 32 stages. Raw stage/round data is retained for history and tie-breaking.

Tie-breaking is deterministic: stage-place counts from best downward, then round-place counts, then raw totals, then a seeded random draw only if everything remains equal.

## 8. Career bonus

Bonus affects future point value, never shuffle probability.

Regular-league round bonus for places 1-10:

`+0.10%, +0.09%, +0.08%, +0.07%, +0.06%, +0.05%, +0.04%, +0.03%, +0.02%, +0.01%`

Regular-league stage bonus for places 1-10:

`+0.20%, +0.18%, +0.16%, +0.14%, +0.12%, +0.10%, +0.08%, +0.06%, +0.04%, +0.02%`

Superleague awards double these bonus amounts.

### 8a. Tiered feeder model (Rules v2)

New saves use Rules v2 with a four-level pyramid (each league still 32 athletes):

**Superleague → Feeder 1 → Feeder 2 → Feeder 3**

Only newly earned career bonus is scaled; championship points, base round
scoring, stage/season ranking, shuffle probability, tie-breaks, Cup scoring,
and Cup no-new-bonus behavior are unchanged:

- Superleague: **2/1** (double the v1 regular bonus);
- Feeder 1: **1/1** (the v1 regular bonus);
- Feeder 2: **1/2** (half, truncated);
- Feeder 3: **1/4** (quarter, truncated).

Fractional scaling is exact fixed-point integer arithmetic with one rule:
multiply first, then integer-divide, truncating toward zero
(for example a base +0.09% at Feeder 3 earns +0.02%).
Historical v1 snapshots stay valid through the v1 compatibility path and are
never reinterpreted as tiered; historical contributions keep the amount earned
at their original tier and are never rescaled by later movement. A feeder
championship remains a feeder championship for honours/prestige regardless of
division.

Bonus earned during a stage becomes active only from the **next stage**. Stage 32 bonus first becomes usable in the next season.

Bonus contribution weight by season age is linear:

- same season: 100%
- one season old: 80%
- two: 60%
- three: 40%
- four: 20%
- five or more: 0%

Stage 32 bonus starts the following season at 80%. Bonus keeps aging while an athlete is in the common pool. There is no bonus cap.

## 9. Season 1 and inaugural Superleague

Season 1 has 24 feeder leagues with no Superleague: one Feeder 1, one Feeder 2
and one Feeder 3 league per sporting color (8 × 3 × 32 = 768 active, 160 pool
per color, 1,280 pool globally). Each color's 256-athlete save population is
name-sorted and shuffled once with the versioned RNG; shuffled positions 1-32
join F1, 33-64 join F2, 65-96 join F3 and 97-256 stay in the common pool. One
persisted draw order is the source of truth so reveal/replay never resimulates.

After Season 1, positions 1-4 from each **F1** feeder league enter the
inaugural Superleague: 8 × 4 = 32. F2/F3 and pool athletes never skip tiers
directly into the inaugural Superleague. Promoted athletes leave their F1
membership, retain all bonus history, and keep their division for the
inaugural carryover (F1 minus promoted stays F1 at 28 each, F2/F3 stay at 32
each). Vacancies are filled from the common pool after movement is resolved.

Compatibility: historical v1 saves (8 single-tier feeders, 256 active, 1,792
pool) remain openable and their Season/Stage/Round/Standing/Bonus/Cup/Movement
history is never rewritten or reinterpreted as tiered. A v1 save enters the
tiered rules only at a safe season boundary (completed source plus a pending
CupComplete next season with rebalanced 32-per-league F1 rosters and no live
simulation): its existing feeders become F1 and exactly 32 F2 plus 32 F3 per
color are seeded from that color's target-season pool with the versioned RNG
(equal-probability, no bonus weighting, no F1 demotion). Saves not at the
boundary stay on v1 until the boundary is reached rather than partially
upgrading a live season.

## 10. Superleague movement from Season 2

At season end:

- Superleague positions 1-16 are safe.
- positions 25-32 (8 athletes) are automatically relegated to F1 of their sporting color;
- positions 17-24 (8 athletes) enter the Superleague Qualifier as incumbents;
- every F1 champion (rank 1 from each of the eight colors, 8 total) is automatically promoted;
- F1 positions 2-4 from each color (24 total) enter the qualifier as challengers.

The next Superleague therefore contains:

`16 safe incumbents + 8 F1 champions + 8 qualifier winners = 32`.

There are no color quotas in Superleague. Every move is one adjacent tier only; there is no division skipping.

## 11. Superleague Qualifier (one qualifier: 32 athletes, 16 rounds)

One Superleague qualifier per ordinary postseason: 32 athletes (8 Superleague incumbents from places 17–24 plus 24 F1 challengers from places 2–4) over exactly 16 rounds. It behaves like one standard 16-round stage. Active bonus applies; no new bonus or championship points are generated. The top 8 qualify/remain in Superleague. Results are career history but not normal league championship points. Live shows this event as `Round N / 16` (never as the phase-wide 272-round total).

## 11a. Feeder movement: F1↔F2 and F2↔F3 (per sporting color)

For each color independently, from the just-completed source season standings:

**F1**

- ranks 17-24: qualifier incumbents (8);
- ranks 25-32: automatically relegated to F2 (8).

**F2**

- ranks 1-8: automatically promoted to F1 (8);
- ranks 9-16: qualifier challengers for F1↔F2 (8);
- ranks 17-24: qualifier incumbents for F2↔F3 (8);
- ranks 25-32: automatically relegated to F3 (8).

**F3**

- ranks 1-8: automatically promoted to F2 (8);
- ranks 9-16: qualifier challengers for F2↔F3 (8);
- ranks 17-32: remain in F3 (no automatic pool relegation).

F2 ranks 1-8 are automatic-up only, 9-16 challenge upward only, 17-24 defend downward only, 25-32 automatic-down only. No F2 athlete appears in both qualifiers. An athlete moves at most one tier per postseason; all bands come from the just-completed standings, never provisional positions. No cross-color movement. Pool is not a competitive tier and never participates in a qualifier.

This permits 8 guaranteed plus up to 8 qualifier promotions into F1 per color (at most 16/32 new F1 athletes), and likewise into F2.

## 11b. Feeder qualifiers (one qualifier each: 16 athletes, 16 rounds; 17 qualifiers / 272 rounds per phase)

One 16-athlete / 16-round qualifier per color per boundary (8 F1↔F2 + 8 F2↔F3 = 16 feeder events, plus 1 Superleague = 17 qualifiers total per ordinary postseason, 272 rounds total across the phase):

- 8 upper-tier incumbents + 8 lower-tier challengers;
- same 16-round simulation principles, active bonus applies, no new bonus or championship points;
- top 8 occupy/remain in the higher tier, bottom 8 occupy/remain in the lower tier.

Each qualifier is an independent event with its own 16-round playthrough (`Round N / 16`), animated reveal, cumulative standings and top-8 cutoff. The phase-wide totals (`X / 17 qualifiers`, `Y / 272 total rounds`) appear only on the qualifier overview / Dashboard lifecycle step, clearly labelled as totals across the entire phase — never under an individual event title.

Canonical RNG order is Superleague first, then F1↔F2 by sporting-color enum, then F2↔F3 by color enum, so equivalent state consumes RNG identically. Each event persists immutable replay payload/checksum/RNG before/after with boundary + color identity; single-round, single-event and run-all mutations resume persisted partial rounds instead of replaying them. Retries never rerun completed events, double-apply outcomes or break the RNG chain; out-of-order mutations are rejected. The qualifiers phase is complete only when all required events are resolved. Qualifier participation is retained as history without counting as a major honour/title.

## 12. Feeder rebalancing and common pool

All automatic movement and all qualifier outcomes are resolved first.
Rebalancing then repairs structural color imbalance per sporting color
through a deterministic tier cascade F1 → F2 → F3 → Pool, preserving 32
athletes in every F1/F2/F3 league. Sporting performance controls normal
adjacent-tier movement; rebalancing only repairs population/color composition.
Pool is not a league, has no qualifier, and only ever connects directly to F3.

Shortage: if F1 is below 32, pull the best eligible retained F2 athlete(s)
upward to F1; the resulting F2 vacancies pull the best eligible retained F3
athlete(s) upward to F2; only the resulting F3 vacancies draw
equal-probability from the same-color common pool (versioned RNG, canonical
color order). Overflow: if F1 is above 32, push the worst eligible retained
F1 athlete(s) down to F2; cascade any F2 overflow to F3 the same way; only F3
overflow displaces to the common pool.

Athletes who just earned adjacent-tier movement (automatic, qualifier outcome,
inaugural creation, Superleague return) are protected and used only when no
retained alternative exists; corrupt rosters fail loudly. Upward refill uses
the best source-season ranks first, downward overflow the worst, with name/id
tie breaks. Only pool draws consume RNG. There is no Pool→F1/F2 or F1/F2→Pool
movement; no normal F3 relegation to pool; no cooldown; bonus ages in pool.

Structural cascade moves persist as RebalanceUp (F2→F1/F3→F2) and
RebalanceDown (F1→F2/F2→F3), distinct from competitive promotion/relegation
and from pool RebalanceDraw (Pool→F3) / RebalanceDisplacement (F3→Pool).

## 13. Post-season cups

One Cup occurs after every season:

- odd seasons: **Color Cup**;
- even seasons: **Type Cup**.

Cups use active bonus but award no championship points and generate no new bonus.

## 14. Color Cup

All eight sporting colors participate with four selected athletes each. Only currently active athletes (source-season league membership) are eligible; common-pool athletes never participate in the Color Cup.

Automatic selection rating (MSS-105: 35/30/20/5/10):

- 35% current effective bonus;
- 30% completed-season performance, adjusted by competition strength;
- 20% recent form over the completed source season's final 10 league stages, adjusted by competition strength;
- 5% Chaos form: one outcome of the relevant completed source-season Chaos Cup edition (reached stage and, for finalists, official Final rank 1..32), not a sum of group scores; legacy source seasons with no Chaos Cup score zero;
- 10% career prestige.

Each component is normalized within the color (Color Cup) or globally (Type Cup). The four highest scores make the team and are ordered #1-#4 by selection rating. Tie-breaks follow weight order: bonus, performance, form, chaos, prestige, name, id.

Career prestige (MSS-096, shared Career Leaders points, MSS-104-v1 weights, exact integer-only) is the same weighted full-placement career history used by Career Leaders, through the selected source season, including nonpodium league and Cup results. Honours, titles and prestige are different concepts: an honour is any top-three finish shown in career history; a title is a first-place honour; prestige is the weighted career-performance total where competition level and field size matter. Prestige raw is the athlete's total career points; the eight career-category points (Superleague, Feeder 1/2/3, Color Cup individual, Color Cup team, Type Cup team, Chaos Cup individual) sum exactly to prestige raw. Every finalized placement scores positive; medals never add a second bonus beyond the placement itself; a Type Cup finalist never also takes qualification credit. Chaos eliminations share one fixed credit per exit stage (10/7/4/2/1) with no global 33..1024 ranks; the Chaos Final uses weight 450 over 32 places (champion 675, last place 13 strictly above the best exit). The outer prestige weight stays 10% (35/30/20/5/10 since MSS-105), normalized per sporting color for Color Cup and globally for Type Cup; normalization removes uniform internal-unit scaling.

Historical win-only prestige (Rules v3 tiered model, quarter-prestige-points with scale 4, v1-v3 selection reports) distinguished only titles, Superleague appearances, stage podiums and major Cup titles:

- League championship: Superleague title 300 (1200 scaled), Feeder 1 title 100 (400), Feeder 2 title 50 (200), Feeder 3 title 25 (100).
- Superleague participation: completed Superleague season appearance 20 (80 scaled). No feeder or pool appearance prestige.
- League stage podium (Feeder 1 baseline 10/5/2, exact): Superleague 20/10/4 (80/40/16 scaled), Feeder 1 10/5/2 (40/20/8), Feeder 2 5/2.5/1 (20/10/4), Feeder 3 2.5/1.25/0.5 (10/5/2).
- Major Cup championship: Color Cup individual title 150 (600), Color Cup team title 150 (600), Type Cup team title 150 (600, Final champion only).
- Cup runner-up/third-place honours remain honours but added no prestige (win-only). Type Cup qualification-group wins persisted no honour and added no prestige; only the Final champion was the official Type Cup title.
- Feeder titles resolved via the persisted league level of the honour's own competition (historical v1 single-feeder titles count as Feeder 1). Stage podiums resolved via each stage row's own league, never current membership, so relegated athletes kept earlier higher-tier prestige. Prestige was cumulative with no time decay.
- Rules v1 snapshots keep their original integer prestige constants (feeder 100, Superleague title 300, appearance 20, stage 10/5/2, other major 150) and remain readable; tiered v3 saves used the model above. v1-v3 selection reports carry the win-only breakdown (titles by level, appearances, stage podiums by level, major Cups, total raw) summing exactly to prestige raw and are never rewritten. v4 reports carry the career breakdown plus `MSS-104-v1` weights version (MSS-083 values unchanged for pre-Chaos categories, Chaos zero on old saves); legacy win-only fields are zero for v4.

Competition strength (Rules v2, selection-rating only): Superleague 1000 permille (1.00), Feeder 1 800 (0.80), Feeder 2 600 (0.60), Feeder 3 400 (0.40). Performance raw is source-season championship points × source-league factor / 1000 (checked integer truncation). Recent form is exactly the completed source season's final ten league stages (stages 23-32 under 32-stage rules, generalized from the snapshot) weighted 1..10 oldest-to-newest, then × source-league factor / 1000. Only active athletes are Color Cup candidates (MSS-097); pool athletes cannot qualify even with high bonus or career prestige. Active athletes must present a complete final-ten window or selection aborts.

Effective bonus reflects accumulated career advantage (already tier-aware through bonus generation); performance/form reflect current results adjusted by current competition strength. The softer 100/80/60/40% factor deliberately avoids counting tier strength three times at the same severity as the bonus 2×/1×/1/2×/1/4× scale. Type Cup uses the same performance/form calculation, normalized globally across its expanded candidate set.

### Selection formula upgrade boundary (MSS-132)

Saves created before MSS-105 keep the legacy outer weights
**35/30/25/10** (bonus 350, performance 300, form 250, Chaos 0, prestige 100)
in their immutable rules snapshot. They adopt the approved
**35/30/20/5/10** formula automatically from a persisted season boundary,
without manual database edits, a new universe or a separate confirmation:

- The save persists a selection-formula activation once: formula version 1
  plus the first source season using 35/30/20/5/10 (`EffectiveFrom`).
- For an initialized legacy save first upgraded during source season N, the
  boundary is the first newly started season, no earlier than N+1 and no
  earlier than that save's Chaos activation season. A pending successor
  already persisted by movement but not started is still N+1.
- The currently started source season keeps its legacy formula even if its
  Cup selection has not happened yet. Both alternating Cup types use the new
  formula from the effective source season onward.
- New saves use current weights from the first eligible edition
  (`EffectiveFrom = 1`). Uninitialized saves (no seasons) also start at 1.
- Only the five outer weights change; inputs, tie-breaks, prestige model,
  eligibility, Chaos calculation/normalization and color-local versus global
  normalization are unchanged. Historical editions, reports, results, replays
  and RNG data keep their original ratings; old stored and fallback reports
  still show 35/30/25/10 with correct weighted contributions.
- Database-schema migration never changes the rules snapshot; game-rule
  activation is explicit, versioned, forward-only, retry/concurrent-safe,
  RNG-free and survives export/import, checkpoints and restore. Reading
  historical data never moves the boundary.

Player-facing example (even-season upgrade): a legacy save upgraded during
Season 18 keeps its Season 18 Type Cup on 35/30/25/10; the new Season 19
Color Cup and Season 20 Type Cup use 35/30/20/5/10, provided Chaos
eligibility permits those seasons. The Dashboard shows the scheduled formula
with its effective season; each selection report shows its edition's formula.

### Individual event

New editions play 16 qualifying rounds of 32 followed by 16 final rounds of the top-16 qualifiers, keeping 100% of qualifying points; places 17–32 are final at the round-16 cutoff. Final ranks 1–16 reflect combined qualifying plus final points; all 32 athletes appear in the final standings. Final rounds use the existing 1–16 scoring-table positions. The event awards Gold/Silver/Bronze and an official individual Color Cup title. Active career bonuses apply as before; the Cup awards no new bonus and no league championship points. No bonus is earned.

MSS-119 format foundation: each edition persists its format version. Legacy editions (version 0) are 16 rounds of 32 athletes. The phased edition (version 1, MSS-120) is 16 qualifying rounds of 32 plus 16 final rounds of 16. The format is fixed at the start of a new Cup; historical 16-round editions keep their original rules and results.

### Team event

Four groups exist: all team #1 athletes compete against each other, then all #2, #3 and #4 athletes. Each group has **8 rounds**. Team score is the sum of the four athletes' scores. Active bonus applies; no bonus is earned. Team medals/titles and individual leg statistics are recorded.

## 15. Type Cup

Type Cup is team-only. Every creature type capable of fielding four distinct eligible athletes may participate; there is no artificial team limit. Eligible athletes have a valid source-season membership: league members always, plus common-pool members (a membership with no league) once that source season is covered by the persisted MSS-159 eligibility boundary below. An athlete without a source-season membership is outside the candidate set even when a successor season has been prepared.

An athlete with multiple types is initially uncapped. During selection it prefers the type where it ranks higher (for example #1 Wizard over #4 Human). A deterministic global allocation resolves conflicts and should maximize valid four-athlete teams while respecting permanent nationality.

Once an athlete actually appears in a Type Cup for a type, that becomes its permanent Type Cup nationality; it can never represent another type later.

### Common-pool eligibility boundary (MSS-159)

A save persists one Type Cup Pool eligibility activation once: eligibility version 1 plus the first source season whose candidate set includes common-pool athletes (`EffectiveFrom`). The policy is forward-only and resolved by each edition's source season:

- New saves and uninitialized saves include Pool from their first Type Cup (`EffectiveFrom = 1`).
- An initialized save first upgraded during source season N keeps the currently started source season's eligibility policy, even if its squads are still unselected. The boundary is the first even source season after N, so a save upgraded during Season 20 first affects the Season 22 Type Cup. A prepared but unstarted successor counts as a future season.
- Pool athletes score zero raw source-season league performance and zero raw league form; a valid Pool membership explains the absence of league standings. They retain historical active bonus and decay at the Cup boundary, an earned source-season Chaos form outcome, and career prestige through the source season. A candidate with no applicable history uses zero.
- Pool selection has no quota, invitation draw, league-athlete priority or separate path. It uses the same maximum-team allocation, tie-breaks and saved/effective Cup weights normalized over the entire expanded candidate set.
- Type Cup participation never changes league membership, standings, championship points, promotion or career bonus. Permanent nationality is set at the same participation boundary as for league athletes.

Database-schema migration never changes the rules snapshot or sporting history. Eligibility activation is independent of Chaos and the selection-formula activation, consumes no sporting RNG, and survives restart, retry, export/import and checkpoint restore. Locked squads, reports, draws, placements, honours, replay payloads and RNG records keep their original edition evidence.

### Tournament format (scalable, Rules v1 format 2 with v1 history)

Every competition field holds at most 32 teams and uses the §6 32-position table exactly:

- **Direct Final (1-32 selected teams):** the current Type Cup team competition runs unchanged — four athlete-rank groups (#1, #2, #3, #4), eight rounds per group, normal scoring, no qualification stage.
- **Qualification + Final (more than 32 selected teams):** the field is randomly drawn into `ceil(teamCount / 32)` balanced qualification groups (sizes differ by at most one, assignment random via the versioned save RNG, never strength-seeded, persisted before competition). Each qualification group runs the normal four-group × eight-round team format internally with the standard scoring table, and the team qualification score is the sum of its four leg scores. Exactly 32 teams advance: `guaranteed = floor(32 / groupCount)` per group plus `wildcardCount = 32 - groupCount * guaranteed` global performance wildcards — for example 16/16 with zero wildcards from two groups (33-64 teams), or 10/10/10 guaranteed plus two wildcards from three groups (65-96 teams, including 84 teams: the two best among the three 11th-placed teams qualify). A 123-team format-2 field draws four balanced groups of 31/31/31/30, guarantees eight per group with zero wildcards, and starts a fresh 32-team Final from zero. One next-ranked candidate per group (rank `guaranteed + 1`, or rank 1 when `guaranteed` is zero) competes; the best `wildcardCount` advance by adjusted team points. Finalists start the Final from zero; qualification points determine qualification and wildcards but never carry to the Final. The Final is a fresh four-group × eight-round 32-team event whose standings alone determine Gold/Silver/Bronze and the official title.
- **Wildcard comparison:** for equal-sized groups the official cumulative qualification team point totals decide highest-first. For unequal group sizes the team total is normalized by expected base-scoring opportunity: compare `teamScore * groupSize / sum(base points for positions 1..groupSize)` from the §6 table (the common four-leg × eight-round factor cancels; active career bonuses stay in the team total so bonus advantage is preserved proportionally). All comparisons use exact integer cross-multiplication, never floating point. Exactly tied adjusted performances at the wildcard cutoff are resolved by a single seeded draw with the versioned save RNG (candidates name-ordered before shuffling, only the split tie consumes RNG), never by group number or alphabetical preference. Group standings and intra-group tiebreaks remain authoritative for each group's candidate.
- **History:** format v1 editions (fixed 11/11/10-style quotas) already persisted keep their original qualifiers and are never reinterpreted; new editions use the wildcard policy even in existing universes.

Type Cup scoring uses the §6 32-position table exactly for positions 1–32. Positions beyond 32 (possible only in historical single-field Cups persisted before the scalable format) score the table minimum of 1 point before the active-bonus multiplier, applied with the same fixed-point arithmetic. New-format qualification and Final rounds never generate a placement beyond 32. Fields of 2–32 teams are unaffected.

Competition uses the same #1/#2/#3/#4 team-group model as the Color Cup team event, with 8 rounds per group. Active bonus applies; no bonus is generated.

## 16. Season lifecycle

1. Stages 1-32
2. Final league standings
3. Chaos Cup (eligible seasons only: field plus 32/16/8/4/2/1-group tournament Final with 16 rounds per group)
4. Automatic Superleague movement (Season 1 inaugural creation has no qualifier)
5. Qualifiers (17 events × 16 rounds: 1 Superleague + 8 F1↔F2 + 8 F2↔F3; 272 rounds total; Season 1 has none)
6. Next Superleague roster
7. Feeder rebalancing/common-pool draws
8. Color Cup or Type Cup
9. Season finalization
10. Bonus aging/decay
11. Next season

Season 1 includes the special inaugural-Superleague creation. Chaos eligibility is
save-specific: new saves run Chaos from Season 1; saves created before MSS-106
backfill activation to max persisted season + 1 so current/historic seasons keep
the previous chain and only later seasons run Chaos. Chaos freezes eligibility
before movement, uses pre-aging effective bonus (Stage 32 at 80%) and isolated
group RNG plus versioned save RNG for draws, preserving manual/fast equivalence.

## 17. History and presentation

The application retains permanent career and historical data including league positions, stage/round wins, titles, Cup medals, promotion/relegation, Superleague tenure, bonus history, selections and Type Cup nationality.

Official major honours (MSS-047: each podium finish counts as one honour; MSS-104 adds Chaos):

- eight feeder-league championships plus eight runner-up and eight third-place honours per season;
- Superleague championship plus runner-up and third-place honours per season from Season 2;
- Color Cup individual championship plus runner-up and third-place honours;
- Color Cup team championship plus runner-up and third-place honours (four members each);
- Type Cup team championship plus runner-up and third-place honours (four members each);
- Chaos Cup individual championship plus runner-up and third-place honours (Final P1..P3 only, one honour each; no group-win honour).

A win/title/championship remains a 1st-place result only; an honour is any top-three
finish. Stages are important statistics, not major trophies. Qualifier success is a career event, not a major title.

The UI supports both instant simulation and an optional Eurovision-like card-by-card reveal. The engine always calculates and persists the full round first; presentation only replays immutable facts.

## 18. Determinism

Every save stores a random algorithm/version and RNG state. Universe selection, league draws, round shuffles, pool draws and unavoidable random tie-breaks consume only this controlled RNG. Equivalent starting state + rules + RNG state must produce equivalent results.

## 19. Chaos Cup (pure format, MSS-098)

1024 entrants (all source-season league athletes plus Pool invitations), six
32-athlete group stages with group counts 32/16/8/4/2/1 (1024/512/256/128/64/32
entrants), top 16 from each nonfinal group, 16 game rounds per group, active
bonus used but not earned, no league points/promotion, group scores reset.
Per-color entrants are exactly 128; Pool invitations per color are 128 minus
active source-season athletes of that color (ordinary 800/224, Season 1
768/256, legacy compositions likewise). The first draw holds exactly 4 of each
color per group; later draws are pure random with no color/tier seeding.
Eliminated athletes carry only an exit-stage category (32/16/8/4/2-group
stage); only the 32 Finalists hold official places 1..32, with no fabricated
global ranks. Runs after the 32 league stages and before promotion qualifiers,
only for seasons started after activation (MSS-106 lifecycle integration);
odd/even Color/Type Cups keep alternating and existing sporting history is
unchanged. Frontend remains out of scope.

# Frontend routing (MSS-040)

Every main page and athlete profile has a stable, copyable browser URL.
Navigation uses semantic anchors (`Link` in `features/routing/router.tsx`);
buttons remain for actions (simulate, reveal, import) and selectors.

## Route shapes

- `/` — root resolver: redirects (replace) to the last-opened save dashboard
  when `localStorage:mtg-solo-sports:selected-save` exists, else to `/saves`.
- `/saves` — save management.
- `/saves/:saveId/dashboard`
- `/saves/:saveId/live?league=<id>&round=<n>`
- `/saves/:saveId/live?event=chaos-cup&season=<n>&stage=<0..5>&group=<n>&round=<n>` — Chaos Cup group navigation with scoped Live controls (MSS-109/110).
- `/saves/:saveId/history?season=<n>&competition=<id>&stage=<n>&round=<n>`
- `/saves/:saveId/records?view=fame|career|scoring|honours` — Records views
  (MSS-140): `fame` (Hall of Fame career leaders, the default and the
  canonical URL without a query), `career` (career records), `scoring`
  (League scoring grid plus Individual/Team Cups), `honours` (official
  honours plus recent record breaks). Absent or unknown `view` falls back
  to `fame`. Switching views pushes a history entry; refresh,
  Back/Forward and copied URLs restore the same view.
- `/saves/:saveId/reports` — ChatGPT source packs (MSS-088): season dossier + universe almanac downloads.
- `/saves/:saveId/cups`
- `/saves/:saveId/cups/:cup/:season` — one Cup edition (`cup` = `color` | `type` | `chaos`; MSS-111 lists Chaos alongside Color/Type with official-only champion/podium).
- `/saves/:saveId/cups/:cup/teams/:teamKey` — one Cup team's history (`cup` = `color` | `type`; Chaos has no team histories).
- `/saves/:saveId/athletes/:athleteId`
- `/saves/:saveId/athletes/:athleteId/compare` — choose an opponent by name.
- `/saves/:saveId/athletes/:athleteId/compare/:opponentId` — head-to-head
  league comparison (MSS-160). The URL is copyable, reloadable and survives
  Back/Forward; both athlete names link to their profiles and a link returns
  to opponent selection. Unknown, same-athlete and non-positive ids render
  readable notices with recovery links.
- `/saves/:saveId/qualifiers?season=<n>` — qualifier overview (MSS-060): one
  row per qualifier of the transition (1 for v1 saves, 17 for tiered saves:
  Superleague plus 8 F1↔F2 and 8 F2↔F3 colors) with completion state from
  persisted facts.
- `/saves/:saveId/qualifiers/superleague?season=<n>` — one Superleague qualifier.
- `/saves/:saveId/qualifiers/f1f2/:color?season=<n>` — one F1↔F2 qualifier.
- `/saves/:saveId/qualifiers/f2f3/:color?season=<n>` — one F2↔F3 qualifier.

Helpers in `features/routing/routes.ts` build and parse every shape; pages
share them instead of hand-rolling URLs.

## Query scheme

- Live: `league` is authoritative when it names a league in the save,
  otherwise per-save stored league then first league. `round` is authoritative
  when it names a persisted round, otherwise the latest round. Changing the
  league pushes a new league URL; picking a round or advancing pushes the
  round URL. Back/Forward syncs both.
- History: `season`, `competition` (league id), `stage`, `round` restore that
  exact view when valid, otherwise the latest available entry at each level.
  Changing a selector pushes the updated history URL.
- Live event mode: `event` (`qualifier`, `color-cup-individual`,
  `color-cup-team`, `type-cup-team`, `chaos-cup`), `season` (source season) and `group`
  (team events) select a postseason event played round by round; `round`
  selects a played round (latest when absent). `event=chaos-cup` adds `stage`
  (0..5 for the six 32-athlete group stages; 5 is the single-group Final):
  absent follows the canonical active, else latest drawn, stage. Bare Live
  (`/saves/:saveId/live` with no event/selection/transition or league query)
  resolves through the shared active-event resolver (MSS-143): Chaos Cup while
  `RunChaosCup` is legal, the active tiered feeder qualifier
  (`?event=qualifier&qualifier=f1f2-<color>|f2f3-<color>&season=N`, canonical
  Superleague-first order; Superleague active keeps the legacy
  `?event=qualifier` URL), other Cup/qualifier events and squad selections
  while they are the next lifecycle step, league play during league stages,
  and an explicit Dashboard CTA when no playable live event exists. The URL keeps
  the event after it completes, so the completed event stays on screen.
  Next Round and Run remaining appear only while the URL's event and season
  are the save's next step; any other event shows its rounds read-only.
  The Chaos Cup offers scoped Live controls while `RunChaosCup` is the legal
  next event for the edition's season (MSS-110): one game round, one group,
  the current stage, an explicit next-stage draw once every group completes,
  and the full Cup behind a two-step confirmation. Other seasons and
  post-Chaos phases replay read-only. Only the edition overview plus the
  selected group and one round are ever fetched.
- Live selection: `event=color-cup-selection` or `event=type-cup-selection`
  with `season` shows that Cup's squad selection. Without `event`, Live shows
  the selection while it is the save's next lifecycle step; announcing it pins
  the URL so the reveal stays on screen once the save moves on to the Cup. A
  saved selection opens fully revealed; reveal progress is never persisted.
- Live transition reveal (MSS-053): `transition=movement` or
  `transition=rebalance` with `season` (source season) shows the
  promotion/relegation — including the Season 1 inaugural formation — or the
  feeder-rebalance reveal. The Dashboard persists the result once before
  navigating here; the view only re-reads persisted facts, so refresh and
  Back/Forward never rerun the sporting action. The first presentation starts
  face-down for deliberate stepping, while Standings keeps the historical
  fully-revealed view with replay. An explicit Continue returns to the
  Dashboard, where the next legal step is already waiting; finishing or
  skipping the reveal never runs that next step.
- History postseason: `event` and `group` (with `season` and `round`) replay a
  postseason event's stored rounds; unknown event keys are ignored. The
  `event=qualifier` replay covers Superleague qualifier rounds; tiered feeder
  qualifiers replay per boundary/color on the qualifier pages below.
- Qualifiers (MSS-060): qualifier identity is route data, never an implicit
  "latest Superleague qualifier". `season` is the source season and falls back
  to the latest resolved qualifiers; `f1f2`/`f2f3` name the feeder boundary and
  `:color` the sporting color (any case, URL-encoded). The Superleague detail
  has no color segment. The same detail page serves 32-athlete Superleague and
  16-athlete feeder fields from data (field size, roles, rounds, top-8 cutoff).
  Running qualifiers happens in place (single or remaining, canonical backend
  order, idempotent); the player never has to return to the Dashboard between
  qualifiers. Tier labels everywhere come from backend tier identity
  (`leagueLevel`/`feederDivision`/`boundary`); league names are never parsed,
  and historical v1 rows keep their original single-feeder "Feeder" label.
- Cups: the path alone identifies the page. `:season` must be a positive
  integer and `:cup` one of `color`/`type`/`chaos`; anything else is `notFound` (the
  hub is no longer a catch-all for `/cups/...`). `teams` is a reserved segment
  (Chaos has editions but no `/teams/*`: those stay `notFound`).
  A Color team key is the lower-case color name (`red`); a Type team key is
  the creature type, URL-encoded. Whether the edition or team exists is decided
  by the API: an unknown one renders a recoverable notice linking to the hub.
  The hub lists Chaos editions by season/status with the same card styles and
  a pending Chaos Live action; only official (Completed) Finals show a
  champion/podium and no 1024-row table is ever rendered.

No navigation resets the selected persisted Live round unexpectedly and no
reveal autoplays on navigation; reveal state stays presentation-only.

## Save scoping and errors

- The route save id is authoritative for all requests and page context.
- `last-selected-save` is only a fallback for `/`; explicit save-scoped URLs
  never read it and no tab subscribes to storage events, so tabs stay
  independent.
- Deleted/nonexistent saves render a recoverable “Save unavailable” notice
  with a link to `/saves`, never a blank page or another save’s data.
- Malformed athlete ids (non-positive integers) render a recoverable
  “Invalid athlete link” notice with links to dashboard/live.

## Hosting

- Vite dev serves the SPA entry for UI routes and proxies `/api`.
- ASP.NET Core serves `wwwroot` plus `MapFallbackToFile("index.html")` for UI
  deep links; unknown `/api/*` returns a JSON 404 before that fallback so
  server errors are unaffected.

## Future extensions

New save-scoped pages must use `/saves/:saveId/<area>` and reuse the
builders. Reserved for MSS-041:

- `/saves/:saveId/leagues/:leagueId` via `leagueStandingsPath(saveId, leagueId)`
  — first-class league standings detail. MSS-040 documents the builder only;
  the parser treats it as notFound until MSS-041 implements the page.

## Manual evidence (MSS-040 run)

ASP.NET Core built UI (`dotnet run`, `wwwroot` from `npm run build`):

- `GET /api/health` → `200`.
- `GET /saves` → `200 text/html` (SPA entry).
- `GET /saves/11111111-1111-1111-1111-111111111111/live?league=7` → `200 text/html`.
- `GET /saves/abc/athletes/42` → `200 text/html`.
- `GET /api/unknown-route-xyz` → `404 application/json {"error":"Unknown API route."}`
  (fallback never masks server errors).

Frontend unit evidence: `npm run test` covers route parse/build round-trips,
invalid athlete/query handling, the reserved MSS-041 path, and source checks
that shell/athlete navigation uses real links with native new-tab behavior
and route-authoritative save ids.

Browser checklist (per release, Vite dev + built UI):

1. Copy a profile URL, paste in a fresh tab, reload — same athlete/save.
2. Ctrl/Cmd-click and middle-click a card name — opens the correct profile in
   a new tab; two profiles plus Live/History coexist in different tabs.
3. Reload `/saves/:saveId/live?league=X&round=Y` and the matching history URL
   — same rounds, no resimulation.
4. Back/Forward across Dashboard/Live/History/profile — address bar matches.
5. Open save A in tab 1 and save B in tab 2 — neither tab redirects the other.
6. Open a deleted save id and `/saves/abc/athletes/xyz` — recoverable notices.

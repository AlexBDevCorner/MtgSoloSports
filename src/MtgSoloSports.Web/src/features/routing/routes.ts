/**
 * MSS-040 browser routing convention, extended by MSS-041 with Standings.
 *
 * Every main page and athlete profile has a stable, copyable URL. Save-scoped
 * routes encode the save identifier; profile routes encode the athlete id.
 *
 * Route shapes:
 * - `/` -> root resolver (last-selected-save fallback or Saves landing)
 * - `/saves` -> save management
 * - `/saves/:saveId/dashboard`
 * - `/saves/:saveId/live?league=<id>&round=<n>`
 * - `/saves/:saveId/live?event=<event|selection key>&season=<n>&group=<n>&round=<n>`
 * - `/saves/:saveId/live?transition=<movement|rebalance>&season=<fromSeason>` (MSS-053 transition reveal)
 * - `/saves/:saveId/history?season=<n>&competition=<id>&stage=<n>&round=<n>`
 * - `/saves/:saveId/standings?league=<id>&season=<n>&view=season|matrix`
 * - `/saves/:saveId/leagues` -> leagues overview (MSS-085)
 * - `/saves/:saveId/leagues/:leagueKey` -> one league profile, stable cross-season key (MSS-085)
 * - `/saves/:saveId/leagues/:leagueId` (MSS-040 reservation, now a Standings alias)
 * - `/saves/:saveId/leagues/:leagueId/standings?season=<n>&view=season|matrix`
 * - `/saves/:saveId/qualifiers?season=<n>` -> qualifier overview (MSS-060)
 * - `/saves/:saveId/qualifiers/superleague?season=<n>` -> one Superleague qualifier
 * - `/saves/:saveId/qualifiers/f1f2/:color?season=<n>` -> one F1↔F2 qualifier
 * - `/saves/:saveId/qualifiers/f2f3/:color?season=<n>` -> one F2↔F3 qualifier
 * - `/saves/:saveId/records?view=fame|career|scoring|honours` (MSS-140)
 * - `/saves/:saveId/cups`
 * - `/saves/:saveId/cups/:cup/:season` (`cup` = `color` | `type` | `chaos`) -> one Cup edition
 * - `/saves/:saveId/cups/:cup/teams/:teamKey` (`cup` = `color` | `type`) -> one Cup team's history
 * - `/saves/:saveId/athletes?{search}` -> athlete search/browse (MSS-052)
 * - `/saves/:saveId/athletes/:athleteId`
 * - `/saves/:saveId/athletes/:athleteId/compare[/:opponentId]` -> head-to-head comparison (MSS-160)
 *
 * Query-string scheme (minimal, documented):
 * - Live uses `league` (league id) and `round` (round number). Absent values
 *   fall back to per-save stored league then first league, and to the latest
 *   persisted round. Present values are authoritative and shareable.
 * - History uses `season`, `competition` (league id), `stage`, `round`.
 *   Absent values fall back to the latest available entry at each level.
 *   Present values restore that exact season/competition/stage/round and are
 *   shareable across tabs.
 * - Standings uses `league` (league id), `season` (season number) and
 *   `view` (`season` default or `matrix`). Absent league/season fall back to
 *   Superleague (first league for legacy saves without one) and latest
 *   season; switching seasons preserves the selected league by id and falls
 *   back to Superleague/first only when it is missing. An explicit league id
 *   that is not part of the selected season is an error, never a silent
 *   substitution. Present values are authoritative and shareable.
 * - Athlete search (`/saves/:saveId/athletes`) keeps free-text query,
 *   sporting filters, sort and pagination in the query string
 *   (`?q=&colours=&types=&current=&minNonPool=&maxNonPool=&minHonours=&...&sort=&dir=&skip=&take=`).
 *   Absent values fall back to page defaults; present values restore that
 *   exact search and are shareable across tabs.
 *
 * Save IDs in the URL are authoritative for requests and page context. The
 * `localStorage` last-selected-save value is only a fallback for the root
 * entry flow and never overrides an explicit save-scoped URL.
 */

import {
  isEventKey,
  isSelectionKey,
  isTransitionKey,
  type EventKey,
  type SelectionKey,
  type TransitionKey,
} from '../events/eventModel.ts';
import { qualifierBoundaryFromSegment, type QualifierBoundary } from '../../shared/leagueTiers.ts';

export type StandingsView = 'season' | 'matrix';

export type CupKind = 'color' | 'type' | 'chaos';

/**
 * MSS-140 Records views. `fame` (Hall of Fame career leaders) is the
 * default; `career` shows career records, `scoring` shows League scoring
 * plus Individual/Team Cups, `honours` shows official honours plus recent
 * record breaks. Absent or unknown `?view=` falls back to `fame`.
 */
export type RecordsView = 'fame' | 'career' | 'scoring' | 'honours';

export const RECORDS_VIEWS: readonly RecordsView[] = Object.freeze([
  'fame',
  'career',
  'scoring',
  'honours',
]);

export function isRecordsView(value: string | null | undefined): value is RecordsView {
  return value === 'fame' || value === 'career' || value === 'scoring' || value === 'honours';
}

/** Which Cups page a `/cups` URL names: the hub, one edition or one team. Chaos has editions but no team histories. */
export type CupsView =
  | { kind: 'hub' }
  | { kind: 'edition'; cup: CupKind; season: number }
  | { kind: 'team'; cup: Exclude<CupKind, 'chaos'>; teamKey: string };

export type Route =
  | { name: 'root' }
  | { name: 'saves' }
  | { name: 'dashboard'; saveId: string }
  | {
      name: 'live';
      saveId: string;
      leagueId: number | null;
      round: number | null;
      event: EventKey | null;
      /** Cup squad selection shown on Live (`?event=color-cup-selection`). */
      selection: SelectionKey | null;
      /**
       * Postseason transition reveal shown on Live
       * (`?transition=movement|rebalance&season=<fromSeason>`). Read-only
       * presentation over the persisted movement/rebalance result; the
       * sporting mutation runs from the Dashboard before navigating here.
       */
      transition: TransitionKey | null;
      eventSeason: number | null;
      group: number | null;
      /**
       * MSS-079 Type Cup tournament stage on Live (`tournamentPhase` 0/1/2 and
       * `qualificationGroup`, 0 for Legacy/Final). Absent keeps legacy
       * group/round-only URLs working for single-stage events; multi-stage
       * Type Cups need it to address the same squad rank group/round in
       * distinct qualification groups and the Final.
       */
      tournamentPhase: number | null;
      qualificationGroup: number | null;
      /**
       * MSS-109 Chaos Cup stage on Live (`stage` 0..5 for the six 32-athlete
       * group stages; 5 is the single-group Final). Only meaningful with
       * `?event=chaos-cup`; absent follows the canonical (active, else latest
       * drawn) stage. Zero is a valid first stage, unlike the positive-only
       * league/round ids.
       */
      stage: number | null;
      /**
       * Individual qualifier identity on Live (MSS-069):
       * `superleague` or `f1f2-<color>` / `f2f3-<color>` (color lower-case,
       * e.g. `f1f2-white`). Absent with `event=qualifier` means the
       * Superleague event for compatibility. Each of the 17 qualifiers keeps
       * its own `Round N / 16` progress; the phase-wide `X / 17` and
       * `Y / 272` totals live on the qualifier overview only.
       */
      qualifier: string | null;
    }
  | {
      name: 'history';
      saveId: string;
      season: number | null;
      competitionId: number | null;
      stage: number | null;
      round: number | null;
      event: EventKey | null;
      group: number | null;
      /** MSS-079 Type Cup tournament stage for history replay (see live). */
      tournamentPhase: number | null;
      qualificationGroup: number | null;
    }
  | {
      name: 'standings';
      saveId: string;
      leagueId: number | null;
      season: number | null;
      view: StandingsView | null;
    }
  | {
      name: 'leagues';
      saveId: string;
      /** Stable cross-season league key; null shows the overview. */
      leagueKey: string | null;
    }
  | {
      name: 'qualifiers';
      saveId: string;
      /** Qualifier boundary (`superleague` | `f1f2` | `f2f3`); null shows the overview. */
      boundary: QualifierBoundary | null;
      /** Sporting color name for feeder qualifiers; null for the overview and Superleague. */
      color: string | null;
      /** Source season of the transition; null follows the latest resolved qualifiers. */
      season: number | null;
    }
  | { name: 'records'; saveId: string; view: RecordsView | null }
  | { name: 'reports'; saveId: string }
  | { name: 'cups'; saveId: string; view: CupsView }
  | { name: 'athletes'; saveId: string; search: string }
  | { name: 'athlete'; saveId: string; athleteId: number; rawAthleteId: string }
  | {
      name: 'athleteCompare';
      saveId: string;
      athleteId: number;
      opponentId: number | null;
    }
  | { name: 'invalidAthlete'; saveId: string; rawAthleteId: string }
  | { name: 'notFound'; path: string };

export function savesPath(): string {
  return '/saves';
}

export function dashboardPath(saveId: string): string {
  return `/saves/${encodeURIComponent(saveId)}/dashboard`;
}

export function livePath(
  saveId: string,
  query?: {
    league?: number | null;
    round?: number | null;
    event?: EventKey | SelectionKey | null;
    transition?: TransitionKey | null;
    season?: number | null;
    group?: number | null;
    qualifier?: string | null;
    tournamentPhase?: number | null;
    qualificationGroup?: number | null;
    stage?: number | null;
  },
): string {
  const params = new URLSearchParams();
  if (query?.league !== undefined && query.league !== null) {
    params.set('league', String(query.league));
  }
  if (query?.round !== undefined && query.round !== null) {
    params.set('round', String(query.round));
  }
  if (query?.event !== undefined && query.event !== null) {
    params.set('event', query.event);
  }
  if (query?.transition !== undefined && query.transition !== null) {
    params.set('transition', query.transition);
  }
  if (query?.season !== undefined && query.season !== null) {
    params.set('season', String(query.season));
  }
  if (query?.group !== undefined && query.group !== null) {
    params.set('group', String(query.group));
  }
  if (query?.qualifier !== undefined && query.qualifier !== null && query.qualifier !== '') {
    params.set('qualifier', query.qualifier);
  }
  if (query?.tournamentPhase !== undefined && query.tournamentPhase !== null) {
    params.set('tournamentPhase', String(query.tournamentPhase));
  }
  if (query?.qualificationGroup !== undefined && query.qualificationGroup !== null) {
    params.set('qualificationGroup', String(query.qualificationGroup));
  }
  if (query?.stage !== undefined && query.stage !== null) {
    params.set('stage', String(query.stage));
  }
  const suffix = params.size > 0 ? `?${params.toString()}` : '';
  return `/saves/${encodeURIComponent(saveId)}/live${suffix}`;
}

/**
 * Live URL for one Chaos Cup group (MSS-109). `stage` is 0..5, `group` is
 * 1-based within the stage and `round` selects a persisted round (null follows
 * the latest). Refresh, Back/Forward and reopening history preserve the same
 * group without simulating anything.
 */
export function chaosLivePath(
  saveId: string,
  season: number | null,
  stage: number | null,
  group: number | null,
  round?: number | null,
): string {
  return livePath(saveId, { event: 'chaos-cup', season, stage, group, round: round ?? null });
}

/**
 * Live URL for one individual qualifier (MSS-069). `qualifier` is
 * `superleague` or `f1f2-<color>` / `f2f3-<color>` (see
 * `qualifierLiveParam`); `round` selects a persisted round, null follows the
 * latest. Refresh, Back/Forward and reopening history preserve the same event
 * without simulating anything.
 */
export function qualifierLivePath(
  saveId: string,
  qualifier: string,
  season: number | null,
  round?: number | null,
): string {
  return livePath(saveId, { event: 'qualifier', qualifier, season, round: round ?? null });
}

export function historyPath(
  saveId: string,
  query?: {
    season?: number | null;
    competition?: number | null;
    stage?: number | null;
    round?: number | null;
    event?: EventKey | null;
    group?: number | null;
    tournamentPhase?: number | null;
    qualificationGroup?: number | null;
  },
): string {
  const params = new URLSearchParams();
  if (query?.season !== undefined && query.season !== null) {
    params.set('season', String(query.season));
  }
  if (query?.competition !== undefined && query.competition !== null) {
    params.set('competition', String(query.competition));
  }
  if (query?.stage !== undefined && query.stage !== null) {
    params.set('stage', String(query.stage));
  }
  if (query?.round !== undefined && query.round !== null) {
    params.set('round', String(query.round));
  }
  if (query?.event !== undefined && query.event !== null) {
    params.set('event', query.event);
  }
  if (query?.group !== undefined && query.group !== null) {
    params.set('group', String(query.group));
  }
  if (query?.tournamentPhase !== undefined && query.tournamentPhase !== null) {
    params.set('tournamentPhase', String(query.tournamentPhase));
  }
  if (query?.qualificationGroup !== undefined && query.qualificationGroup !== null) {
    params.set('qualificationGroup', String(query.qualificationGroup));
  }
  const suffix = params.size > 0 ? `?${params.toString()}` : '';
  return `/saves/${encodeURIComponent(saveId)}/history${suffix}`;
}

/**
 * Qualifier overview for a transition, e.g. `/saves/:saveId/qualifiers?season=2`.
 * Season is the source season; absent follows the latest resolved qualifiers.
 * One row per qualifier (1 v1, 17 tiered: Superleague plus 8 F1↔F2 and
 * 8 F2↔F3 colors) with completion state from persisted facts.
 */
export function qualifiersPath(saveId: string, query?: { season?: number | null }): string {
  const params = new URLSearchParams();
  if (query?.season !== undefined && query.season !== null) {
    params.set('season', String(query.season));
  }
  const suffix = params.size > 0 ? `?${params.toString()}` : '';
  return `/saves/${encodeURIComponent(saveId)}/qualifiers${suffix}`;
}

/**
 * One qualifier event, e.g. `/saves/:saveId/qualifiers/f1f2/white?season=2`
 * or `/saves/:saveId/qualifiers/superleague?season=2`. Boundary segments are
 * `superleague` | `f1f2` | `f2f3`; color is the sporting-color name (any
 * case). The same page serves 32-athlete Superleague and 16-athlete feeder
 * fields from data.
 */
export function qualifierPath(
  saveId: string,
  boundary: QualifierBoundary,
  color: string | null,
  query?: { season?: number | null },
): string {
  const params = new URLSearchParams();
  if (query?.season !== undefined && query.season !== null) {
    params.set('season', String(query.season));
  }
  const suffix = params.size > 0 ? `?${params.toString()}` : '';
  const segment =
    boundary === 'Feeder1Feeder2' ? 'f1f2' : boundary === 'Feeder2Feeder3' ? 'f2f3' : 'superleague';
  const colorPart =
    boundary === 'Superleague' || !color ? '' : `/${encodeURIComponent(color.toLowerCase())}`;
  return `/saves/${encodeURIComponent(saveId)}/qualifiers/${segment}${colorPart}${suffix}`;
}

/**
 * MSS-140 Records entry point, e.g. `/saves/:saveId/records?view=scoring`.
 * The Hall of Fame (`fame`) is canonical without a query; absent, `fame`
 * and unknown values all render it. Other views are reflected in the URL
 * and survive refresh, Back/Forward and new tabs.
 */
export function recordsPath(saveId: string, query?: { view?: RecordsView | null }): string {
  const view = query?.view ?? null;
  if (view === null || view === 'fame') {
    return `/saves/${encodeURIComponent(saveId)}/records`;
  }
  const params = new URLSearchParams();
  params.set('view', view);
  return `/saves/${encodeURIComponent(saveId)}/records?${params.toString()}`;
}

export function reportsPath(saveId: string): string {
  return `/saves/${encodeURIComponent(saveId)}/reports`;
}

export function cupsPath(saveId: string): string {
  return `/saves/${encodeURIComponent(saveId)}/cups`;
}

/** One Cup edition: the Color or Type Cup played after `season`. */
export function cupEditionPath(saveId: string, cup: CupKind, season: number): string {
  return `/saves/${encodeURIComponent(saveId)}/cups/${cup}/${season}`;
}

/** One Cup team. Color keys are lower-case color names; Type keys are creature types. */
export function cupTeamPath(saveId: string, cup: CupKind, teamKey: string): string {
  return `/saves/${encodeURIComponent(saveId)}/cups/${cup}/teams/${encodeURIComponent(teamKey)}`;
}

export function athletePath(saveId: string, athleteId: number): string {
  return `/saves/${encodeURIComponent(saveId)}/athletes/${athleteId}`;
}

/**
 * Head-to-head comparison for one athlete, with or without a chosen opponent.
 */
export function athleteComparePath(
  saveId: string,
  athleteId: number,
  opponentId?: number | null,
): string {
  const base = `/saves/${encodeURIComponent(saveId)}/athletes/${athleteId}/compare`;
  return opponentId === undefined || opponentId === null ? base : `${base}/${opponentId}`;
}

/**
 * Athlete search/browse entry point, e.g.
 * `/saves/:saveId/athletes?q=faerie&minNonPool=5&sort=honours&dir=desc`.
 * Free text, filters, sort and pagination are reflected in the URL and
 * survive refresh, Back/Forward and new tabs.
 */
export function athletesPath(saveId: string, search?: string): string {
  const suffix = search && search.length > 0 ? (search.startsWith('?') ? search : `?${search}`) : '';
  return `/saves/${encodeURIComponent(saveId)}/athletes${suffix}`;
}

/**
 * Leagues overview: every official league identity in the universe.
 */
export function leaguesPath(saveId: string): string {
  return `/saves/${encodeURIComponent(saveId)}/leagues`;
}

/**
 * One league profile by stable cross-season key (e.g. `superleague`,
 * `feeder-1-white`), surviving refresh, Back/Forward and universe switches.
 */
export function leaguePath(saveId: string, leagueKey: string): string {
  return `/saves/${encodeURIComponent(saveId)}/leagues/${encodeURIComponent(leagueKey)}`;
}

/**
 * MSS-040 reservation, now a first-class Standings alias (MSS-041).
 * Keep the exact `/saves/:saveId/leagues/:leagueId` shape for compatibility;
 * the parser maps it to the standings route when the segment is numeric.
 */
export function leagueStandingsPath(saveId: string, leagueId: number): string {
  return `/saves/${encodeURIComponent(saveId)}/leagues/${leagueId}`;
}

/**
 * Canonical league-scoped standings detail route, e.g.
 * `/saves/:saveId/leagues/:leagueId/standings?season=N&view=season`.
 */
export function standingsLeaguePath(
  saveId: string,
  leagueId: number,
  query?: { season?: number | null; view?: StandingsView | null },
): string {
  const params = new URLSearchParams();
  if (query?.season !== undefined && query.season !== null) {
    params.set('season', String(query.season));
  }
  if (query?.view !== undefined && query.view !== null) {
    params.set('view', query.view);
  }
  const suffix = params.size > 0 ? `?${params.toString()}` : '';
  return `/saves/${encodeURIComponent(saveId)}/leagues/${leagueId}/standings${suffix}`;
}

/**
 * Save-scoped standings entry point, e.g.
 * `/saves/:saveId/standings?league=<id>&season=<n>&view=season|matrix`.
 * League/season/view selections are reflected in the URL and survive refresh,
 * Back/Forward and new tabs.
 */
export function standingsPath(
  saveId: string,
  query?: { league?: number | null; season?: number | null; view?: StandingsView | null },
): string {
  const params = new URLSearchParams();
  if (query?.league !== undefined && query.league !== null) {
    params.set('league', String(query.league));
  }
  if (query?.season !== undefined && query.season !== null) {
    params.set('season', String(query.season));
  }
  if (query?.view !== undefined && query.view !== null) {
    params.set('view', query.view);
  }
  const suffix = params.size > 0 ? `?${params.toString()}` : '';
  return `/saves/${encodeURIComponent(saveId)}/standings${suffix}`;
}

export function routeSaveId(route: Route): string | null {
  switch (route.name) {
    case 'dashboard':
    case 'live':
    case 'history':
    case 'standings':
    case 'leagues':
    case 'qualifiers':
    case 'records':
    case 'reports':
    case 'cups':
    case 'athlete':
    case 'athleteCompare':
    case 'invalidAthlete':
    case 'athletes':
      return route.saveId;
    default:
      return null;
  }
}

function parsePositiveInt(raw: string | null): number | null {
  if (raw === null || raw.trim() === '') {
    return null;
  }
  const parsed = Number.parseInt(raw, 10);
  if (!Number.isInteger(parsed) || parsed <= 0) {
    return null;
  }
  // Reject values with trailing junk such as "12abc".
  if (String(parsed) !== raw.trim()) {
    return null;
  }
  return parsed;
}

function parseOptionalPositiveInt(params: URLSearchParams, key: string): number | null {
  const raw = params.get(key);
  if (raw === null || raw === '') {
    return null;
  }
  const parsed = Number.parseInt(raw, 10);
  if (!Number.isInteger(parsed) || parsed <= 0) {
    return null;
  }
  if (String(parsed) !== raw.trim()) {
    return null;
  }
  return parsed;
}

function parseEvent(params: URLSearchParams): EventKey | null {
  const value = params.get('event');
  return isEventKey(value) ? value : null;
}

function parseSelection(params: URLSearchParams): SelectionKey | null {
  const value = params.get('event');
  return isSelectionKey(value) ? value : null;
}

/**
 * MSS-079 Type Cup tournament phase (`tournamentPhase` 0/1/2). Unknown or
 * absent values stay null so legacy group/round-only URLs keep working for
 * single-stage events.
 */
function parseTournamentPhase(params: URLSearchParams): number | null {
  const raw = params.get('tournamentPhase');
  if (raw === null || raw.trim() === '') {
    return null;
  }
  const parsed = Number.parseInt(raw.trim(), 10);
  if (!Number.isInteger(parsed) || parsed < 0 || parsed > 2) {
    return null;
  }
  if (String(parsed) !== raw.trim()) {
    return null;
  }
  return parsed;
}

/**
 * MSS-079 Type Cup qualification group (`qualificationGroup`, 0 for
 * Legacy/Final, 1+ for qualification groups). Absent stays null for legacy
 * URLs; explicit 0 is preserved for Final stages.
 */
function parseQualificationGroup(params: URLSearchParams): number | null {
  const raw = params.get('qualificationGroup');
  if (raw === null || raw.trim() === '') {
    return null;
  }
  const parsed = Number.parseInt(raw.trim(), 10);
  if (!Number.isInteger(parsed) || parsed < 0) {
    return null;
  }
  if (String(parsed) !== raw.trim()) {
    return null;
  }
  return parsed;
}

/**
 * MSS-109 Chaos Cup stage (`stage` 0..5). Zero is the valid first stage, so
 * the positive-only league/round parser cannot be reused. Unknown or absent
 * values stay null so legacy Live URLs keep working.
 */
function parseChaosStage(params: URLSearchParams): number | null {
  const raw = params.get('stage');
  if (raw === null || raw.trim() === '') {
    return null;
  }
  const parsed = Number.parseInt(raw.trim(), 10);
  if (!Number.isInteger(parsed) || parsed < 0 || parsed > 5) {
    return null;
  }
  if (String(parsed) !== raw.trim()) {
    return null;
  }
  return parsed;
}

function parseTransition(params: URLSearchParams): TransitionKey | null {
  const value = params.get('transition');
  return isTransitionKey(value) ? value : null;
}

/**
 * Individual qualifier identity on Live (`?qualifier=superleague` or
 * `?qualifier=f1f2-white`). Validated against the canonical 17-event shape;
 * unknown values are ignored so old `?event=qualifier` links keep meaning the
 * Superleague event.
 */
function parseQualifier(params: URLSearchParams): string | null {
  const raw = (params.get('qualifier') ?? '').trim().toLowerCase();
  if (!raw) {
    return null;
  }
  if (raw === 'superleague' || raw === 'sl') {
    return 'superleague';
  }
  const match = /^f(1f2|2f3)-([a-z]+)$/.exec(raw);
  if (!match) {
    return null;
  }
  const boundary = match[1] === '1f2' ? 'f1f2' : 'f2f3';
  const color = match[2]!;
  const known = ['white', 'blue', 'black', 'red', 'green', 'multicolor', 'hybrid', 'colorless'];
  if (!known.includes(color)) {
    return null;
  }
  return `${boundary}-${color}`;
}

function normalizePathname(pathname: string): string {
  if (pathname.length > 1 && pathname.endsWith('/')) {
    return pathname.slice(0, -1);
  }
  return pathname;
}

/**
 * Parse a browser location into a typed route. Pure and DOM-free so it is
 * unit-testable and usable in both the app and tests.
 */
export function parseRoute(pathname: string, search: string): Route {
  const normalized = normalizePathname(pathname);
  if (normalized === '/' || normalized === '') {
    return { name: 'root' };
  }
  if (normalized === '/saves') {
    return { name: 'saves' };
  }

  const segments = normalized.split('/').filter((part) => part.length > 0);
  // Expected: saves/:saveId/<area>[/<id>]
  if (segments.length < 3 || segments[0] !== 'saves') {
    return { name: 'notFound', path: pathname + search };
  }
  const saveId = decodeURIComponentSafe(segments[1] ?? '');
  if (!saveId) {
    return { name: 'notFound', path: pathname + search };
  }
  const area = segments[2] ?? '';
  const params = new URLSearchParams(search.startsWith('?') ? search.slice(1) : search);

  switch (area) {
    case 'dashboard':
      if (segments.length !== 3) {
        return { name: 'notFound', path: pathname + search };
      }
      return { name: 'dashboard', saveId };
    case 'live':
      if (segments.length !== 3) {
        return { name: 'notFound', path: pathname + search };
      }
      return {
        name: 'live',
        saveId,
        leagueId: parseOptionalPositiveInt(params, 'league'),
        round: parseOptionalPositiveInt(params, 'round'),
        event: parseEvent(params),
        selection: parseSelection(params),
        transition: parseTransition(params),
        eventSeason:
          parseEvent(params) || parseSelection(params) || parseTransition(params)
            ? parseOptionalPositiveInt(params, 'season')
            : null,
        group: parseEvent(params) ? parseOptionalPositiveInt(params, 'group') : null,
        tournamentPhase: parseEvent(params) ? parseTournamentPhase(params) : null,
        qualificationGroup: parseEvent(params) ? parseQualificationGroup(params) : null,
        stage: parseEvent(params) ? parseChaosStage(params) : null,
        qualifier: parseQualifier(params),
      };
    case 'history':
      if (segments.length !== 3) {
        return { name: 'notFound', path: pathname + search };
      }
      return {
        name: 'history',
        saveId,
        season: parseOptionalPositiveInt(params, 'season'),
        competitionId: parseOptionalPositiveInt(params, 'competition'),
        stage: parseOptionalPositiveInt(params, 'stage'),
        round: parseOptionalPositiveInt(params, 'round'),
        event: parseEvent(params),
        group: parseEvent(params) ? parseOptionalPositiveInt(params, 'group') : null,
        tournamentPhase: parseEvent(params) ? parseTournamentPhase(params) : null,
        qualificationGroup: parseEvent(params) ? parseQualificationGroup(params) : null,
      };
    case 'records':
      if (segments.length !== 3) {
        return { name: 'notFound', path: pathname + search };
      }
      return { name: 'records', saveId, view: parseRecordsView(params.get('view')) };
    case 'reports':
      if (segments.length !== 3) {
        return { name: 'notFound', path: pathname + search };
      }
      return { name: 'reports', saveId };
    case 'qualifiers': {
      // MSS-060 qualifier overview plus per-event detail:
      // `/saves/:saveId/qualifiers?season=N`,
      // `/saves/:saveId/qualifiers/superleague?season=N`,
      // `/saves/:saveId/qualifiers/f1f2/:color?season=N`.
      // segments: ['saves', saveId, 'qualifiers', boundary?, color?]
      if (segments.length === 3) {
        return {
          name: 'qualifiers',
          saveId,
          boundary: null,
          color: null,
          season: parseOptionalPositiveInt(params, 'season'),
        };
      }
      if (segments.length === 4 || segments.length === 5) {
        const boundary = qualifierBoundaryFromSegment(segments[3] ?? '');
        if (boundary === null) {
          return { name: 'notFound', path: pathname + search };
        }
        if (boundary === 'Superleague') {
          if (segments.length !== 4) {
            return { name: 'notFound', path: pathname + search };
          }
          return {
            name: 'qualifiers',
            saveId,
            boundary,
            color: null,
            season: parseOptionalPositiveInt(params, 'season'),
          };
        }
        if (segments.length !== 5) {
          return { name: 'notFound', path: pathname + search };
        }
        const color = decodeURIComponentSafe(segments[4] ?? '').trim();
        if (!color) {
          return { name: 'notFound', path: pathname + search };
        }
        return {
          name: 'qualifiers',
          saveId,
          boundary,
          color,
          season: parseOptionalPositiveInt(params, 'season'),
        };
      }
      return { name: 'notFound', path: pathname + search };
    }
    case 'cups': {
      const view = parseCupsView(segments.slice(3));
      return view ? { name: 'cups', saveId, view } : { name: 'notFound', path: pathname + search };
    }
    case 'standings': {
      if (segments.length !== 3) {
        return { name: 'notFound', path: pathname + search };
      }
      return {
        name: 'standings',
        saveId,
        leagueId: parseOptionalPositiveInt(params, 'league'),
        season: parseOptionalPositiveInt(params, 'season'),
        view: parseStandingsView(params.get('view')),
      };
    }
    case 'leagues': {
      // MSS-085 league profiles share the `/leagues` prefix with the
      // MSS-040/041 standings alias. Disambiguation is exact:
      // - `/saves/:saveId/leagues` -> leagues overview
      // - `/saves/:saveId/leagues/:leagueId/standings` -> standings detail
      // - `/saves/:saveId/leagues/:numericId` -> standings alias (compat)
      // - `/saves/:saveId/leagues/:stableKey` -> league profile
      // segments: ['saves', saveId, 'leagues', key?, ('standings'?)]
      if (segments.length === 3) {
        return { name: 'leagues', saveId, leagueKey: null };
      }
      if (segments.length === 5 && segments[4] === 'standings') {
        const leagueId = parsePositiveInt(segments[3] ?? '');
        if (leagueId === null) {
          return { name: 'notFound', path: pathname + search };
        }
        return {
          name: 'standings',
          saveId,
          leagueId,
          season: parseOptionalPositiveInt(params, 'season'),
          view: parseStandingsView(params.get('view')),
        };
      }
      if (segments.length === 4) {
        const raw = segments[3] ?? '';
        const numeric = parsePositiveInt(raw);
        if (numeric !== null) {
          return {
            name: 'standings',
            saveId,
            leagueId: numeric,
            season: parseOptionalPositiveInt(params, 'season'),
            view: parseStandingsView(params.get('view')),
          };
        }
        const key = decodeURIComponentSafe(raw).trim().toLowerCase();
        if (!key) {
          return { name: 'notFound', path: pathname + search };
        }
        return { name: 'leagues', saveId, leagueKey: key };
      }
      return { name: 'notFound', path: pathname + search };
    }
    case 'athletes': {
      if (segments.length === 3) {
        return { name: 'athletes', saveId, search: search.startsWith('?') ? search : search ? `?${search}` : '' };
      }
      if ((segments.length === 5 || segments.length === 6) && segments[4] === 'compare') {
        const raw = segments[3] ?? '';
        const parsed = parsePositiveInt(raw);
        if (parsed === null) {
          return { name: 'invalidAthlete', saveId, rawAthleteId: raw };
        }
        if (segments.length === 5) {
          return { name: 'athleteCompare', saveId, athleteId: parsed, opponentId: null };
        }
        const rawOpponent = segments[5] ?? '';
        const opponent = parsePositiveInt(rawOpponent);
        if (opponent === null) {
          return { name: 'invalidAthlete', saveId, rawAthleteId: rawOpponent };
        }
        return { name: 'athleteCompare', saveId, athleteId: parsed, opponentId: opponent };
      }
      if (segments.length !== 4) {
        return { name: 'notFound', path: pathname + search };
      }
      const raw = segments[3] ?? '';
      const parsed = parsePositiveInt(raw);
      if (parsed === null) {
        return { name: 'invalidAthlete', saveId, rawAthleteId: raw };
      }
      return { name: 'athlete', saveId, athleteId: parsed, rawAthleteId: raw };
    }
    default:
      return { name: 'notFound', path: pathname + search };
  }
}

function decodeURIComponentSafe(value: string): string {
  try {
    return decodeURIComponent(value);
  } catch {
    return value;
  }
}

/**
 * `teams` is a reserved segment, so it never parses as a season. Chaos has
 * editions but no team histories: `/cups/chaos/:season` parses, while
 * `/cups/chaos/teams/*` stays notFound (MSS-111).
 */
function parseCupsView(rest: string[]): CupsView | null {
  if (rest.length === 0) {
    return { kind: 'hub' };
  }
  const cup = rest[0];
  if (cup !== 'color' && cup !== 'type' && cup !== 'chaos') {
    return null;
  }
  if (rest.length === 2) {
    const season = parsePositiveInt(rest[1] ?? '');
    return season === null ? null : { kind: 'edition', cup: cup as CupKind, season };
  }
  if (rest.length === 3 && rest[1] === 'teams') {
    if (cup === 'chaos') {
      return null;
    }
    const teamKey = decodeURIComponentSafe(rest[2] ?? '').trim();
    return teamKey ? { kind: 'team', cup: cup as Exclude<CupKind, 'chaos'>, teamKey } : null;
  }
  return null;
}

function parseStandingsView(raw: string | null): StandingsView | null {
  if (raw === null || raw === '') {
    return null;
  }
  const normalized = raw.trim().toLowerCase();
  if (normalized === 'season' || normalized === 'matrix') {
    return normalized;
  }
  return null;
}

/**
 * MSS-140 Records view query (`view=fame|career|scoring|honours`). Absent
 * or unknown values stay null so the page falls back to Hall of Fame
 * instead of crashing on a shared or hand-edited URL.
 */
function parseRecordsView(raw: string | null): RecordsView | null {
  if (raw === null || raw === '') {
    return null;
  }
  const normalized = raw.trim().toLowerCase();
  if (isRecordsView(normalized)) {
    return normalized;
  }
  return null;
}

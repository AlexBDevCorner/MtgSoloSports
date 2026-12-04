import { useEffect, useState } from 'react';
import { ApiError, apiErrorMessage, isAbort } from '../../shared/api/http';
import {
  fetchSaveDetail,
  fetchSeason1Leagues,
  fetchSeasonProgress,
  fetchSeasonStatus,
  type Season1Leagues,
  type SeasonProgress,
  type SeasonStatus,
} from './dashboardApi';
import type { SaveDetail } from '../saves/savesApi';
import type { StoryEventItem } from '../stories/storiesApi';
import { fetchRecentStories } from '../stories/storiesApi';
import { fetchCurrentStandings, type CurrentStandingRow } from '../athletes/athleteApi';
import { fetchHonours, type Honour } from '../records/recordsApi';
import { fetchHallOfFame, fetchRecordSummary, type HallOfFameLeader, type Records } from '../records/recordsApi';

export interface DashboardLeaderBoard {
  leagueId: number;
  leagueName: string;
  leagueKind: string;
  total: number;
  top: CurrentStandingRow[];
}

export interface DashboardData {
  detail: SaveDetail;
  progress: SeasonProgress;
  rosters: Season1Leagues | null;
  status: SeasonStatus | null;
  /**
   * MSS-070: a failed season-status fetch is NOT the same as unavailable
   * data. Consumers must surface this as an actionable error with retry and
   * must never reduce it to a false "nothing left to run" completion.
   */
  statusError: string | null;
  stories: StoryEventItem[];
  leaders: DashboardLeaderBoard[];
  superleagueComposition: Array<{ color: string; count: number }>;
  recentHonours: Honour[];
  records: Records | null;
  hallOfFame: HallOfFameLeader[];
}

export interface DashboardState {
  data: DashboardData | null;
  loading: boolean;
  error: string | null;
  notFound: boolean;
  refresh: () => void;
  /**
   * MSS-124: monotonic refresh generation. Increments on every `refresh()`
   * so the stage-completion guard can prove a snapshot/error belongs to a
   * refresh started after the stage mutation settled, instead of comparing
   * data identity to a pre-mutation baseline.
   */
  revision: number;
}

export function useDashboard(saveId: string | null, includeOverview: boolean): DashboardState {
  const [snapshot, setSnapshot] = useState<{ saveId: string; hasOverview: boolean; data: DashboardData } | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notFound, setNotFound] = useState(false);
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    if (!saveId) {
      setSnapshot(null);
      setLoading(false);
      setError(null);
      setNotFound(false);
      return;
    }
    const controller = new AbortController();
    const { signal } = controller;
    setLoading(true);
    setError(null);
    setNotFound(false);

    (async () => {
      const detail = await fetchSaveDetail(saveId, signal);
      const progress = await fetchSeasonProgress(saveId, detail.currentSeason, signal);
      let status: SeasonStatus | null = null;
      let statusError: string | null = null;
      try {
        status = await fetchSeasonStatus(saveId, signal);
      } catch (failure) {
        if (isAbort(failure)) {
          throw failure;
        }
        // MSS-070: keep the failure visible. A null status with no error
        // means "no data"; a null status WITH an error means "could not
        // load" and the season-flow card must offer retry, never a false
        // postseason completion.
        status = null;
        statusError = apiErrorMessage(failure);
      }
      if (!includeOverview) {
        return {
          detail, progress, status, statusError,
          rosters: null, stories: [], leaders: [], superleagueComposition: [],
          recentHonours: [], records: null, hallOfFame: [],
        };
      }

      let rosters: Season1Leagues | null = null;
      try {
        rosters = await fetchSeason1Leagues(saveId, signal);
      } catch (failure) {
        if (failure instanceof ApiError && failure.status === 404) {
          rosters = null;
        } else if (isAbort(failure)) {
          throw failure;
        } else if (failure instanceof ApiError && failure.status === 400) {
          rosters = null;
        } else {
          throw failure;
        }
      }
      const stories = await loadStories(saveId, signal);
      const { leaders, superleagueComposition } = await loadLeaders(saveId, progress, signal);
      const recentHonours = await loadHonours(saveId, signal);
      const records = await loadRecordSummary(saveId, signal);
      const hallOfFame = await loadHallOfFame(saveId, signal);
      return { detail, progress, rosters, status, statusError, stories, leaders, superleagueComposition, recentHonours, records, hallOfFame };
    })()
      .then((loaded) => {
        if (signal.aborted) {
          return;
        }
        setSnapshot({ saveId, hasOverview: includeOverview, data: loaded });
        setLoading(false);
      })
      .catch((failure: unknown) => {
        if (signal.aborted || isAbort(failure)) {
          return;
        }
        if (failure instanceof ApiError && failure.status === 404) {
          setNotFound(true);
          setError('That save no longer exists.');
        } else {
          setError(apiErrorMessage(failure));
        }
        setLoading(false);
      });

    return () => {
      controller.abort();
    };
  }, [saveId, includeOverview, revision]);

  const data = snapshot?.saveId === saveId && (!includeOverview || snapshot.hasOverview) ? snapshot.data : null;
  return {
    data,
    loading,
    error,
    notFound,
    refresh: () => {
      setRevision((value) => value + 1);
    },
    revision,
  };
}

async function loadStories(saveId: string, signal: AbortSignal): Promise<StoryEventItem[]> {
  try {
    const feed = await fetchRecentStories(saveId, 20, signal);
    return feed.stories;
  } catch (failure) {
    if (isAbort(failure)) {
      throw failure;
    }
    return [];
  }
}

async function loadLeaders(
  saveId: string,
  progress: SeasonProgress,
  signal: AbortSignal,
): Promise<{ leaders: DashboardLeaderBoard[]; superleagueComposition: Array<{ color: string; count: number }> }> {
  // MSS-060 scale: the Dashboard fetches only the Superleague board eagerly.
  // Feeder division leaders load on demand from the division tabs
  // (FeederLeaders) so a 25-league pyramid never fires 25 standings requests
  // when only summaries are needed.
  const superleague = progress.leagues.find((league) => (league.leagueKind ?? '') === 'Superleague') ?? null;
  if (!superleague) {
    return { leaders: [], superleagueComposition: [] };
  }
  let standings: CurrentStandingRow[] = [];
  try {
    const loaded = await fetchCurrentStandings(saveId, superleague.leagueId, signal);
    standings = loaded.standings;
  } catch (failure) {
    if (isAbort(failure)) {
      throw failure;
    }
    standings = [];
  }
  const leaders: DashboardLeaderBoard[] = [
    {
      leagueId: superleague.leagueId,
      leagueName: superleague.leagueName,
      leagueKind: superleague.leagueKind ?? 'Superleague',
      total: standings.length,
      top: [...standings].sort((a, b) => a.seasonRank - b.seasonRank).slice(0, 5),
    },
  ];
  let superleagueComposition: Array<{ color: string; count: number }> = [];
  if (standings.length > 0) {
    const counts = new Map<string, number>();
    for (const row of standings) {
      const key = (row.sportingColorName ?? 'Unknown').trim() || 'Unknown';
      counts.set(key, (counts.get(key) ?? 0) + 1);
    }
    superleagueComposition = [...counts.entries()]
      .map(([color, count]) => ({ color, count }))
      .sort((a, b) => b.count - a.count || a.color.localeCompare(b.color));
  }
  return { leaders, superleagueComposition };
}

async function loadHonours(saveId: string, signal: AbortSignal): Promise<Honour[]> {
  try {
    const honours = await fetchHonours(saveId, signal);
    return [...honours.honours]
      .sort((a, b) => b.seasonNumber - a.seasonNumber || a.leagueName.localeCompare(b.leagueName))
      .slice(0, 10);
  } catch (failure) {
    if (isAbort(failure)) {
      throw failure;
    }
    return [];
  }
}

async function loadRecordSummary(saveId: string, signal: AbortSignal): Promise<Records | null> {
  try {
    return await fetchRecordSummary(saveId, signal);
  } catch (failure) {
    if (isAbort(failure)) {
      throw failure;
    }
    return null;
  }
}

async function loadHallOfFame(saveId: string, signal: AbortSignal): Promise<HallOfFameLeader[]> {
  try {
    const fame = await fetchHallOfFame(saveId, 5, signal);
    return fame.leaders;
  } catch (failure) {
    if (isAbort(failure)) {
      throw failure;
    }
    return [];
  }
}

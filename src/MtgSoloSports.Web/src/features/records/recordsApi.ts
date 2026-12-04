import { fetchJson } from '../../shared/api/http';

export interface Honour {
  seasonNumber: number;
  seasonId: number;
  leagueId: number;
  leagueName: string;
  leagueKind: number;
  honourKind: string;
  athleteId: number;
  athleteName: string;
  /** MSS-139 additive: stable league key for league honours; null for Cups/legacy. */
  leagueKey?: string | null;
}

export interface Honours {
  saveId: string;
  honours: Honour[];
}

export interface RecordHolder {
  athleteId: number;
  athleteName: string;
}

export interface CareerRecord {
  recordKey: string;
  label: string;
  value: number;
  valueDisplay: string;
  isBonus: boolean;
  isVacant: boolean;
  holders: RecordHolder[];
}

export interface RecordHistoryItem {
  athleteId: number;
  athleteName: string;
  recordKey: string;
  value: number;
  priorValue: number;
  seasonNumber: number;
  text: string;
}

export interface ScoringRecordHolder {
  athleteId: number | null;
  athleteName: string | null;
  teamKey: string;
  teamName: string;
  value: number;
  valueDisplay: string;
  seasonNumber: number;
  competition: string;
  leagueName: string | null;
  stageNumber: number | null;
  roundNumber: number | null;
  groupNumber: number | null;
}

export interface ScoringRecord {
  recordKey: string;
  label: string;
  category: string;
  scope: string;
  value: number;
  valueDisplay: string;
  isVacant: boolean;
  holders: ScoringRecordHolder[];
  /** MSS-140 additive: stable scope identity (league scope or event scope). */
  scopeKey?: string | null;
  /** MSS-140 additive: stable metric identity (round | stage | season | total | team_round). */
  metric?: string | null;
}

export interface Records {
  saveId: string;
  records: CareerRecord[];
  recentHistory: RecordHistoryItem[];
  scoringRecords?: ScoringRecord[];
}

export interface HallOfFameLeader {
  rank: number;
  athleteId: number;
  athleteName: string;
  sportingColor: number;
  sportingColorName: string;
  feederTitles: number;
  superleagueTitles: number;
  totalTitles: number;
  stageWins: number;
  roundWins: number;
  superleagueAppearances: number;
  totalAppearances: number;
  longestSuperleagueTenure: number;
  promotions: number;
  relegations: number;
  currentEffectiveBonusThousandths: number;
  longestTitleStreak: number;
  longestStageWinStreak: number;
  careerPoints: number;
  superleaguePoints: number;
  feeder1Points: number;
  feeder2Points: number;
  feeder3Points: number;
  colorCupIndividualPoints: number;
  colorCupTeamPoints: number;
  typeCupTeamPoints: number;
  majorWins: number;
  scoredEvents: number;
}

export interface HallOfFame {
  saveId: string;
  take: number;
  totalAthletes: number;
  leaders: HallOfFameLeader[];
  fromSeason: number | null;
  toSeason: number | null;
  minSeason: number;
  maxSeason: number;
  weightsVersion: string;
}

export async function fetchHonours(
  saveId: string,
  signal?: AbortSignal,
): Promise<Honours> {
  return fetchJson<Honours>(`/api/saves/${saveId}/honours`, { signal });
}

export async function fetchRecords(
  saveId: string,
  signal?: AbortSignal,
  section?: 'scoring' | 'history',
): Promise<Records> {
  const query = section ? `?section=${section}` : '';
  return fetchJson<Records>(`/api/saves/${saveId}/records${query}`, { signal });
}

export function fetchRecordSummary(saveId: string, signal?: AbortSignal): Promise<Records> {
  return fetchJson<Records>(`/api/saves/${saveId}/records?summaryOnly=true`, { signal });
}

export async function fetchHallOfFame(
  saveId: string,
  take = 20,
  signal?: AbortSignal,
  fromSeason?: number | null,
  toSeason?: number | null,
): Promise<HallOfFame> {
  const params = new URLSearchParams();
  params.set('take', String(take));
  if (fromSeason !== undefined && fromSeason !== null) {
    params.set('fromSeason', String(fromSeason));
  }
  if (toSeason !== undefined && toSeason !== null) {
    params.set('toSeason', String(toSeason));
  }
  return fetchJson<HallOfFame>(
    `/api/saves/${saveId}/hall-of-fame?${params.toString()}`,
    { signal },
  );
}

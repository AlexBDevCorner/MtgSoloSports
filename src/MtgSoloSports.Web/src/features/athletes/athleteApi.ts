import { fetchJson } from '../../shared/api/http';

export interface AthleteCard {
  name: string;
  sportingColor: number;
  sportingColorName: string;
  creatureTypes: string[];
  frontColors: string;
  manaCost: string;
  typeLine: string;
  imageUrl: string | null;
  setCode: string | null;
  isArtifact: boolean;
  hasDevoid: boolean;
  hasHybridMana: boolean;
  typeCupNationality?: string | null;
  /** MSS-138 additive: stable Color Cup team key for the sporting color; absent on older payloads. */
  sportingColorTeamKey?: string | null;
}

export interface AthleteCareer {
  seasonsActive: number;
  isActive: boolean;
  currentLeagueId: number | null;
  currentLeagueName: string | null;
  currentLeagueKind: number | null;
  /** MSS-138 additive: stable league key for the current league; absent on older payloads. */
  currentLeagueKey?: string | null;
  roundWins: number;
  stageWins: number;
  stageSeconds: number;
  stageThirds: number;
  stagePodiums: number;
  bestSeasonFinish: number | null;
  bestSeasonNumber: number | null;
  lifetimeEarnedBonusThousandths: number;
  currentEffectiveBonusThousandths: number;
  lastSeasonNumber: number;
  lastStageNumber: number;
}

export interface AthleteSeason {
  seasonNumber: number;
  seasonId: number;
  wasActive: boolean;
  leagueId: number | null;
  leagueName: string | null;
  leagueKind: number | null;
  /** Tier identity ("Superleague", "Feeder1", ...); null for pool seasons. */
  leagueLevel?: string | null;
  /** Persisted feeder division (0 legacy v1); null for pool seasons. */
  feederDivision?: number | null;
  /** MSS-138 additive: stable league key for the season league; absent on older payloads. */
  leagueKey?: string | null;
  roundWins: number;
  stageWins: number;
  stageSeconds: number;
  stageThirds: number;
  seasonRank: number | null;
  isChampion: boolean;
  earnedBonusThousandths: number;
  totalChampionshipPointsThousandths: number;
  totalStageScoreThousandths: number;
  totalBaseScoreThousandths: number;
}

export interface AthleteHonour {
  seasonNumber: number;
  leagueName: string;
  honourKind: string;
  /** MSS-138 additive: stable league key for league honours; null for Cup honours. */
  leagueKey?: string | null;
  /** MSS-138 additive: route-ready Cup ("color" | "type" | "chaos") for Cup honours. */
  cup?: string | null;
}

export interface AthleteMovement {
  fromSeasonNumber: number;
  toSeasonNumber: number;
  fromLeagueName: string;
  toLeagueName: string;
  kind: string;
  fromSeasonRank: number;
  /** Adjacent-tier source/destination; null for the common pool. */
  fromLeagueLevel?: string | null;
  toLeagueLevel?: string | null;
  /** MSS-138 additive: stable league keys; null for the common pool. */
  fromLeagueKey?: string | null;
  toLeagueKey?: string | null;
}

export interface AthleteCupSelection {
  cupKind: string;
  sourceSeasonNumber: number;
  team: string;
  selectionRank: number;
  /** MSS-138 additive: route-ready Cup ("color" | "type"); absent on older payloads. */
  cup?: string | null;
  /** MSS-138 additive: stable team key (lower-case color or creature type as stored). */
  teamKey?: string | null;
}

export interface AthleteCupHistory {
  sourceSeasonNumber: number;
  cup: string;
  event: string;
  eventName: string;
  teamKey: string;
  teamName: string;
  place: number;
  medal: string;
  scoreThousandths: number;
  groupRank: number | null;
  groupNumber: number | null;
  /** Type Cup tournament stage (MSS-063 additive); null for Color Cup entries. */
  tournamentPhase?: number | null;
  qualificationGroup?: number | null;
  tournamentStage?: string | null;
}

export interface AthleteChaosStage {
  stageIndex: number;
  groupCount: number;
  groupNumber: number;
  isFinal: boolean;
  isComplete: boolean;
  isOfficial: boolean;
  groupRank: number | null;
  groupScoreThousandths: number | null;
  isAdvanced: boolean | null;
}

export interface AthleteChaosHistory {
  sourceSeasonNumber: number;
  isPoolInvite: boolean;
  sourceLabel: string;
  sourceLeagueId: number | null;
  sourceLeagueKind: number;
  sourceFeederDivision: number;
  stagesEntered: number;
  isFinalist: boolean;
  isEliminated: boolean;
  eliminatedStageIndex: number | null;
  exitStage: string | null;
  finalPlace: number | null;
  medal: string;
  isComplete: boolean;
  stages: AthleteChaosStage[];
}

export interface AthleteProfile {
  saveId: string;
  athleteId: number;
  card: AthleteCard;
  career: AthleteCareer;
  seasons: AthleteSeason[];
  honours: AthleteHonour[];
  movements: AthleteMovement[];
  cupSelections: AthleteCupSelection[];
  cupHistory: AthleteCupHistory[];
  /** MSS-113 additive: one entry per participated Chaos edition, newest first. Absent on older payloads. */
  chaosHistory?: AthleteChaosHistory[];
}

export interface AthleteRecordHolding {
  recordKey: string;
  label: string;
  value: number;
  valueDisplay: string;
  isBonus: boolean;
}

export interface AthleteRecordHoldings {
  saveId: string;
  athleteId: number;
  holdings: AthleteRecordHolding[];
}
export interface AthleteHeadToHeadAthlete {
  athleteId: number;
  name: string;
}

export interface AthleteHeadToHeadTotals {
  meetings: number;
  athleteFinishedAhead: number;
  opponentFinishedAhead: number;
}

export interface AthleteHeadToHeadStageMeeting {
  seasonNumber: number;
  leagueId: number;
  leagueName: string;
  stageNumber: number;
  athleteRank: number;
  opponentRank: number;
}

export interface AthleteHeadToHead {
  saveId: string;
  athleteId: number;
  opponentId: number;
  athlete: AthleteHeadToHeadAthlete;
  opponent: AthleteHeadToHeadAthlete;
  stage: AthleteHeadToHeadTotals;
  season: AthleteHeadToHeadTotals;
  latestStageMeetings: AthleteHeadToHeadStageMeeting[];
}

export interface AthleteHeadToHeadOpponent {
  athleteId: number;
  name: string;
  sportingColorName: string;
  isActive: boolean;
  currentLeagueName: string | null;
}

export interface AthleteHeadToHeadOpponents {
  saveId: string;
  athleteId: number;
  athlete: AthleteHeadToHeadAthlete;
  results: AthleteHeadToHeadOpponent[];
}

export interface CurrentStandingRow {
  athleteId: number;
  name: string;
  seasonRank: number;
  positionChange: number | null;
  totalChampionshipPointsThousandths: number;
  totalStageScoreThousandths: number;
  totalBaseScoreThousandths: number;
  stageWins: number;
  roundWins: number;
  isChampion: boolean;
  sportingColor: number;
  sportingColorName: string;
  imageUrl: string | null;
}

export interface CurrentStandings {
  saveId: string;
  seasonNumber: number;
  leagueId: number;
  leagueName: string;
  completedStages: number;
  globalStage: number;
  isSeasonComplete: boolean;
  isFinal: boolean;
  seasonChecksum: string;
  standings: CurrentStandingRow[];
}

export async function fetchAthleteProfile(
  saveId: string,
  athleteId: number,
  signal?: AbortSignal,
): Promise<AthleteProfile> {
  return fetchJson<AthleteProfile>(`/api/saves/${saveId}/athletes/${athleteId}`, {
    signal,
  });
}

export async function fetchAthleteRecordHoldings(
  saveId: string,
  athleteId: number,
  signal?: AbortSignal,
): Promise<AthleteRecordHoldings> {
  return fetchJson<AthleteRecordHoldings>(
    `/api/saves/${saveId}/athletes/${athleteId}/record-holdings`,
    { signal },
  );
}

export async function fetchAthleteHeadToHead(
  saveId: string,
  athleteId: number,
  opponentId: number,
  signal?: AbortSignal,
): Promise<AthleteHeadToHead> {
  return fetchJson<AthleteHeadToHead>(
    `/api/saves/${saveId}/athletes/${athleteId}/head-to-head/${opponentId}`,
    { signal },
  );
}

export async function fetchAthleteHeadToHeadOpponents(
  saveId: string,
  athleteId: number,
  query: string,
  signal?: AbortSignal,
): Promise<AthleteHeadToHeadOpponents> {
  const params = new URLSearchParams();
  const trimmed = query.trim();
  if (trimmed) {
    params.set('q', trimmed);
  }
  params.set('take', '10');
  return fetchJson<AthleteHeadToHeadOpponents>(
    `/api/saves/${saveId}/athletes/${athleteId}/head-to-head/opponents?${params.toString()}`,
    { signal },
  );
}

export async function fetchCurrentStandings(
  saveId: string,
  leagueId: number,
  signal?: AbortSignal,
): Promise<CurrentStandings> {
  return fetchJson<CurrentStandings>(
    `/api/saves/${saveId}/leagues/${leagueId}/standings/current`,
    { signal },
  );
}

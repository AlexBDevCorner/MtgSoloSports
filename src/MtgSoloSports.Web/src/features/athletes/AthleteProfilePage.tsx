import { useState } from 'react';
import { Card } from '../../shared/ui/Card';
import { Loading, Notice } from '../../shared/ui/Notice';
import { apiErrorMessage } from '../../shared/api/http';
import { leagueLevelLabel, movementKindLabel } from '../../shared/leagueTiers';
import { athleteReportUrl, downloadReport } from '../reports/reportApi';
import {
  careerRecordLabel,
  cupHistoryEventLabel,
  cupLabel,
  honourKindLabel,
  storyEventLabel,
} from '../../shared/displayLabels';
import { Link } from '../routing/router';
import {
  athleteComparePath,
  chaosLivePath,
  cupEditionPath,
  dashboardPath,
  livePath,
  savesPath,
  standingsLeaguePath,
  type CupKind,
} from '../routing/routes';
import { medalBadge } from '../cups/cupFormat';
import { TeamBadge } from '../cups/TeamBadge';
import { LeagueLink } from '../leagues/LeagueLink';
import { summarizeCareer } from './athleteCareerSummary';
import type { AthleteChaosHistory } from './athleteApi';
import type { AthleteProfileState } from './useAthleteProfile';
import { formatPoints } from '../../shared/format';

/** Attained-stage wording for one Chaos edition (display only, no sporting math). */
export function chaosAttainedLabel(edition: AthleteChaosHistory): string {
  if (edition.isFinalist) {
    return edition.finalPlace !== null && edition.finalPlace !== undefined
      ? `Finalist · P${edition.finalPlace}`
      : 'Finalist';
  }
  if (edition.isEliminated && edition.eliminatedStageIndex !== null && edition.eliminatedStageIndex !== undefined) {
    return `Eliminated · Stage ${edition.eliminatedStageIndex + 1}`;
  }
  if (!edition.isComplete) {
    return 'In progress';
  }
  return 'Participated';
}

/** Stage-cell wording for one Chaos trajectory row (display only). */
export function chaosStageCell(stageIndex: number, isFinal: boolean): string {
  return isFinal ? 'Final' : `Stage ${stageIndex + 1}`;
}

/** Adjacent-tier prefix for a movement endpoint ("[Feeder 1]", or nothing for the pool). */
function movementTierPrefix(level: string | null | undefined): string {
  if (!level) {
    return '';
  }
  return `[${leagueLevelLabel(level, null, null)}] `;
}

/** Display-only projection of a fixed-point bonus (no sporting math). */
function formatBonus(thousandths: number): string {
  const sign = thousandths >= 0 ? '+' : '';
  return `${sign}${(thousandths / 1000).toFixed(3)}%`;
}

/** Non-empty trimmed text, or null when there is no reliable identity to link. */
function nonEmpty(value: string | null | undefined): string | null {
  if (typeof value !== 'string') {
    return null;
  }
  const trimmed = value.trim();
  return trimmed.length > 0 ? trimmed : null;
}

/** Route-ready Cup for selections ("color" | "type"); null renders plain text. */
function selectionCupKind(cup: string | null | undefined): CupKind | null {
  if (cup === 'color' || cup === 'type') {
    return cup;
  }
  return null;
}

/** Route-ready Cup for honours ("color" | "type" | "chaos"); null renders plain text. */
function honourCupKind(cup: string | null | undefined): CupKind | null {
  if (cup === 'color' || cup === 'type' || cup === 'chaos') {
    return cup;
  }
  return null;
}

/** Route-ready Cup for Cup history rows ("Color" | "Type"); null renders plain text. */
function cupHistoryRouteKind(cup: string | null | undefined): Exclude<CupKind, 'chaos'> | null {
  if (cup === 'Color') {
    return 'color';
  }
  if (cup === 'Type') {
    return 'type';
  }
  return null;
}

export function AthleteProfilePage({
  saveId,
  athleteId,
  rawAthleteId,
  state,
}: {
  saveId: string;
  athleteId: number | null;
  rawAthleteId?: string;
  state: AthleteProfileState;
}) {
  const [downloading, setDownloading] = useState<'json' | 'md' | null>(null);
  const [downloadError, setDownloadError] = useState<string | null>(null);

  if (athleteId === null) {
    return (
      <Notice tone="error" title="Invalid athlete link">
        <p>
          {rawAthleteId ? `“${rawAthleteId}” is not a valid athlete id. ` : ''}Athlete ids are
          positive integers. Open a card row to find a valid career profile.
        </p>
        <p className="live-buttons">
          <Link to={dashboardPath(saveId)} className="ghost-button">
            Back to dashboard
          </Link>{' '}
          <Link to={livePath(saveId)} className="ghost-button">
            Back to live
          </Link>
        </p>
      </Notice>
    );
  }

  if (state.loading && !state.profile) {
    return <Loading label="Loading athlete profile…" />;
  }

  if (state.notFound || (state.error && !state.profile)) {
    return (
      <Notice tone="error" title="Athlete unavailable">
        <p>{state.error ?? 'That athlete no longer exists.'}</p>
        <p className="live-buttons">
          <Link to={livePath(saveId)} className="ghost-button">
            Back to live
          </Link>{' '}
          <Link to={dashboardPath(saveId)} className="ghost-button">
            Back to dashboard
          </Link>{' '}
          <Link to={savesPath()} className="ghost-button">
            Back to saves
          </Link>
        </p>
      </Notice>
    );
  }

  const profile = state.profile;
  if (!profile) {
    return <Loading label="Loading athlete profile…" />;
  }

  async function handleDownload(format: 'json' | 'md'): Promise<void> {
    if (downloading !== null || athleteId === null) {
      return;
    }
    setDownloading(format);
    setDownloadError(null);
    try {
      await downloadReport(
        athleteReportUrl(saveId, athleteId, format),
        `athlete-${athleteId}-report.${format}`,
      );
    } catch (failure) {
      setDownloadError(apiErrorMessage(failure));
    } finally {
      setDownloading(null);
    }
  }

  const { card, career, seasons, honours, movements, cupSelections } = profile;
  const cupHistory = profile.cupHistory ?? [];
  const chaosHistory = profile.chaosHistory ?? [];
  // At-a-glance career totals derived from the same persisted payload the
  // detailed panes render (one season summary = one season; one selection
  // = one cap; one history row = one medal chance). No resimulation.
  const summary = summarizeCareer(seasons, cupSelections, cupHistory);
  const statusLabel = career.isActive
    ? `Active · ${career.currentLeagueName ?? 'League'}`
    : 'Common pool';
  const statusText = career.isActive ? 'Active' : 'Common pool';
  const currentLeagueText = career.isActive ? (career.currentLeagueName ?? 'League') : '—';
  const creatureText = card.creatureTypes.join(' ') || '—';
  const nationalityText = card.typeCupNationality ?? 'Uncapped';
  // MSS-138 link identities from backend fields only; absent stays plain text.
  const colorTeamKey = nonEmpty(card.sportingColorTeamKey);
  const nationality = nonEmpty(card.typeCupNationality);
  const currentLeagueKey = career.isActive ? nonEmpty(career.currentLeagueKey) : null;
  const currentLeagueName = career.isActive ? nonEmpty(career.currentLeagueName) : null;
  const bonusNote =
    career.currentEffectiveBonusThousandths === 0
      ? 'No active bonus'
      : `Updated through Season ${career.lastSeasonNumber} · Stage ${career.lastStageNumber}`;

  return (
    <div className="dashboard">
      <div className="athlete-top">
      <Card
        eyebrow="Athlete profile"
        title={card.name}
        className="athlete-header"
        action={
          <span className="live-buttons">
            <Link to={athleteComparePath(saveId, athleteId)} className="ghost-button">
              Compare
            </Link>{' '}
            <Link to={livePath(saveId)} className="ghost-button">
              Back to live
            </Link>{' '}
            <Link to={dashboardPath(saveId)} className="ghost-button">
              Dashboard
            </Link>{' '}
            <button
              type="button"
              className="ghost-button"
              disabled={downloading !== null}
              onClick={() => void handleDownload('md')}
            >
              {downloading === 'md' ? 'Preparing…' : 'Report .md'}
            </button>{' '}
            <button
              type="button"
              className="ghost-button"
              disabled={downloading !== null}
              onClick={() => void handleDownload('json')}
            >
              {downloading === 'json' ? 'Preparing…' : 'Report .json'}
            </button>
          </span>
        }
        info={
          <p>
            Card artwork is referenced by URL from the save snapshot and never downloaded by the
            simulation. When artwork is unavailable the initials fallback keeps the layout stable.
          </p>
        }
      >
        <div className="athlete-hero">
          {card.imageUrl ? (
            <img className="card-art-large" src={card.imageUrl} alt="" loading="lazy" />
          ) : (
            <span className="card-art-large card-art-fallback" aria-hidden="true">
              {card.name.slice(0, 2).toUpperCase()}
            </span>
          )}
          <div className="athlete-summary">
            <dl className="athlete-identity">
              <div className="athlete-identity-item athlete-identity-item--color">
                <dt>Color</dt>
                <dd>
                  {colorTeamKey ? (
                    <TeamBadge
                      saveId={saveId}
                      cup="color"
                      teamKey={colorTeamKey}
                      teamName={card.sportingColorName}
                    />
                  ) : (
                    card.sportingColorName
                  )}
                </dd>
              </div>
              <div className="athlete-identity-item">
                <dt>Type</dt>
                <dd>{creatureText}</dd>
              </div>
              <div className="athlete-identity-item">
                <dt>Type Cup nationality</dt>
                <dd>
                  {nationality ? (
                    <TeamBadge saveId={saveId} cup="type" teamKey={nationality} teamName={nationality} />
                  ) : (
                    nationalityText
                  )}
                </dd>
              </div>
              <div className="athlete-identity-item">
                <dt>Current league</dt>
                <dd>
                  {currentLeagueKey && currentLeagueName ? (
                    <LeagueLink
                      saveId={saveId}
                      leagueKey={currentLeagueKey}
                      title={`Open the ${currentLeagueName} league profile`}
                    >
                      {currentLeagueName}
                    </LeagueLink>
                  ) : (
                    currentLeagueText
                  )}
                </dd>
              </div>
              <div className="athlete-identity-item">
                <dt>Status</dt>
                <dd>{statusText}</dd>
              </div>
            </dl>
            <div className="athlete-metrics">
              <section className="athlete-metric-group" aria-label="Seasons by tier">
                <h3 className="athlete-metric-heading">Seasons</h3>
                <ul className="athlete-metric-cells">
                  <li>
                    <span className="metric-label">Superleague</span>
                    <span className="metric-value">{summary.seasons.superleague}</span>
                  </li>
                  <li>
                    <span className="metric-label">Feeder 1</span>
                    <span className="metric-value">{summary.seasons.feeder1}</span>
                  </li>
                  <li>
                    <span className="metric-label">Feeder 2</span>
                    <span className="metric-value">{summary.seasons.feeder2}</span>
                  </li>
                  <li>
                    <span className="metric-label">Feeder 3</span>
                    <span className="metric-value">{summary.seasons.feeder3}</span>
                  </li>
                  <li>
                    <span className="metric-label">Pool</span>
                    <span className="metric-value">{summary.seasons.pool}</span>
                  </li>
                </ul>
              </section>
              <section className="athlete-metric-group" aria-label="Titles by tier">
                <h3 className="athlete-metric-heading">Titles</h3>
                <ul className="athlete-metric-cells">
                  <li>
                    <span className="metric-label">Superleague</span>
                    <span className="metric-value">{summary.titles.superleague}</span>
                  </li>
                  <li>
                    <span className="metric-label">Feeder 1</span>
                    <span className="metric-value">{summary.titles.feeder1}</span>
                  </li>
                  <li>
                    <span className="metric-label">Feeder 2</span>
                    <span className="metric-value">{summary.titles.feeder2}</span>
                  </li>
                  <li>
                    <span className="metric-label">Feeder 3</span>
                    <span className="metric-value">{summary.titles.feeder3}</span>
                  </li>
                </ul>
              </section>
              <section className="athlete-metric-group" aria-label="Cup caps and medals">
                <h3 className="athlete-metric-heading">Cups</h3>
                <ul className="athlete-metric-cells">
                  <li>
                    <span className="metric-label">Color caps</span>
                    <span className="metric-value">{summary.caps.color}</span>
                  </li>
                  <li>
                    <span className="metric-label">Type caps</span>
                    <span className="metric-value">{summary.caps.type}</span>
                  </li>
                  <li>
                    <span className="metric-label">Gold</span>
                    <span className="metric-value">{summary.medals.gold}</span>
                  </li>
                  <li>
                    <span className="metric-label">Silver</span>
                    <span className="metric-value">{summary.medals.silver}</span>
                  </li>
                  <li>
                    <span className="metric-label">Bronze</span>
                    <span className="metric-value">{summary.medals.bronze}</span>
                  </li>
                </ul>
              </section>
              <section className="athlete-metric-group" aria-label="Current active bonus">
                <h3 className="athlete-metric-heading">Active bonus</h3>
                <p className="athlete-bonus-value">{formatBonus(career.currentEffectiveBonusThousandths)}</p>
                <p className="athlete-bonus-note">{bonusNote}</p>
              </section>
            </div>
          </div>
        </div>
        {state.error ? (
          <Notice tone="warn" title="Showing last loaded state">
            <p>{state.error}</p>
          </Notice>
        ) : null}
        {downloadError ? (
          <Notice tone="error" title="Report download failed">
            <p>{downloadError}</p>
          </Notice>
        ) : null}
      </Card>

        <Card
          eyebrow="History"
          title={`Season-by-season — ${seasons.length} season(s)`}
          className="span-wide athlete-history"
          info={
            <p>
              Season summaries are transactional projections rebuilt from authoritative stage and
              season standings; round-by-round replay stays in Live rounds.
            </p>
          }
        >
          <div className="table-wrap">
            <table className="data-table">
              <thead>
                <tr>
                    <th scope="col" className="numeric">Season</th>
                    <th scope="col">Status</th>
                    <th scope="col" className="numeric">Finish</th>
                    <th scope="col" className="numeric">Round W</th>
                    <th scope="col" className="numeric">Stage W</th>
                    <th scope="col" className="numeric">2nd/3rd</th>
                    <th scope="col" className="numeric">Earned</th>
                    <th scope="col" className="numeric">Champ pts</th>
                </tr>
              </thead>
              <tbody>
                {seasons.map((season) => {
                  const seasonLeagueKey = season.wasActive ? nonEmpty(season.leagueKey) : null;
                  const seasonLeagueName = season.wasActive ? nonEmpty(season.leagueName) : null;
                  const hasStandingsLink =
                    season.wasActive && typeof season.leagueId === 'number';
                  return (
                    <tr key={season.seasonNumber}>
                      <td className="numeric">{season.seasonNumber}</td>
                      <td>
                        {season.wasActive ? (
                          <>
                            {seasonLeagueKey && seasonLeagueName ? (
                              <LeagueLink
                                saveId={saveId}
                                leagueKey={seasonLeagueKey}
                                title={`Open the ${seasonLeagueName} league profile`}
                              >
                                {seasonLeagueName}
                              </LeagueLink>
                            ) : (
                              (season.leagueName ?? 'Active')
                            )}
                            {season.leagueLevel != null || season.feederDivision != null ? (
                              <span className="card-sub">
                                {' '}
                                · {leagueLevelLabel(season.leagueLevel ?? null, season.feederDivision ?? null, null)}
                              </span>
                            ) : null}
                            {hasStandingsLink ? (
                              <span className="card-sub">
                                {' · '}
                                <Link
                                  to={standingsLeaguePath(saveId, season.leagueId as number, {
                                    season: season.seasonNumber,
                                  })}
                                  title={`Open Season ${season.seasonNumber} standings`}
                                >
                                  Table
                                </Link>
                              </span>
                            ) : null}
                          </>
                        ) : (
                          'Pool'
                        )}
                      </td>
                    <td className="numeric">
                      {season.seasonRank !== null ? `P${season.seasonRank}` : '—'}
                      {season.isChampion ? ' · Champion' : ''}
                    </td>
                    <td className="numeric">{season.roundWins}</td>
                    <td className="numeric">{season.stageWins}</td>
                    <td className="numeric">
                      {season.stageSeconds}/{season.stageThirds}
                    </td>
                    <td className="numeric">{formatBonus(season.earnedBonusThousandths)}</td>
                    <td className="numeric">
                      {formatPoints(season.totalChampionshipPointsThousandths)}
                    </td>
                  </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </Card>
      </div>

      <div className="page-grid page-grid--panels">
        <Card eyebrow="Career" title={`${career.seasonsActive} season(s) active`}>
          <dl className="stats">
            <div>
              <dt>Status</dt>
              <dd>{statusLabel}</dd>
            </div>
            <div>
              <dt>Round wins</dt>
              <dd>{career.roundWins}</dd>
            </div>
            <div>
              <dt>Stage wins</dt>
              <dd>{career.stageWins}</dd>
            </div>
            <div>
              <dt>Stage podiums</dt>
              <dd>
                {career.stagePodiums} ({career.stageWins}W · {career.stageSeconds}2nd ·{' '}
                {career.stageThirds}3rd)
              </dd>
            </div>
            <div>
              <dt>Best finish</dt>
              <dd>
                {career.bestSeasonFinish !== null && career.bestSeasonNumber !== null
                  ? `P${career.bestSeasonFinish} (Season ${career.bestSeasonNumber})`
                  : '—'}
              </dd>
            </div>
          </dl>
        </Card>

        <Card
          eyebrow="Bonus"
          title="Effective vs lifetime"
          info={
            <p>
              Effective bonus activates from the next stage; Stage 32 bonus enters the next season
              at 80% weight. Lifetime earned never decays.
            </p>
          }
        >
          <dl className="stats">
            <div>
              <dt>Current effective</dt>
              <dd>{formatBonus(career.currentEffectiveBonusThousandths)}</dd>
            </div>
            <div>
              <dt>Lifetime earned</dt>
              <dd>{formatBonus(career.lifetimeEarnedBonusThousandths)}</dd>
            </div>
            <div>
              <dt>Updated through</dt>
              <dd>
                Season {career.lastSeasonNumber} · Stage {career.lastStageNumber}
              </dd>
            </div>
          </dl>
        </Card>

        <Card
          eyebrow="Identity"
          title="Sporting metadata"
          info={
            <p>
              Once an athlete appears in a Type Cup for a type, that nationality is permanent and
              the athlete can never represent another type.
            </p>
          }
        >
          <dl className="stats">
            <div>
              <dt>Sporting color</dt>
              <dd>
                {colorTeamKey ? (
                  <TeamBadge
                    saveId={saveId}
                    cup="color"
                    teamKey={colorTeamKey}
                    teamName={card.sportingColorName}
                  />
                ) : (
                  card.sportingColorName
                )}
              </dd>
            </div>
            <div>
              <dt>Athlete id</dt>
              <dd>{profile.athleteId}</dd>
            </div>
            <div>
              <dt>Front colors</dt>
              <dd>{card.frontColors || '—'}</dd>
            </div>
            <div>
              <dt>Type Cup nationality</dt>
              <dd>
                {nationality ? (
                  <TeamBadge saveId={saveId} cup="type" teamKey={nationality} teamName={nationality} />
                ) : (
                  (card.typeCupNationality ?? 'Uncapped')
                )}
              </dd>
            </div>
            <div>
              <dt>Creature types</dt>
              <dd>{card.creatureTypes.join(', ') || '—'}</dd>
            </div>
          </dl>
        </Card>

        <Card eyebrow="Honours" title={`Career honours — ${honours.length}`}>
          {honours.length === 0 ? (
            <p className="muted">
              No official honours yet. Feeder and Superleague podiums (1st/2nd/3rd) plus Color Cup
              and Type Cup podiums persist here.
            </p>
          ) : (
            <div className="table-wrap">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col" className="numeric">Season</th>
                    <th scope="col">League</th>
                    <th scope="col">Honour</th>
                  </tr>
                </thead>
                <tbody>
                  {honours.map((honour, index) => {
                    const honourLeagueKey = nonEmpty(honour.leagueKey);
                    const honourCup = honourCupKind(honour.cup);
                    return (
                      <tr key={`${honour.seasonNumber}-${honour.leagueName}-${honour.honourKind}-${index}`}>
                        <td className="numeric">{honour.seasonNumber}</td>
                        <td>
                          {honourLeagueKey ? (
                            <LeagueLink
                              saveId={saveId}
                              leagueKey={honourLeagueKey}
                              title={`Open the ${honour.leagueName} league profile`}
                            >
                              {honour.leagueName}
                            </LeagueLink>
                          ) : honourCup ? (
                            <Link
                              to={cupEditionPath(saveId, honourCup, honour.seasonNumber)}
                              title={`Open the ${honour.leagueName} edition for Season ${honour.seasonNumber}`}
                            >
                              {honour.leagueName}
                            </Link>
                          ) : (
                            honour.leagueName
                          )}
                        </td>
                        <td>{honourKindLabel(honour.honourKind)}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        <Card eyebrow="Movements" title={`Promotion · relegation · pool — ${movements.length}`}>
          {movements.length === 0 ? (
            <p className="muted">
              No postseason movements yet. Superleague promotion, relegation, qualifier entries
              and pool returns appear here.
            </p>
          ) : (
            <div className="table-wrap">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col" className="numeric">Season</th>
                    <th scope="col">Movement</th>
                    <th scope="col">From → To</th>
                  </tr>
                </thead>
                <tbody>
                  {movements.map((movement, index) => {
                    const fromKey = nonEmpty(movement.fromLeagueKey);
                    const toKey = nonEmpty(movement.toLeagueKey);
                    return (
                      <tr key={`${movement.toSeasonNumber}-${movement.kind}-${index}`}>
                        <td className="numeric">
                          {movement.fromSeasonNumber} → {movement.toSeasonNumber}
                        </td>
                        <td>
                          <span className="badge badge-wait">{movementKindLabel(movement.kind)}</span>
                          {movement.fromSeasonRank > 0 ? (
                            <span className="card-sub"> · P{movement.fromSeasonRank}</span>
                          ) : null}
                        </td>
                        <td>
                          {movementTierPrefix(movement.fromLeagueLevel)}
                          {fromKey ? (
                            <LeagueLink
                              saveId={saveId}
                              leagueKey={fromKey}
                              title={`Open the ${movement.fromLeagueName} league profile`}
                            >
                              {movement.fromLeagueName}
                            </LeagueLink>
                          ) : (
                            movement.fromLeagueName
                          )}{' '}
                          → {movementTierPrefix(movement.toLeagueLevel)}
                          {toKey ? (
                            <LeagueLink
                              saveId={saveId}
                              leagueKey={toKey}
                              title={`Open the ${movement.toLeagueName} league profile`}
                            >
                              {movement.toLeagueName}
                            </LeagueLink>
                          ) : (
                            movement.toLeagueName
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        <Card
          eyebrow="Selections"
          title={`Cup selections — ${cupSelections.length}`}
          info={<p>Selection order is #1–#4 by rating within each color or creature-type team.</p>}
        >
          {cupSelections.length === 0 ? (
            <p className="muted">
              No Cup selections yet. Color Cup picks four athletes per sporting color; Type Cup
              allocation respects permanent nationality.
            </p>
          ) : (
            <div className="table-wrap">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col" className="numeric">Season</th>
                    <th scope="col">Cup</th>
                    <th scope="col">Team</th>
                    <th scope="col" className="numeric">Rank</th>
                  </tr>
                </thead>
                <tbody>
                  {cupSelections.map((selection, index) => {
                    const teamCup = selectionCupKind(selection.cup);
                    const teamKey = teamCup ? nonEmpty(selection.teamKey) : null;
                    return (
                      <tr key={`${selection.cupKind}-${selection.sourceSeasonNumber}-${selection.team}-${index}`}>
                        <td className="numeric">
                          {teamCup ? (
                            <Link
                              to={cupEditionPath(saveId, teamCup, selection.sourceSeasonNumber)}
                              title={`Open the Season ${selection.sourceSeasonNumber} ${cupLabel(selection.cupKind)} edition`}
                            >
                              {selection.sourceSeasonNumber}
                            </Link>
                          ) : (
                            selection.sourceSeasonNumber
                          )}
                        </td>
                        <td>{cupLabel(selection.cupKind)}</td>
                        <td>
                          {teamCup && teamKey ? (
                            <TeamBadge
                              saveId={saveId}
                              cup={teamCup}
                              teamKey={teamKey}
                              teamName={selection.team}
                            />
                          ) : (
                            selection.team
                          )}
                        </td>
                        <td className="numeric">#{selection.selectionRank}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        <Card
          eyebrow="Records"
          title={state.holdingsLoading ? 'Record context' : `Record context — ${state.recordHoldings.length} held`}
          info={<p>Computed from normalized projections without decompressing round payloads.</p>}
        >
          {state.holdingsLoading && state.recordHoldings.length === 0 ? (
            <p className="muted">Loading record holdings…</p>
          ) : state.recordHoldings.length === 0 ? (
            <p className="muted">
              Holds no outright career records right now. Ties share records; only an outright
              higher value replaces holders.
            </p>
          ) : (
            <div className="table-wrap">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col">Record</th>
                    <th scope="col" className="numeric">Value</th>
                  </tr>
                </thead>
                <tbody>
                  {state.recordHoldings.map((record) => (
                    <tr key={record.recordKey}>
                      <td>{careerRecordLabel(record.recordKey, record.label)}</td>
                      <td className="numeric">{record.valueDisplay}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {state.holdingsError ? (
            <p className="muted">Record holdings unavailable: {state.holdingsError}</p>
          ) : null}
        </Card>

        <Card
          eyebrow="Cups"
          title={`Cup history — ${cupHistory.length} appearance(s)`}
          className="span-wide"
          info={
            <p>
              Every completed Cup is its own row: season, event, team, place and result. Team rows
              show the team&apos;s final place; the leg detail is the athlete&apos;s own group
              contribution. Type Cup rows name their persisted stage: Final participation is the
              official result, qualification-only rows keep the appearance without honours. Newest
              seasons first.
            </p>
          }
        >
          {cupHistory.length === 0 ? (
            <p className="muted">
              No Cup appearances yet. Completed Color Cup (individual and team) and Type Cup (team)
              results appear here automatically.
            </p>
          ) : (
            <div className="table-wrap">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col" className="numeric">Season</th>
                    <th scope="col">Cup / Event</th>
                    <th scope="col">Team</th>
                    <th scope="col" className="numeric">Place</th>
                    <th scope="col">Result</th>
                  </tr>
                </thead>
                <tbody>
                  {cupHistory.map((entry, index) => {
                    const historyCup = cupHistoryRouteKind(entry.cup);
                    const historyTeamKey = historyCup ? nonEmpty(entry.teamKey) : null;
                    return (
                      <tr
                        key={`${entry.sourceSeasonNumber}-${entry.cup}-${entry.event}-${entry.teamKey}-${index}`}
                      >
                        <td className="numeric">
                          {historyCup ? (
                            <Link
                              to={cupEditionPath(saveId, historyCup, entry.sourceSeasonNumber)}
                              title={`Open the Season ${entry.sourceSeasonNumber} ${entry.eventName} edition`}
                            >
                              {entry.sourceSeasonNumber}
                            </Link>
                          ) : (
                            entry.sourceSeasonNumber
                          )}
                        </td>
                        <td>
                          {entry.eventName}{' '}
                          <span className="badge badge-wait">{cupHistoryEventLabel(entry.event)}</span>
                          {entry.tournamentStage ? (
                            <span className="badge badge-wait" title="Persisted tournament stage">
                              {' '}
                              {entry.tournamentStage}
                            </span>
                          ) : null}
                        </td>
                        <td>
                          {historyCup && historyTeamKey ? (
                            <TeamBadge
                              saveId={saveId}
                              cup={historyCup}
                              teamKey={historyTeamKey}
                              teamName={entry.teamName}
                            />
                          ) : (
                            entry.teamName
                          )}
                        </td>
                      <td className="numeric">
                        P{entry.place}
                        {entry.event === 'Team' ? (
                          <span className="card-sub">
                            {' '}
                            · team
                            {entry.groupRank !== null && entry.groupRank !== undefined
                              ? ` · leg P${entry.groupRank}`
                              : ''}
                            {entry.tournamentStage === 'Final'
                              ? ' · Final'
                              : entry.tournamentStage
                                ? ' · qualification only'
                                : ''}
                          </span>
                        ) : (
                          <span className="card-sub"> · individual</span>
                        )}
                      </td>
                      <td>{medalBadge(entry.medal)}</td>
                    </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        <Card
          eyebrow="Chaos"
          title={`Chaos Cup — ${chaosHistory.length} edition(s)`}
          className="span-wide"
          info={
            <p>
              Each Chaos edition is its own 1024-athlete tournament: attained stage, Final place
              when applicable, medal and the complete group trajectory for persisted replay.
              Attribution is the frozen edition-time tier or Pool, so a former Pool champion keeps
              the historic title after promotion. Incomplete editions stay provisional with no
              fabricated ranks. Newest seasons first.
            </p>
          }
        >
          {chaosHistory.length === 0 ? (
            <p className="muted">
              No Chaos Cup appearances yet. Chaos runs after league play for eligible new seasons,
              including Pool invitations.
            </p>
          ) : (
            <div className="chaos-history">
              {chaosHistory.map((edition) => (
                <section
                  key={edition.sourceSeasonNumber}
                  aria-label={`Chaos Cup Season ${edition.sourceSeasonNumber}`}
                >
                  <h4 className="chaos-edition-heading">
                    <Link to={cupEditionPath(saveId, 'chaos', edition.sourceSeasonNumber)}>
                      Season {edition.sourceSeasonNumber}
                    </Link>{' '}
                    <span className="badge badge-wait">{edition.sourceLabel}</span>{' '}
                    <span className="badge badge-wait">{chaosAttainedLabel(edition)}</span>{' '}
                    {!edition.isComplete ? <span className="badge badge-wait">In progress</span> : null}{' '}
                    <span className="card-sub">
                      {edition.isPoolInvite ? 'Pool invite' : 'League athlete'} · {edition.stagesEntered}{' '}
                      stage(s)
                      {edition.finalPlace !== null && edition.finalPlace !== undefined
                        ? ` · Final P${edition.finalPlace}`
                        : ''}
                    </span>{' '}
                    <span>{medalBadge(edition.medal)}</span>
                  </h4>
                  <div className="table-wrap">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th scope="col">Stage</th>
                          <th scope="col" className="numeric">Group</th>
                          <th scope="col" className="numeric">Place</th>
                          <th scope="col">Status</th>
                          <th scope="col">Replay</th>
                        </tr>
                      </thead>
                      <tbody>
                        {edition.stages.map((stage) => (
                          <tr key={`${edition.sourceSeasonNumber}-${stage.stageIndex}`}>
                            <td>{chaosStageCell(stage.stageIndex, stage.isFinal)}</td>
                            <td className="numeric">
                              {stage.groupNumber} of {stage.groupCount}
                            </td>
                            <td className="numeric">
                              {stage.groupRank !== null && stage.groupRank !== undefined
                                ? `P${stage.groupRank}`
                                : '—'}
                              {stage.isAdvanced === true ? (
                                <span className="card-sub"> · advanced</span>
                              ) : null}
                              {stage.isAdvanced === false && !stage.isFinal ? (
                                <span className="card-sub"> · eliminated</span>
                              ) : null}
                            </td>
                            <td>
                              {stage.isComplete ? (
                                <span className="badge badge-ready">Official</span>
                              ) : (
                                <span className="badge badge-wait">Provisional</span>
                              )}
                            </td>
                            <td>
                              <Link
                                to={chaosLivePath(
                                  saveId,
                                  edition.sourceSeasonNumber,
                                  stage.stageIndex,
                                  stage.groupNumber,
                                )}
                              >
                                Group {stage.groupNumber}
                              </Link>
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </section>
              ))}
            </div>
          )}
        </Card>

        <Card eyebrow="Stories" title="Sporting stories">
          {state.storiesLoading && state.stories.length === 0 ? (
            <p className="muted">Loading stories…</p>
          ) : state.stories.length === 0 ? (
            <p className="muted">
              No stories yet for this athlete. First stage wins, titles, Superleague
              milestones and pool returns appear here.
            </p>
          ) : (
            <ul className="story-list">
              {state.stories.map((story) => (
                <li key={story.id}>
                  <span className="badge badge-ready">{storyEventLabel(story.eventType)}</span>{' '}
                  <span>{story.text}</span>
                </li>
              ))}
            </ul>
          )}
          {state.storiesError ? (
            <p className="muted">Stories unavailable: {state.storiesError}</p>
          ) : null}
        </Card>
      </div>
    </div>
  );
}

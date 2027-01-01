import { useEffect, useState } from 'react';
import { ApiError, apiErrorMessage, isAbort } from '../../shared/api/http';
import { Card } from '../../shared/ui/Card';
import { Loading, Notice } from '../../shared/ui/Notice';
import { AthleteLink, Link } from '../routing/router';
import { athleteComparePath, athletePath, dashboardPath, savesPath } from '../routing/routes';
import {
  fetchAthleteHeadToHeadOpponents,
  type AthleteHeadToHeadOpponent,
} from './athleteApi';
import { useAthleteHeadToHead } from './useAthleteHeadToHead';

function CompareLinks({
  saveId,
  athleteId,
  includeProfile,
}: {
  saveId: string;
  athleteId: number;
  includeProfile: boolean;
}) {
  return (
    <span className="live-buttons">
      {includeProfile ? (
        <Link to={athletePath(saveId, athleteId)} className="ghost-button">
          Back to profile
        </Link>
      ) : null}
      <Link to={athleteComparePath(saveId, athleteId)} className="ghost-button">
        Choose different opponent
      </Link>
      <Link to={dashboardPath(saveId)} className="ghost-button">
        Dashboard
      </Link>
    </span>
  );
}

function OpponentPicker({ saveId, athleteId }: { saveId: string; athleteId: number }) {
  const [name, setName] = useState<string | null>(null);
  const [loadingSubject, setLoadingSubject] = useState(true);
  const [subjectError, setSubjectError] = useState<string | null>(null);
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<AthleteHeadToHeadOpponent[]>([]);
  const [searching, setSearching] = useState(false);
  const [searchError, setSearchError] = useState<string | null>(null);
  const [searched, setSearched] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    let cancelled = false;
    setLoadingSubject(true);
    setSubjectError(null);

    fetchAthleteHeadToHeadOpponents(saveId, athleteId, '', signal)
      .then((response) => {
        if (cancelled || signal.aborted) {
          return;
        }
        setName(response.athlete.name);
        setLoadingSubject(false);
      })
      .catch((failure: unknown) => {
        if (cancelled || signal.aborted || isAbort(failure)) {
          return;
        }
        if (failure instanceof ApiError && failure.status === 404) {
          setSubjectError('That athlete no longer exists in this save.');
        } else {
          setSubjectError(apiErrorMessage(failure));
        }
        setLoadingSubject(false);
      });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [saveId, athleteId]);

  useEffect(() => {
    const trimmed = query.trim();
    if (!trimmed) {
      setResults([]);
      setSearching(false);
      setSearchError(null);
      setSearched(false);
      return;
    }

    const controller = new AbortController();
    const { signal } = controller;
    let cancelled = false;
    setResults([]);
    setSearching(true);
    setSearchError(null);
    setSearched(false);

    fetchAthleteHeadToHeadOpponents(saveId, athleteId, trimmed, signal)
      .then((response) => {
        if (cancelled || signal.aborted) {
          return;
        }
        setResults(response.results.filter((row) => row.athleteId !== athleteId));
        setSearched(true);
        setSearching(false);
      })
      .catch((failure: unknown) => {
        if (cancelled || signal.aborted || isAbort(failure)) {
          return;
        }
        if (failure instanceof ApiError && failure.status === 404) {
          setSearchError('That save no longer exists.');
        } else {
          setSearchError(apiErrorMessage(failure));
        }
        setSearched(true);
        setSearching(false);
      });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [saveId, athleteId, query]);

  if (loadingSubject) {
    return <Loading label="Loading athlete…" />;
  }

  if (subjectError) {
    return (
      <Notice tone="error" title="Athlete unavailable">
        <p>{subjectError}</p>
        <p className="live-buttons">
          <Link to={dashboardPath(saveId)} className="ghost-button">
            Back to dashboard
          </Link>
          <Link to={savesPath()} className="ghost-button">
            Back to saves
          </Link>
        </p>
      </Notice>
    );
  }

  return (
    <div className="dashboard">
      <Card eyebrow="Compare athletes" title="Choose an opponent" className="compare-card">
        <p>
          First athlete:{' '}
          <Link to={athletePath(saveId, athleteId)}>{name ?? `Athlete ${athleteId}`}</Link>. Search by
          name and select a second athlete to compare league finishes.
        </p>
        <label className="field">
          <span>Find an opponent by name</span>
          <input
            type="search"
            placeholder="Partial athlete name…"
            value={query}
            onChange={(event) => setQuery(event.target.value)}
          />
        </label>
        {searching ? <Loading label="Searching athletes…" /> : null}
        {searchError ? (
          <Notice tone="error" title="Search unavailable">
            <p>{searchError}</p>
          </Notice>
        ) : null}
        {!searching && !searchError && !searched ? (
          <p className="muted">Type part of an athlete&apos;s name to find an opponent.</p>
        ) : null}
        {!searching && !searchError && searched && results.length === 0 ? (
          <Notice tone="empty" title={`No other athletes match “${query.trim()}”`}>
            <p>Try a shorter name fragment. The first athlete is never offered as an opponent.</p>
          </Notice>
        ) : null}
        {results.length > 0 ? (
          <div
            className="table-wrap"
            role="region"
            aria-label="Matching athletes"
            tabIndex={0}
          >
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Athlete</th>
                  <th scope="col">Color</th>
                  <th scope="col">Current league</th>
                  <th scope="col">Compare</th>
                </tr>
              </thead>
              <tbody>
                {results.map((row) => (
                  <tr key={row.athleteId}>
                    <td>
                      <AthleteLink saveId={saveId} athleteId={row.athleteId} name={row.name} />
                    </td>
                    <td>{row.sportingColorName}</td>
                    <td>{row.isActive ? (row.currentLeagueName ?? 'League') : 'Common pool'}</td>
                    <td>
                      <Link
                        to={athleteComparePath(saveId, athleteId, row.athleteId)}
                        className="ghost-button"
                        ariaLabel={`Compare with ${row.name}`}
                      >
                        Compare
                      </Link>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : null}
      </Card>
    </div>
  );
}

function HeadToHeadView({
  saveId,
  athleteId,
  opponentId,
}: {
  saveId: string;
  athleteId: number;
  opponentId: number;
}) {
  const state = useAthleteHeadToHead(saveId, athleteId, opponentId);
  const actions = <CompareLinks saveId={saveId} athleteId={athleteId} includeProfile />;

  if (state.loading && !state.data) {
    return (
      <Card eyebrow="Compare athletes" title="Head to head" action={actions} className="compare-card">
        <Loading label="Loading head-to-head comparison…" />
      </Card>
    );
  }

  if (state.error || !state.data) {
    return (
      <Card eyebrow="Compare athletes" title="Head to head" action={actions} className="compare-card">
        <Notice tone="error" title={state.notFound ? 'Comparison unavailable' : 'Could not compare athletes'}>
          <p>{state.error ?? 'That comparison is not available.'}</p>
          <p className="live-buttons">
            <Link to={athletePath(saveId, athleteId)} className="ghost-button">
              Back to profile
            </Link>
            <Link to={athleteComparePath(saveId, athleteId)} className="ghost-button">
              Choose different opponent
            </Link>
            <Link to={savesPath()} className="ghost-button">
              Back to saves
            </Link>
          </p>
        </Notice>
      </Card>
    );
  }

  const data = state.data;
  const hasMeetings = data.stage.meetings > 0 || data.season.meetings > 0;

  return (
    <div className="dashboard">
      <Card eyebrow="Compare athletes" title="Head to head" action={actions} className="compare-card">
        <p className="compare-names">
          <AthleteLink saveId={saveId} athleteId={data.athlete.athleteId} name={data.athlete.name} />
          <span aria-hidden="true">vs</span>
          <AthleteLink saveId={saveId} athleteId={data.opponent.athleteId} name={data.opponent.name} />
        </p>
        {!hasMeetings ? (
          <Notice tone="empty" title="No league meetings yet">
            <p>
              These athletes have never shared a league stage or completed league season. Athletes of
              different colors can only meet in the Superleague.
            </p>
            <p>No stage meetings to show.</p>
          </Notice>
        ) : (
          <>
            <div
              className="table-wrap"
              role="region"
              aria-label="League meeting totals"
              tabIndex={0}
            >
              <table className="data-table compare-table">
                <thead>
                  <tr>
                    <th scope="col">League meetings</th>
                    <th scope="col" className="numeric">
                      Stages
                    </th>
                    <th scope="col" className="numeric">
                      Seasons
                    </th>
                  </tr>
                </thead>
                <tbody>
                  <tr>
                    <th scope="row">Meetings</th>
                    <td className="numeric">{data.stage.meetings}</td>
                    <td className="numeric">{data.season.meetings}</td>
                  </tr>
                  <tr>
                    <th scope="row" className="compare-meeting-label">
                      {data.athlete.name} finished ahead
                    </th>
                    <td className="numeric">{data.stage.athleteFinishedAhead}</td>
                    <td className="numeric">{data.season.athleteFinishedAhead}</td>
                  </tr>
                  <tr>
                    <th scope="row" className="compare-meeting-label">
                      {data.opponent.name} finished ahead
                    </th>
                    <td className="numeric">{data.stage.opponentFinishedAhead}</td>
                    <td className="numeric">{data.season.opponentFinishedAhead}</td>
                  </tr>
                </tbody>
              </table>
            </div>
            <h3 className="section-title">Latest stage meetings</h3>
            {data.latestStageMeetings.length === 0 ? (
              <p className="muted">No stage meetings to show.</p>
            ) : (
              <div
                className="table-wrap"
                role="region"
                aria-label="Latest stage meetings"
                tabIndex={0}
              >
                <table className="data-table">
                  <thead>
                    <tr>
                      <th scope="col" className="numeric">
                        Season
                      </th>
                      <th scope="col">League</th>
                      <th scope="col" className="numeric">
                        Stage
                      </th>
                      <th scope="col" className="numeric">
                        First rank
                      </th>
                      <th scope="col" className="numeric">
                        Opponent rank
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.latestStageMeetings.map((meeting) => (
                      <tr key={`${meeting.seasonNumber}-${meeting.leagueId}-${meeting.stageNumber}`}>
                        <td className="numeric">{meeting.seasonNumber}</td>
                        <td>{meeting.leagueName}</td>
                        <td className="numeric">{meeting.stageNumber}</td>
                        <td className="numeric">{`P${meeting.athleteRank}`}</td>
                        <td className="numeric">{`P${meeting.opponentRank}`}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </>
        )}
      </Card>
    </div>
  );
}

export function AthleteComparePage({
  saveId,
  athleteId,
  opponentId,
}: {
  saveId: string;
  athleteId: number;
  opponentId: number | null;
}) {
  return opponentId === null ? (
    <OpponentPicker saveId={saveId} athleteId={athleteId} />
  ) : (
    <HeadToHeadView saveId={saveId} athleteId={athleteId} opponentId={opponentId} />
  );
}

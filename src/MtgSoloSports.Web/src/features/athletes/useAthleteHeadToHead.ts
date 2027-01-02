import { useEffect, useState } from 'react';
import { isAbort } from '../../shared/api/http';
import { fetchAthleteHeadToHead, type AthleteHeadToHead } from './athleteApi';
import { comparisonFailureMessage } from './athleteCompareErrors';

export interface AthleteHeadToHeadState {
  data: AthleteHeadToHead | null;
  loading: boolean;
  error: string | null;
  notFound: boolean;
}

interface LoadState extends AthleteHeadToHeadState {
  key: string | null;
}

export function useAthleteHeadToHead(
  saveId: string,
  athleteId: number,
  opponentId: number | null,
): AthleteHeadToHeadState {
  const requestKey = opponentId === null ? null : `${saveId}|${athleteId}|${opponentId}`;
  const [state, setState] = useState<LoadState>(() => ({
    key: requestKey,
    data: null,
    loading: requestKey !== null,
    error: null,
    notFound: false,
  }));

  useEffect(() => {
    if (requestKey === null || opponentId === null) {
      setState({ key: null, data: null, loading: false, error: null, notFound: false });
      return;
    }

    const controller = new AbortController();
    const { signal } = controller;
    let cancelled = false;
    setState({ key: requestKey, data: null, loading: true, error: null, notFound: false });

    fetchAthleteHeadToHead(saveId, athleteId, opponentId, signal)
      .then((loaded) => {
        if (cancelled || signal.aborted) {
          return;
        }
        setState({ key: requestKey, data: loaded, loading: false, error: null, notFound: false });
      })
      .catch((failure: unknown) => {
        if (cancelled || signal.aborted || isAbort(failure)) {
          return;
        }
        const failureMessage = comparisonFailureMessage(failure, athleteId === opponentId);
        setState({
          key: requestKey,
          data: null,
          loading: false,
          error: failureMessage.message,
          notFound: failureMessage.notFound,
        });
      });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [saveId, athleteId, opponentId, requestKey]);

  if (state.key !== requestKey) {
    return {
      data: null,
      loading: requestKey !== null,
      error: null,
      notFound: false,
    };
  }
  return {
    data: state.data,
    loading: state.loading,
    error: state.error,
    notFound: state.notFound,
  };
}

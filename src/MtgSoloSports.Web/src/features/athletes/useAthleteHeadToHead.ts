import { useEffect, useState } from 'react';
import { ApiError, apiErrorMessage, isAbort } from '../../shared/api/http';
import { fetchAthleteHeadToHead, type AthleteHeadToHead } from './athleteApi';

export interface AthleteHeadToHeadState {
  data: AthleteHeadToHead | null;
  loading: boolean;
  error: string | null;
  notFound: boolean;
}

export function useAthleteHeadToHead(
  saveId: string,
  athleteId: number,
  opponentId: number | null,
): AthleteHeadToHeadState {
  const [data, setData] = useState<AthleteHeadToHead | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notFound, setNotFound] = useState(false);

  useEffect(() => {
    if (opponentId === null) {
      setData(null);
      setLoading(false);
      setError(null);
      setNotFound(false);
      return;
    }

    const controller = new AbortController();
    const { signal } = controller;
    let cancelled = false;
    setData(null);
    setLoading(true);
    setError(null);
    setNotFound(false);

    fetchAthleteHeadToHead(saveId, athleteId, opponentId, signal)
      .then((loaded) => {
        if (cancelled || signal.aborted) {
          return;
        }
        setData(loaded);
        setLoading(false);
      })
      .catch((failure: unknown) => {
        if (cancelled || signal.aborted || isAbort(failure)) {
          return;
        }
        if (failure instanceof ApiError && failure.status === 404) {
          setNotFound(true);
          setError('That athlete or save no longer exists.');
        } else {
          setError(apiErrorMessage(failure));
        }
        setLoading(false);
      });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [saveId, athleteId, opponentId]);

  return { data, loading, error, notFound };
}

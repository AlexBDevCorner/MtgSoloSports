import { ApiError } from '../../shared/api/http';

function bodyErrorText(body: string): string {
  try {
    const parsed = JSON.parse(body) as { error?: unknown };
    return typeof parsed.error === 'string' ? parsed.error : body;
  } catch {
    return body;
  }
}

function isSelfComparison(failure: ApiError): boolean {
  const text = bodyErrorText(failure.body);
  return /compared with themselves|two different athletes/i.test(text);
}

export interface HeadToHeadFailureMessage {
  message: string;
  notFound: boolean;
}

export function comparisonFailureMessage(
  failure: unknown,
  sameAthlete: boolean,
): HeadToHeadFailureMessage {
  if (failure instanceof ApiError) {
    if (failure.status === 404) {
      return {
        notFound: true,
        message:
          'That athlete or save no longer exists in this save. It may have been removed. Go back to the profile, choose a different opponent, or open another save.',
      };
    }
    if (failure.status === 400 && (sameAthlete || isSelfComparison(failure))) {
      return {
        notFound: false,
        message:
          'Choose two different athletes to compare; an athlete cannot be compared with themselves.',
      };
    }
    if (failure.status === 400) {
      return {
        notFound: false,
        message:
          'That comparison request was not valid. Choose a different opponent and try again.',
      };
    }
    return {
      notFound: false,
      message:
        'Could not load the head-to-head comparison because the server returned an error. Try again, or choose a different opponent.',
    };
  }
  return {
    notFound: false,
    message:
      'Could not load the head-to-head comparison because the local server could not be reached. Check that the app is running, then try again.',
  };
}

export function firstAthleteErrorMessage(failure: unknown): string {
  if (failure instanceof ApiError) {
    if (failure.status === 404) {
      return 'That athlete or save no longer exists in this save. It may have been removed. Go back to the dashboard or open another save.';
    }
    return 'Could not load the first athlete for this comparison because the server returned an error. Try again, or go back to the dashboard.';
  }
  return 'Could not load the first athlete for this comparison because the local server could not be reached. Check that the app is running, then try again.';
}

export function opponentSearchErrorMessage(failure: unknown): string {
  if (failure instanceof ApiError) {
    if (failure.status === 404) {
      return 'That save or athlete no longer exists. It may have been removed. Go back to the dashboard or open another save.';
    }
    if (failure.status === 400) {
      return 'That opponent search was not valid. Try a different name, or go back to the dashboard.';
    }
    return 'Could not search for opponents because the server returned an error. Try a different name, or check the server and try again.';
  }
  return 'Could not search for opponents because the local server could not be reached. Check that the app is running, then try again.';
}

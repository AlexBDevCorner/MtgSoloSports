import { describe, it } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import React from 'react';
import { act, create, type ReactTestRenderer } from 'react-test-renderer';
import { AthleteComparePage } from './AthleteComparePage';
import { athleteComparePath, athletePath, dashboardPath, parseRoute, routeSaveId } from '../routing/routes';

(globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
(globalThis as unknown as { React: typeof React }).React = React;

const here = dirname(fileURLToPath(import.meta.url));
const read = (file: string): string => readFileSync(join(here, file), 'utf8');
const saveId = '11111111-1111-1111-1111-111111111111';

function okJson(data: unknown): unknown {
  return {
    ok: true,
    status: 200,
    statusText: 'OK',
    json: () => Promise.resolve(data),
    text: () => Promise.resolve(JSON.stringify(data)),
  };
}

function errorResponse(status: number, body: string): unknown {
  return {
    ok: false,
    status,
    statusText: 'Error',
    json: () => Promise.resolve({ error: body }),
    text: () => Promise.resolve(body),
  };
}

function headToHeadPayload(opponentId: number, opponentName: string): unknown {
  return {
    saveId,
    athleteId: 42,
    opponentId,
    athlete: { athleteId: 42, name: 'Ada' },
    opponent: { athleteId: opponentId, name: opponentName },
    stage: { meetings: 32, athleteFinishedAhead: 20, opponentFinishedAhead: 12 },
    season: { meetings: 2, athleteFinishedAhead: 1, opponentFinishedAhead: 1 },
    latestStageMeetings: [
      {
        seasonNumber: 2,
        leagueId: 9,
        leagueName: 'Red League',
        stageNumber: 5,
        athleteRank: 3,
        opponentRank: 11,
      },
      {
        seasonNumber: 1,
        leagueId: 9,
        leagueName: 'Red League',
        stageNumber: 32,
        athleteRank: 12,
        opponentRank: 4,
      },
    ],
  };
}

function textOf(renderer: ReactTestRenderer): string {
  return JSON.stringify(renderer.toJSON());
}

async function flush(rounds = 4): Promise<void> {
  for (let i = 0; i < rounds; i += 1) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 0));
    });
  }
}

function mockFetch(implementation: (input: string) => unknown): () => void {
  const original = globalThis.fetch;
  (globalThis as unknown as { fetch: unknown }).fetch = (input: unknown) => {
    return Promise.resolve(implementation(String(input)));
  };
  return () => {
    (globalThis as unknown as { fetch: unknown }).fetch = original;
  };
}

describe('MSS-160 head-to-head routes', () => {
  it('builds and parses copyable comparison URLs', () => {
    const picker = athleteComparePath(saveId, 42);
    assert.equal(picker, `/saves/${saveId}/athletes/42/compare`);
    assert.deepEqual(parseRoute(picker, ''), {
      name: 'athleteCompare',
      saveId,
      athleteId: 42,
      opponentId: null,
    });
    const comparison = athleteComparePath(saveId, 42, 7);
    assert.equal(comparison, `/saves/${saveId}/athletes/42/compare/7`);
    assert.deepEqual(parseRoute(comparison, ''), {
      name: 'athleteCompare',
      saveId,
      athleteId: 42,
      opponentId: 7,
    });
    assert.equal(routeSaveId(parseRoute(comparison, '')), saveId);
  });

  it('rejects non-positive comparison ids with recoverable routes', () => {
    for (const path of [
      `/saves/${saveId}/athletes/0/compare`,
      `/saves/${saveId}/athletes/abc/compare/7`,
      `/saves/${saveId}/athletes/42/compare/0`,
      `/saves/${saveId}/athletes/42/compare/abc`,
    ]) {
      assert.equal(parseRoute(path, '').name, 'invalidAthlete', path);
    }
    assert.equal(parseRoute(`/saves/${saveId}/athletes/42/compare/7/extra`, '').name, 'notFound');
    assert.equal(parseRoute(`/saves/${saveId}/athletes/42/other`, '').name, 'notFound');
  });
});

describe('MSS-160 comparison page', () => {
  it('shows loading then totals, latest meetings and profile links', async () => {
    let resolveResponse!: (response: unknown) => void;
    const pending = new Promise<unknown>((resolve) => {
      resolveResponse = resolve;
    });
    const restore = mockFetch(() => pending);
    let renderer!: ReactTestRenderer;
    try {
      await act(async () => {
        renderer = create(
          React.createElement(AthleteComparePage, { saveId, athleteId: 42, opponentId: 7 }),
        );
      });
      assert.ok(textOf(renderer).includes('Loading head-to-head comparison'));

      await act(async () => {
        resolveResponse(okJson(headToHeadPayload(7, 'Bolt')));
      });
      await flush();

      const text = textOf(renderer);
      assert.ok(text.includes('Ada'));
      assert.ok(text.includes('Bolt'));
      assert.ok(text.includes('finished ahead'));
      assert.ok(text.includes('Latest stage meetings'));
      assert.ok(text.includes('P3'));
      assert.ok(text.includes('P11'));
      assert.ok(text.includes(`"href":"${athletePath(saveId, 42)}"`));
      assert.ok(text.includes(`"href":"${athletePath(saveId, 7)}"`));
      assert.ok(text.includes(`"href":"${athleteComparePath(saveId, 42)}"`));
      assert.ok(text.includes('Choose different opponent'));
      for (const region of ['League meeting totals', 'Latest stage meetings']) {
        const wrapper = renderer.root.findByProps({ 'aria-label': region });
        assert.equal(wrapper.props.role, 'region');
        assert.equal(wrapper.props.tabIndex, 0);
      }
    } finally {
      await act(async () => {
        renderer.unmount();
      });
      restore();
    }
  });

  it('shows a clear message when the athletes never met', async () => {
    const payload = {
      saveId,
      athleteId: 42,
      opponentId: 7,
      athlete: { athleteId: 42, name: 'Ada' },
      opponent: { athleteId: 7, name: 'Bolt' },
      stage: { meetings: 0, athleteFinishedAhead: 0, opponentFinishedAhead: 0 },
      season: { meetings: 0, athleteFinishedAhead: 0, opponentFinishedAhead: 0 },
      latestStageMeetings: [],
    };
    const restore = mockFetch(() => okJson(payload));
    let renderer!: ReactTestRenderer;
    try {
      await act(async () => {
        renderer = create(
          React.createElement(AthleteComparePage, { saveId, athleteId: 42, opponentId: 7 }),
        );
      });
      await flush();
      const text = textOf(renderer);
      assert.ok(text.includes('No league meetings yet'));
      assert.ok(text.includes('No stage meetings to show.'));
      assert.ok(!text.includes('First athlete finished ahead'));
    } finally {
      await act(async () => {
        renderer.unmount();
      });
      restore();
    }
  });

  it('renders readable API errors with recovery links', async () => {
    for (const scenario of [
      { status: 400, body: JSON.stringify({ error: 'An athlete cannot be compared with themselves.' }), expected: 'cannot be compared' },
      { status: 404, body: '', expected: 'no longer exists' },
    ]) {
      const restore = mockFetch(() => errorResponse(scenario.status, scenario.body));
      let renderer!: ReactTestRenderer;
      try {
        await act(async () => {
          renderer = create(
            React.createElement(AthleteComparePage, { saveId, athleteId: 42, opponentId: 42 }),
          );
        });
        await flush();
        const text = textOf(renderer);
        assert.ok(text.includes(scenario.expected), text.slice(0, 400));
        assert.ok(text.includes(`"href":"${dashboardPath(saveId)}"`));
        assert.ok(text.includes(`"href":"${athletePath(saveId, 42)}"`));
      } finally {
        await act(async () => {
          renderer.unmount();
        });
        restore();
      }
    }
  });

  it('a late response for an earlier opponent never replaces the current opponent', async () => {
    let resolveFirst!: (response: unknown) => void;
    let resolveSecond!: (response: unknown) => void;
    const first = new Promise<unknown>((resolve) => {
      resolveFirst = resolve;
    });
    const second = new Promise<unknown>((resolve) => {
      resolveSecond = resolve;
    });
    const restore = mockFetch((input) =>
      input.endsWith('/head-to-head/2') ? first : second,
    );
    let renderer!: ReactTestRenderer;
    try {
      await act(async () => {
        renderer = create(
          React.createElement(AthleteComparePage, { saveId, athleteId: 42, opponentId: 2 }),
        );
      });
      await act(async () => {
        renderer.update(
          React.createElement(AthleteComparePage, { saveId, athleteId: 42, opponentId: 3 }),
        );
      });
      await flush(2);
      assert.ok(textOf(renderer).includes('Loading head-to-head comparison'));

      await act(async () => {
        resolveFirst(okJson(headToHeadPayload(2, 'Stale Rival')));
      });
      await flush();
      const afterStale = textOf(renderer);
      assert.ok(afterStale.includes('Loading head-to-head comparison'));
      assert.ok(!afterStale.includes('Stale Rival'));

      await act(async () => {
        resolveSecond(okJson(headToHeadPayload(3, 'Current Rival')));
      });
      await flush();
      const afterFresh = textOf(renderer);
      assert.ok(afterFresh.includes('Current Rival'));
      assert.ok(!afterFresh.includes('Stale Rival'));
    } finally {
      await act(async () => {
        renderer.unmount();
      });
      restore();
    }
  });

  it('finds an opponent by name without loading full profiles or historical search', async () => {
    const requested: string[] = [];
    const restore = mockFetch((input) => {
      requested.push(input);
      if (!input.includes('/head-to-head/opponents')) {
        throw new Error(`Unexpected comparison request: ${input}`);
      }
      const results = input.includes('q=bo')
        ? [
            {
              athleteId: 42,
              name: 'Ada',
              sportingColorName: 'Red',
              isActive: true,
              currentLeagueName: 'Red League',
            },
            {
              athleteId: 7,
              name: 'Bolt',
              sportingColorName: 'Blue',
              isActive: true,
              currentLeagueName: 'Blue League',
            },
          ]
        : [];
      return okJson({
        saveId,
        athleteId: 42,
        athlete: { athleteId: 42, name: 'Ada' },
        results,
      });
    });
    let renderer!: ReactTestRenderer;
    try {
      await act(async () => {
        renderer = create(
          React.createElement(AthleteComparePage, { saveId, athleteId: 42, opponentId: null }),
        );
      });
      await flush();
      assert.ok(textOf(renderer).includes('First athlete'));
      assert.ok(textOf(renderer).includes('Find an opponent by name'));
      assert.ok(textOf(renderer).includes('Ada'));

      const input = renderer.root.findByType('input');
      await act(async () => {
        input.props.onChange({ target: { value: 'bo' } });
      });
      await flush();
      const text = textOf(renderer);
      assert.ok(text.includes('Bolt'));
      assert.ok(text.includes(`"href":"${athleteComparePath(saveId, 42, 7)}"`));
      assert.ok(!text.includes(`"href":"${athleteComparePath(saveId, 42, 42)}"`));
      assert.ok(text.includes('"aria-label":"Matching athletes"'));
      assert.ok(text.includes('"role":"region"'));
      assert.ok(text.includes('"tabIndex":0'));
      assert.ok(requested.every((url) => url.includes('/head-to-head/opponents')));
      assert.ok(!requested.some((url) => url.includes('/athletes/search')));
      assert.ok(!requested.some((url) => /\/athletes\/42(?:\?|$)/.test(url)));
    } finally {
      await act(async () => {
        renderer.unmount();
      });
      restore();
    }
  });
});

describe('MSS-160 comparison copy and layout', () => {
  it('links Compare from the profile and uses anchors for every comparison action', () => {
    const profile = read('AthleteProfilePage.tsx');
    const page = read('AthleteComparePage.tsx');
    const css = read('../../shared/ui/base.css');
    const doc = read('../../../../../docs/frontend-routing.md');
    assert.ok(profile.includes('athleteComparePath(saveId, athleteId)'), 'profile links to compare');
    assert.ok(profile.includes('>Compare</Link>') || profile.includes('Compare\n'), 'profile labels the link Compare');
    assert.ok(page.includes('athleteComparePath'), 'page uses the route builder');
    assert.ok(page.includes('AthleteLink'), 'names link to profiles');
    assert.ok(page.includes('finished ahead'), 'uses finished ahead wording');
    assert.ok(!/\bbeat\b/i.test(page), 'does not use beat wording');
    assert.ok(!/duel/i.test(page), 'does not use duel wording');
    assert.ok(css.includes('.compare-names'), 'comparison names style exists');
    assert.ok(/\.compare-names\s*\{[^}]*flex-wrap:\s*wrap/.test(css), 'names reflow on narrow screens');
    assert.ok(/\.compare-card > \.card-head\s*\{[^}]*flex-wrap:\s*wrap/.test(css), 'comparison header wraps');
    assert.ok(
      /\.compare-card > \.card-head > \.card-action\s*\{[^}]*max-width:\s*100%/.test(css),
      'comparison actions stay within the available width',
    );
    assert.ok(
      /@media \(max-width: 640px\)[\s\S]*?\.compare-card > \.card-head\s*\{[^}]*flex-direction:\s*column/.test(css),
      'comparison header stacks on phones',
    );
    assert.equal(
      (page.match(/className="compare-card"/g) ?? []).length,
      4,
      'picker, comparison, loading and error cards use the wrapping header',
    );
    assert.ok(doc.includes('/saves/:saveId/athletes/:athleteId/compare/:opponentId'), 'routing doc updated');
  });
});

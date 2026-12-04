import assert from 'node:assert/strict';
import { it } from 'node:test';
import React from 'react';
import { act, create, type ReactTestRenderer } from 'react-test-renderer';
import { useDashboard } from '../dashboard/useDashboard';
import { LivePage } from './LivePage';

Object.assign(globalThis, { IS_REACT_ACT_ENVIRONMENT: true, React });

const saveId = '11111111-1111-1111-1111-111111111111';
const prefix = `/api/saves/${saveId}`;
const progress = {
  saveId,
  seasonNumber: 2,
  globalStage: 1,
  isSeasonComplete: false,
  leagues: [{
    leagueId: 49, leagueName: 'Superleague', leagueKind: 'Superleague', leagueLevel: 'Superleague',
    currentStage: 1, completedStages: 0, isLeagueComplete: false,
  }],
};

function SaveView({ dashboardVisible }: { dashboardVisible: boolean }) {
  const dashboard = useDashboard(saveId, dashboardVisible);
  return dashboardVisible ? null : React.createElement(LivePage, {
    saveId,
    progress: dashboard.data?.progress ?? null,
    progressLoading: dashboard.loading,
    progressNotFound: dashboard.notFound,
    progressError: dashboard.error,
    onMutated: dashboard.refresh,
    urlLeagueId: 49,
    urlRound: null,
    onLeagueChange: () => undefined,
    onRoundChange: () => undefined,
  });
}

it('refreshes only the persisted stage replay on Next Round and loads the record summary on Dashboard', async (t) => {
  const reads: string[] = [];
  const round = { roundNumber: 1, rulesVersion: 3, payloadChecksum: 'round-one', placements: [] };
  let advanced = false;
  t.mock.method(globalThis, 'fetch', (input: string, init?: RequestInit) => {
    const path = input.slice(prefix.length);
    reads.push(`${init?.method ?? 'GET'} ${path}`);
    switch (path) {
      case '': return Response.json({ saveId, currentSeason: 2 });
      case '/seasons/2/progress': return Response.json(progress);
      case '/season-status': return Response.json({});
      case '/leagues/49/standings/current': return Response.json({ leagueName: 'Superleague', completedStages: 0, standings: [] });
      case '/leagues/49/stages/1/rounds': return Response.json({
        saveId, seasonNumber: 2, leagueId: 49, stageNumber: 1, roundsPerStage: 16,
        completedRounds: advanced ? 1 : 0, rounds: advanced ? [round] : [], isStageComplete: false,
      });
      case '/leagues/49/rounds/advance':
        advanced = true;
        return Response.json(round);
      case '/seasons/1/leagues': return Response.json({ leagues: [] });
      case '/stories/recent?take=20': return Response.json({ stories: [] });
      case '/honours': return Response.json({ honours: [] });
      case '/records?summaryOnly=true': return Response.json({ records: [] });
      case '/hall-of-fame?take=5': return Response.json({ leaders: [] });
      default: throw new Error(`Unexpected request ${path}`);
    }
  });

  let renderer!: ReactTestRenderer;
  await act(async () => { renderer = create(React.createElement(SaveView, { dashboardVisible: false })); });
  try {
    assert.ok(!reads.some((request) => /records|hall-of-fame|honours/.test(request)));
    const next = renderer.root.findAllByType('button').find((button) => button.children.join('') === 'Next Round');
    assert.ok(next);
    assert.equal(next.props.disabled, false);
    reads.length = 0;

    await act(async () => { next.props.onClick(); });

    assert.deepEqual(reads, ['POST /leagues/49/rounds/advance', 'GET /leagues/49/stages/1/rounds']);
    assert.ok(renderer.root.findAllByType('button').some((button) => button.props['aria-pressed'] && button.children.join('') === '1'));

    await act(async () => { renderer.update(React.createElement(SaveView, { dashboardVisible: true })); });

    assert.ok(reads.includes('GET /records?summaryOnly=true'));
    assert.ok(reads.includes('GET /hall-of-fame?take=5'));
    assert.ok(!reads.includes('GET /records'));
  } finally {
    await act(async () => { renderer.unmount(); });
  }
});

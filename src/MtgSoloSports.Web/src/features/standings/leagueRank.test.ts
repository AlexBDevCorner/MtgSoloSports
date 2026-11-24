import assert from 'node:assert/strict';
import { it } from 'node:test';
import React from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { LeagueRank } from './LeagueRank';

Object.assign(globalThis, { React });

it('shows how far the athlete moved and distinguishes holding position from the first stage', () => {
  for (const [change, marker, label] of [
    [3, '↑3', 'Up 3 places since the previous stage'],
    [-1, '↓1', 'Down 1 place since the previous stage'],
    [0, '0', 'Same position as the previous stage'],
    [null, '—', 'No previous stage'],
  ] as const) {
    const html = renderToStaticMarkup(React.createElement(LeagueRank, { rank: 4, change }));
    assert.ok(html.startsWith('4'));
    assert.ok(html.includes(`>${marker}</span>`));
    assert.ok(html.includes(`aria-label="${label}"`));
  }
});

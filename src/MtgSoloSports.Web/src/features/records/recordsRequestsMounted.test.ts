import assert from 'node:assert/strict';
import { it } from 'node:test';
import React from 'react';
import { act, create, type ReactTestRenderer } from 'react-test-renderer';
import { RecordsPage } from './RecordsPage';

Object.assign(globalThis, { IS_REACT_ACT_ENVIRONMENT: true, React });

it('requests only the data used by the active Records view', async (t) => {
  const saveId = '11111111-1111-1111-1111-111111111111';
  const prefix = `/api/saves/${saveId}`;
  const requests: string[] = [];
  t.mock.method(globalThis, 'fetch', (input: string) => {
    requests.push(input);
    return Response.json({ saveId, records: [], scoringRecords: [], recentHistory: [], honours: [] });
  });

  let renderer!: ReactTestRenderer;
  await act(async () => { renderer = create(React.createElement(RecordsPage, { saveId, urlView: 'career' })); });
  try {
    assert.deepEqual(requests.splice(0), [`${prefix}/records?summaryOnly=true`]);

    await act(async () => { renderer.update(React.createElement(RecordsPage, { saveId, urlView: 'scoring' })); });
    assert.deepEqual(requests.splice(0), [`${prefix}/records?section=scoring`]);

    await act(async () => { renderer.update(React.createElement(RecordsPage, { saveId, urlView: 'honours' })); });
    assert.deepEqual(requests, [`${prefix}/records?section=history`, `${prefix}/honours`]);
  } finally {
    await act(async () => { renderer.unmount(); });
  }
});

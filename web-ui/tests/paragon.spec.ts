import { expect, it } from 'vitest';
import { paragonProgress } from '@/lib/paragonPath';

const cell = (row: number, isStart = false, isGate = false) =>
  ({ row, col: 10, name: '节点', isStart, isGate, isActive: true });
const boards = [
  { boardKey: 'A', index: 0, worldX: 0, worldY: 0, cells: [cell(2, true), cell(1), cell(0, false, true)] },
  { boardKey: 'B', index: 1, worldX: 0, worldY: -1, cells: [cell(20, false, true), cell(19)] },
];

it('guides through the connected start and both gates, ignoring disconnected checks', () => {
  const checked: Record<string, boolean> = { 'B:19:10': true, stale: true };
  for (const id of ['A:2:10', 'A:1:10', 'A:0:10', 'B:20:10']) {
    expect(paragonProgress(boards, checked).next?.id).toBe(id);
    checked[id] = true;
  }
  expect(paragonProgress(boards, checked)).toMatchObject({ done: 5, total: 5, available: [] });
});

it('never crosses from a gate to an ordinary node', () => {
  const normal = { ...boards[1], cells: [cell(20)] };
  expect(paragonProgress([boards[0], normal], { 'A:2:10': true, 'A:1:10': true, 'A:0:10': true }).next).toBeUndefined();
});

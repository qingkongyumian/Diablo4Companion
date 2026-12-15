import type { ParagonBoardDto, ParagonCellDto } from '@/api/types';

type Step = { boardKey: string; row: number; col: number; name: string; index: number; id: string };
type Board = Pick<ParagonBoardDto, 'worldX' | 'worldY' | 'boardKey' | 'index'> & {
  cells: Pick<ParagonCellDto, 'row' | 'col' | 'name' | 'isActive' | 'isStart' | 'isGate'>[];
};

// The export contains an allocation, not a purchase sequence. Walk out from
// the start and stop each branch at its first unchecked cell.
export function paragonProgress(boards: Board[], checked: Record<string, boolean>) {
  const grid = new Map<string, Step & { x: number; y: number; gate: boolean; start: boolean }>();
  let done = 0;
  for (const board of boards) {
    for (const cell of board.cells) {
      if (!cell.isActive) continue;
      const x = board.worldX * 21 + cell.col;
      const y = board.worldY * 21 + cell.row;
      const id = `${board.boardKey}:${cell.row}:${cell.col}`;
      if (checked[id]) done++;
      grid.set(`${x},${y}`, {
        id, x, y, boardKey: board.boardKey, index: board.index, row: cell.row, col: cell.col,
        name: cell.name, gate: cell.isGate, start: cell.isStart,
      });
    }
  }
  const queue = [...grid.values()].filter(node => node.start);
  const seen = new Set(queue.map(node => node.id));
  const available: Step[] = [];
  for (const node of queue) {
    if (!checked[node.id]) {
      available.push(node);
      continue;
    }
    for (const [dx, dy] of [[0, -1], [-1, 0], [1, 0], [0, 1]]) {
      const other = grid.get(`${node.x + dx},${node.y + dy}`);
      if (!other || seen.has(other.id)) continue;
      if (other.boardKey !== node.boardKey && !(node.gate && other.gate)) continue;
      queue.push(other);
      seen.add(other.id);
    }
  }
  available.sort((a, b) => a.index - b.index);
  return { done, total: grid.size, next: available[0] as Step | undefined, available };
}

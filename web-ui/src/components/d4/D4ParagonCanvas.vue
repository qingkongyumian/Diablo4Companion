<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue';
import { Check, Focus, Grid, Maximize2, RotateCw, ZoomIn, ZoomOut } from 'lucide-vue-next';
import type { ParagonBoardDto, ParagonCellDto } from '@/api/types';
import { AppBadge, AppButton } from '@/components/ui';
import { getThemePalette, type ThemePalette } from '@/lib/themeColors';

interface Props {
  boards: ParagonBoardDto[];
  selectedBoardKey: string;
  checkedNodes: Record<string, boolean>;
  available?: Set<string>;
  suggestedId?: string;
  mode?: 'multi' | 'single';
}

const props = withDefaults(defineProps<Props>(), {
  mode: 'single',
  available: undefined,
  suggestedId: undefined,
});

const emit = defineEmits<{
  'update:selectedBoardKey': [boardKey: string];
  'update:mode': [mode: 'multi' | 'single'];
  toggleCheck: [payload: { boardKey: string; row: number; col: number }];
}>();

const focusedBoard = computed(
  () => props.boards.find((b) => b.boardKey === props.selectedBoardKey) ?? props.boards[0] ?? null,
);

const CELL = 44;
const BOARD_DIM = 21 * CELL;
const BOARD_STRIDE = BOARD_DIM;

const containerRef = ref<HTMLDivElement | null>(null);
const canvasRef = ref<HTMLCanvasElement | null>(null);

const camX = ref(0);
const camY = ref(0);
const camScale = ref(1);
const isDragging = ref(false);

const glyphImageCache = new Map<string, HTMLImageElement | 'loading' | 'error'>();

function getGlyphImage(iconUrl?: string): HTMLImageElement | null {
  if (!iconUrl) return null;
  const cached = glyphImageCache.get(iconUrl);
  if (cached && cached !== 'loading' && cached !== 'error') {
    return cached;
  }
  if (cached === 'loading' || cached === 'error') {
    return null;
  }
  if (typeof Image === 'undefined') {
    return null;
  }
  glyphImageCache.set(iconUrl, 'loading');
  const img = new Image();
  img.onload = () => {
    glyphImageCache.set(iconUrl, img);
    requestDraw();
  };
  img.onerror = () => {
    glyphImageCache.set(iconUrl, 'error');
  };
  img.src = iconUrl;
  return null;
}

interface HoveredNodeState {
  board: ParagonBoardDto;
  cell: ParagonCellDto;
  clientX: number;
  clientY: number;
}

const hovered = ref<HoveredNodeState | null>(null);

let palette: ThemePalette = getThemePalette();
let resizeObserver: ResizeObserver | null = null;
let animFrameId: number | null = null;
let dragStartX = 0;
let dragStartY = 0;
let dragCamStartX = 0;
let dragCamStartY = 0;
let didMoveDuringDrag = false;

const visibleBoards = computed(() => {
  if (props.mode === 'single') {
    const found = props.boards.find((b) => b.boardKey === props.selectedBoardKey) ?? props.boards[0];
    return found ? [found] : [];
  }
  return props.boards;
});

function boardOrigin(board: ParagonBoardDto): { ox: number; oy: number } {
  if (props.mode === 'single') {
    return { ox: 0, oy: 0 };
  }
  return {
    ox: board.worldX * BOARD_STRIDE,
    oy: board.worldY * BOARD_STRIDE,
  };
}

function isNodeChecked(boardKey: string, row: number, col: number): boolean {
  return Boolean(props.checkedNodes[`${boardKey}:${row}:${col}`]);
}

function getPreferredReducedMotion(): boolean {
  if (typeof window === 'undefined' || !window.matchMedia) return false;
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches;
}

function stopCamera() {
  if (animFrameId !== null) {
    cancelAnimationFrame(animFrameId);
    animFrameId = null;
  }
}

function animateCameraTo(targetX: number, targetY: number, targetScale: number) {
  stopCamera();
  if (getPreferredReducedMotion()) {
    camX.value = targetX;
    camY.value = targetY;
    camScale.value = targetScale;
    drawCanvas();
    return;
  }

  const startX = camX.value;
  const startY = camY.value;
  const startScale = camScale.value;
  const startTime = performance.now();
  const duration = 240;

  const step = (now: number) => {
    const t = Math.min(1, (now - startTime) / duration);
    const eased = 1 - Math.pow(1 - t, 3);
    camX.value = startX + (targetX - startX) * eased;
    camY.value = startY + (targetY - startY) * eased;
    camScale.value = startScale + (targetScale - startScale) * eased;
    drawCanvas();

    if (t < 1) {
      animFrameId = requestAnimationFrame(step);
    } else {
      animFrameId = null;
    }
  };

  animFrameId = requestAnimationFrame(step);
}

function fitView(animate = false) {
  const el = containerRef.value;
  if (!el || visibleBoards.value.length === 0) return;

  const width = el.clientWidth;
  const height = el.clientHeight;
  if (width <= 0 || height <= 0) return;

  let minX = Infinity;
  let minY = Infinity;
  let maxX = -Infinity;
  let maxY = -Infinity;

  for (const board of visibleBoards.value) {
    const { ox, oy } = boardOrigin(board);
    for (const cell of board.cells) {
      const x = ox + cell.col * CELL;
      const y = oy + cell.row * CELL;
      minX = Math.min(minX, x);
      minY = Math.min(minY, y);
      maxX = Math.max(maxX, x + CELL);
      maxY = Math.max(maxY, y + CELL);
    }
  }

  if (!Number.isFinite(minX)) return;
  const scale = Math.max(0.04, Math.min(2.2, (width - 32) / (maxX - minX), (height - 108) / (maxY - minY)));
  const centerX = (minX + maxX) / 2;
  const centerY = (minY + maxY) / 2;
  const targetX = width / 2 - centerX * scale;
  const targetY = height / 2 + 6 - centerY * scale;

  if (animate) {
    animateCameraTo(targetX, targetY, scale);
  } else {
    stopCamera();
    camX.value = targetX;
    camY.value = targetY;
    camScale.value = scale;
    requestDraw();
  }
}

function focusNode(boardKey: string, row: number, col: number) {
  const el = containerRef.value;
  const board = props.boards.find((b) => b.boardKey === boardKey);
  if (!el || !board) return;

  const { ox, oy } = boardOrigin(board);
  const worldX = ox + col * CELL + CELL * 0.5;
  const worldY = oy + row * CELL + CELL * 0.5;
  const targetScale = Math.max(camScale.value, 1.35);
  const targetX = el.clientWidth / 2 - worldX * targetScale;
  const targetY = el.clientHeight / 2 - worldY * targetScale;
  animateCameraTo(targetX, targetY, targetScale);
}

function zoomBy(factor: number) {
  const el = containerRef.value;
  if (!el) return;
  const cx = el.clientWidth / 2;
  const cy = el.clientHeight / 2;
  zoomAtScreenPoint(cx, cy, factor);
}

function zoomAtScreenPoint(sx: number, sy: number, factor: number) {
  stopCamera();
  hovered.value = null;
  const nextScale = Math.min(3.2, Math.max(0.04, camScale.value * factor));
  const worldX = (sx - camX.value) / camScale.value;
  const worldY = (sy - camY.value) / camScale.value;
  camScale.value = nextScale;
  camX.value = sx - worldX * nextScale;
  camY.value = sy - worldY * nextScale;
  requestDraw();
}

function drawPolygon(
  ctx: CanvasRenderingContext2D,
  cx: number,
  cy: number,
  r: number,
  sides: number,
  rotationOffset = 0,
) {
  ctx.beginPath();
  for (let i = 0; i < sides; i++) {
    const a = rotationOffset + (i * Math.PI * 2) / sides;
    const x = cx + Math.cos(a) * r;
    const y = cy + Math.sin(a) * r;
    if (i === 0) ctx.moveTo(x, y);
    else ctx.lineTo(x, y);
  }
  ctx.closePath();
}

function statShortChar(statType: ParagonCellDto['statType']): string {
  switch (statType) {
    case 'int':
      return '智';
    case 'str':
      return '力';
    case 'dex':
      return '敏';
    case 'will':
      return '意';
    default:
      return '';
  }
}

function gateArrowChar(row: number, col: number): string {
  if (row <= 1) return '↑';
  if (row >= 19) return '↓';
  if (col <= 1) return '←';
  if (col >= 19) return '→';
  return '门';
}

const globalActiveCells = computed(() => {
  const globalCellLookup = new Set<string>();
  if (props.mode === 'multi') {
    for (const b of visibleBoards.value) {
      const baseGX = b.worldX * 21;
      const baseGY = b.worldY * 21;
      for (const c of b.cells) {
        if (c.isActive) {
          globalCellLookup.add(`${baseGX + c.col}_${baseGY + c.row}`);
        }
      }
    }
  }

  return globalCellLookup;
});

const boardIndexes = computed(() => new Map(visibleBoards.value.map(board => {
  const activeLookup = new Map<string, ParagonCellDto>();
  const area = new Set<string>();
  for (const cell of board.cells) {
    if (cell.isActive) activeLookup.set(`${cell.row}_${cell.col}`, cell);
    if (cell.inGlyphRadius || cell.isSocket) area.add(`${cell.col},${cell.row}`);
  }
  return [board.boardKey, { activeLookup, area }] as const;
})));

let pendingDraw: number | null = null;
function requestDraw() {
  if (!canvasRef.value || pendingDraw !== null) return;
  pendingDraw = requestAnimationFrame(drawCanvas);
}

function drawCanvas() {
  if (pendingDraw !== null) cancelAnimationFrame(pendingDraw);
  pendingDraw = null;
  const canvas = canvasRef.value;
  const container = containerRef.value;
  if (!canvas || !container) return;

  const width = container.clientWidth;
  const height = container.clientHeight;
  if (width <= 0 || height <= 0) return;

  // Enforce >= 2x supersampling so Paragon grids, bevels, and glyphs stay razor-sharp at 100% Windows DPI.
  const dpr = Math.max(2, Math.ceil(typeof window !== 'undefined' ? window.devicePixelRatio || 1 : 2));
  const targetW = Math.floor(width * dpr);
  const targetH = Math.floor(height * dpr);
  if (canvas.width !== targetW || canvas.height !== targetH) {
    canvas.width = targetW;
    canvas.height = targetH;
  }

  const ctx = canvas.getContext('2d');
  if (!ctx) return;

  palette = getThemePalette();

  ctx.save();
  ctx.scale(dpr, dpr);
  ctx.imageSmoothingEnabled = true;
  ctx.imageSmoothingQuality = 'high';
  ctx.fillStyle = palette.surface0;
  ctx.fillRect(0, 0, width, height);

  const bgImg = getGlyphImage('/d4ui/paragon-view-bg.webp');
  if (bgImg && bgImg.naturalWidth > 0) {
    const scaleBg = Math.max(width / bgImg.naturalWidth, height / bgImg.naturalHeight);
    const bw = bgImg.naturalWidth * scaleBg;
    const bh = bgImg.naturalHeight * scaleBg;
    ctx.globalAlpha = 0.42;
    ctx.drawImage(bgImg, (width - bw) / 2, (height - bh) / 2, bw, bh);
    ctx.globalAlpha = 1;
  }

  ctx.translate(camX.value, camY.value);
  ctx.scale(camScale.value, camScale.value);

  const globalCellLookup = globalActiveCells.value;
  const left = -camX.value / camScale.value;
  const top = -camY.value / camScale.value;
  const right = left + width / camScale.value;
  const bottom = top + height / camScale.value;
  for (const board of visibleBoards.value) {
    // Retain a cell of overscan for the seam bridges between boards.
    const { ox, oy } = boardOrigin(board);
    if (ox > right + CELL || oy > bottom + CELL ||
        ox + BOARD_DIM < left - CELL || oy + BOARD_DIM < top - CELL) continue;
    drawBoard(ctx, board, globalCellLookup);
  }

  // At overview scale the sprite bridges are subpixel. Trace connected nodes
  // after all boards so the neighbouring backdrop cannot cover a shared edge.
  if (props.mode === 'multi' && camScale.value < 0.4) {
    ctx.strokeStyle = palette.inkGold;
    ctx.lineWidth = 1.6 / camScale.value;
    ctx.lineCap = 'round';
    ctx.globalAlpha = 0.85;
    ctx.beginPath();
    for (const board of visibleBoards.value) {
      for (const cell of board.cells) {
        if (!cell.isActive) continue;
        const gx = board.worldX * 21 + cell.col;
        const gy = board.worldY * 21 + cell.row;
        const x = (gx + 0.5) * CELL;
        const y = (gy + 0.5) * CELL;
        if (globalCellLookup.has(`${gx + 1}_${gy}`)) {
          ctx.moveTo(x, y);
          ctx.lineTo(x + CELL, y);
        }
        if (globalCellLookup.has(`${gx}_${gy + 1}`)) {
          ctx.moveTo(x, y);
          ctx.lineTo(x, y + CELL);
        }
      }
    }
    ctx.stroke();
  }

  ctx.restore();
}

function drawBoard(ctx: CanvasRenderingContext2D, board: ParagonBoardDto, globalActiveSet: Set<string>) {
  const { ox, oy } = boardOrigin(board);
  const isSelected = board.boardKey === props.selectedBoardKey;
  const invScale = 1 / Math.max(0.28, camScale.value);

  const boardBgImg = getGlyphImage('/d4ui/paragon-board-bg.jpg');
  const framesImg = getGlyphImage('/d4ui/paragon-frames.png');
  const iconsImg = getGlyphImage('/d4ui/paragon-icons.webp');
  const linesImg = getGlyphImage('/d4ui/paragon-lines.webp');
  const glyphImg = getGlyphImage(board.glyph?.iconUrl);

  // Board backdrop: official carved stone slab + subtle crimson inset glow + crisp cold-iron/gold border
  ctx.save();
  ctx.fillStyle = palette.surface1;
  ctx.globalAlpha = isSelected || props.mode === 'single' ? 0.98 : 0.88;
  ctx.fillRect(ox, oy, BOARD_DIM, BOARD_DIM);
  if (boardBgImg && boardBgImg.naturalWidth > 0) {
    ctx.globalAlpha = isSelected || props.mode === 'single' ? 0.92 : 0.72;
    ctx.drawImage(boardBgImg, ox, oy, BOARD_DIM, BOARD_DIM);
  }
  ctx.globalAlpha = 1;

  // Crimson inset aura
  ctx.strokeStyle = palette.brandCrimson;
  ctx.globalAlpha = isSelected ? 0.34 : 0.18;
  ctx.lineWidth = Math.min(10, 6 * Math.max(1, invScale * 0.7));
  ctx.strokeRect(ox + ctx.lineWidth * 0.5, oy + ctx.lineWidth * 0.5, BOARD_DIM - ctx.lineWidth, BOARD_DIM - ctx.lineWidth);

  ctx.strokeStyle = isSelected ? palette.edgeGold : palette.edgeStrong;
  ctx.globalAlpha = 0.9;
  ctx.lineWidth = Math.min(2, Math.max(1, invScale * 0.65));
  ctx.strokeRect(ox, oy, BOARD_DIM, BOARD_DIM);
  ctx.restore();

  // Subtle 21x21 carved stone seams
  if (camScale.value >= 0.55) {
    ctx.strokeStyle = palette.edgeSubtle;
    ctx.globalAlpha = 0.16;
    ctx.lineWidth = 0.85 * invScale;
    ctx.beginPath();
    for (let i = 1; i < 21; i++) {
      const p = i * CELL;
      ctx.moveTo(ox + p, oy);
      ctx.lineTo(ox + p, oy + BOARD_DIM);
      ctx.moveTo(ox, oy + p);
      ctx.lineTo(ox + BOARD_DIM, oy + p);
    }
    ctx.stroke();
    ctx.globalAlpha = 1;
  }

  // Layer 0 (Base Tile) + Layer 4 (Glyph Radiation crimson tile) background passes before nodes/bridges
  const framesReady = Boolean(framesImg && framesImg.naturalWidth > 0);
  if (framesReady && framesImg) {
    for (const cell of board.cells) {
      const x = ox + cell.col * CELL;
      const y = oy + cell.row * CELL;
      ctx.drawImage(framesImg, 0, 0, 64, 64, x, y, CELL, CELL);
      if (cell.inGlyphRadius) {
        ctx.drawImage(framesImg, 68, 0, 64, 64, x, y, CELL, CELL);
      }
    }
  } else if (board.glyph) {
    for (const cell of board.cells) {
      if (!cell.inGlyphRadius) continue;
      ctx.fillStyle = palette.brandCrimson;
      ctx.globalAlpha = 0.14;
      ctx.fillRect(ox + cell.col * CELL + 1, oy + cell.row * CELL + 1, CELL - 2, CELL - 2);
      ctx.strokeStyle = palette.d4Greater;
      ctx.globalAlpha = 0.32;
      ctx.lineWidth = 0.8;
      ctx.strokeRect(ox + cell.col * CELL + 1, oy + cell.row * CELL + 1, CELL - 2, CELL - 2);
    }
    ctx.globalAlpha = 1;
  }

  const { area, activeLookup } = boardIndexes.value.get(board.boardKey)!;
  if (board.glyph && camScale.value > 0.3) {
    ctx.save();
    ctx.beginPath();
    for (const c of board.cells) {
      if (!area.has(`${c.col},${c.row}`)) continue;
      const x = ox + c.col * CELL;
      const y = oy + c.row * CELL;
      for (const [dx, dy] of [[-1, 0], [1, 0], [0, -1], [0, 1]]) {
        if (area.has(`${c.col + dx},${c.row + dy}`)) continue;
        const left = x + Math.max(0, dx) * CELL;
        const top = y + Math.max(0, dy) * CELL;
        ctx.moveTo(left, top);
        ctx.lineTo(left + Math.abs(dy) * CELL, top + Math.abs(dx) * CELL);
      }
    }
    ctx.strokeStyle = palette.d4Greater;
    ctx.globalAlpha = 0.65;
    ctx.lineWidth = 1.2 * invScale;
    ctx.stroke();
    ctx.restore();
  }

  // Subtle crimson conduit line pass for crisp visibility even when zoomed far out
  const conduitLineW = Math.max(2.2, 1.8 * Math.sqrt(invScale));
  ctx.save();
  ctx.lineCap = 'round';
  ctx.strokeStyle = palette.d4Greater;
  ctx.lineWidth = conduitLineW;
  ctx.globalAlpha = 0.55;
  ctx.beginPath();
  for (const cell of activeLookup.values()) {
    const x1 = ox + cell.col * CELL + CELL * 0.5;
    const y1 = oy + cell.row * CELL + CELL * 0.5;
    const right = activeLookup.get(`${cell.row}_${cell.col + 1}`);
    if (right) {
      ctx.moveTo(x1, y1);
      ctx.lineTo(ox + right.col * CELL + CELL * 0.5, oy + right.row * CELL + CELL * 0.5);
    }
    const down = activeLookup.get(`${cell.row + 1}_${cell.col}`);
    if (down) {
      ctx.moveTo(x1, y1);
      ctx.lineTo(ox + down.col * CELL + CELL * 0.5, oy + down.row * CELL + CELL * 0.5);
    }
  }
  ctx.stroke();
  ctx.restore();


  const iconsReady = Boolean(iconsImg && iconsImg.naturalHeight > 0);
  const iconCellPx = iconsReady && iconsImg ? iconsImg.naturalHeight / 5 : 64;
  const iconCols = iconsReady && iconsImg ? Math.floor(iconsImg.naturalWidth / iconCellPx) : 0;
  const iconPad = CELL * (12 / 64);
  const iconDrawSize = CELL - iconPad * 2;

  // Layers 1, 2, 3, 6: Ornate Wings + Official Metal Ring Frame + 5-State Official Node Icon + Dimming + Checkmarks
  for (const cell of board.cells) {
    const x = ox + cell.col * CELL;
    const y = oy + cell.row * CELL;
    const cx = x + CELL * 0.5;
    const cy = y + CELL * 0.5;
    const checked = isNodeChecked(board.boardKey, cell.row, cell.col);
    const isHoveredCell =
      hovered.value?.board.boardKey === board.boardKey &&
      hovered.value.cell.row === cell.row &&
      hovered.value.cell.col === cell.col;

    const id = `${board.boardKey}:${cell.row}:${cell.col}`;
    const suggested = props.suggestedId === id;
    const hasNeighborChecked = props.available?.has(id);

    const highlighted = cell.isActive || isHoveredCell;

    // Layer 1: Ornate wings under legendary / rare / gate / start
    if (framesReady && framesImg) {
      if (cell.rarity >= 4) {
        ctx.drawImage(framesImg, 204, 0, 64, 64, x, y, CELL, CELL);
      } else if (cell.rarity === 3 || cell.isGate || cell.isStart) {
        ctx.drawImage(framesImg, 136, 0, 64, 64, x, y, CELL, CELL);
      }

      // Layer 2: Metal Ring Frame (col 0..6, sy 0/68/136)
      const colIdx = cell.isSocket
        ? 6
        : cell.isStart
          ? 5
          : cell.isGate
            ? 4
            : cell.rarity >= 4
              ? 3
              : cell.rarity === 3
                ? 2
                : cell.rarity === 2
                  ? 1
                  : 0;
      const sy = cell.isStart ? 0 : highlighted ? 68 : 136;
      ctx.drawImage(framesImg, colIdx * 68, sy, 64, 64, x, y, CELL, CELL);
    } else {
      // Canvas geometry fallback only if texture still loading
      const rFallback = cell.isSocket || cell.rarity >= 4 ? CELL * 0.38 : CELL * 0.28;
      ctx.save();
      drawPolygon(ctx, cx, cy, rFallback, cell.rarity >= 4 ? 8 : 4, cell.rarity >= 4 ? Math.PI / 8 : 0);
      ctx.fillStyle = cell.isActive ? palette.surface4 : palette.surface2;
      ctx.fill();
      ctx.strokeStyle = cell.isActive ? palette.edgeGold : palette.edgeStrong;
      ctx.lineWidth = 1.4;
      ctx.stroke();
      ctx.restore();
    }

    // Layer 3: Official 5-state node icon or circular glyph art
    if (cell.isSocket) {
      if (glyphImg && glyphImg.naturalWidth > 0) {
        ctx.save();
        ctx.beginPath();
        ctx.arc(cx, cy, iconDrawSize * 0.56, 0, Math.PI * 2);
        ctx.clip();
        ctx.drawImage(
          glyphImg,
          cx - iconDrawSize * 0.56,
          cy - iconDrawSize * 0.56,
          iconDrawSize * 1.12,
          iconDrawSize * 1.12,
        );
        ctx.restore();
      } else if (iconsReady && iconsImg && typeof cell.iconIndex === 'number' && cell.iconIndex >= 0 && cell.iconIndex < iconCols) {
        ctx.drawImage(
          iconsImg,
          cell.iconIndex * iconCellPx,
          (highlighted ? 3 : 0) * iconCellPx,
          iconCellPx,
          iconCellPx,
          cx - iconDrawSize / 2,
          cy - iconDrawSize / 2,
          iconDrawSize,
          iconDrawSize,
        );
      }

    } else if (iconsReady && iconsImg && typeof cell.iconIndex === 'number' && cell.iconIndex >= 0 && cell.iconIndex < iconCols) {
      const iconRow = !highlighted
        ? 0
        : cell.rarity >= 4
          ? 4
          : cell.rarity === 3
            ? 3
            : cell.rarity === 2
              ? 2
              : 1;
      ctx.drawImage(
        iconsImg,
        cell.iconIndex * iconCellPx,
        iconRow * iconCellPx,
        iconCellPx,
        iconCellPx,
        cx - iconDrawSize / 2,
        cy - iconDrawSize / 2,
        iconDrawSize,
        iconDrawSize,
      );
    } else {
      // Fallback symbol only when sprite index unavailable
      const fallbackText = cell.rarity >= 4
        ? '★'
        : cell.isGate
          ? gateArrowChar(cell.row, cell.col)
          : statShortChar(cell.statType);
      if (fallbackText) {
        ctx.fillStyle = cell.rarity >= 4 ? palette.inkGold : palette.inkPrimary;
        ctx.font = '700 11px "Segoe UI", "Microsoft YaHei UI", sans-serif';
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        ctx.fillText(fallbackText, cx, cy + 0.5);
      }
    }

    // Layer 6a: Inactive node dimming (30% dark tint, cleared when hovered)
    if (!highlighted) {
      ctx.fillStyle = palette.surface0;
      ctx.globalAlpha = 0.3;
      ctx.fillRect(x + 2, y + 2, CELL - 4, CELL - 4);
      ctx.globalAlpha = 1;
    }

    // Layer 6b: Progress checkmark & next-node guide rings
    const ringRadius = CELL * 0.42;
    if (checked) {
      ctx.globalAlpha = 1;
      ctx.beginPath();
      ctx.arc(cx, cy, ringRadius, 0, Math.PI * 2);
      ctx.strokeStyle = palette.statusSuccess;
      ctx.lineWidth = 2.6;
      ctx.stroke();
    } else if (hasNeighborChecked) {
      ctx.globalAlpha = 0.95;
      ctx.beginPath();
      ctx.arc(cx, cy, ringRadius, 0, Math.PI * 2);
      ctx.strokeStyle = suggested ? palette.inkGold : palette.statusInfo;
      ctx.lineWidth = suggested ? Math.max(3, 2 * invScale) : 2;
      ctx.stroke();
    }
  }

  // Layer 5: Official D2Core/D4 fiery crimson seam bridges (`paragon-lines.webp`, 32x16: left 16x16 vertical, right 16x16 horizontal)
  if (linesImg && linesImg.naturalWidth >= 32) {
    const bridgeSize = CELL * (16 / 64);
    const halfBridge = bridgeSize / 2;
    const baseGX = board.worldX * 21;
    const baseGY = board.worldY * 21;
    for (const cell of activeLookup.values()) {
      const x = ox + cell.col * CELL;
      const y = oy + cell.row * CELL;
      const cx = x + CELL * 0.5;
      const cy = y + CELL * 0.5;

      const rightInBoard = activeLookup.has(`${cell.row}_${cell.col + 1}`);
      const rightAcrossBoard =
        props.mode === 'multi' &&
        cell.col === 20 &&
        globalActiveSet.has(`${baseGX + 21}_${baseGY + cell.row}`);
      if (rightInBoard || rightAcrossBoard) {
        ctx.drawImage(linesImg, 16, 0, 16, 16, x + CELL - halfBridge, cy - halfBridge, bridgeSize, bridgeSize);
      }

      const downInBoard = activeLookup.has(`${cell.row + 1}_${cell.col}`);
      const downAcrossBoard =
        props.mode === 'multi' &&
        cell.row === 20 &&
        globalActiveSet.has(`${baseGX + cell.col}_${baseGY + 21}`);
      if (downInBoard || downAcrossBoard) {
        ctx.drawImage(linesImg, 0, 0, 16, 16, cx - halfBridge, y + CELL - halfBridge, bridgeSize, bridgeSize);
      }
    }
  }

  ctx.textAlign = 'left';
  ctx.textBaseline = 'alphabetic';
  ctx.globalAlpha = 1;
}

function hitTest(clientX: number, clientY: number): { board: ParagonBoardDto; cell: ParagonCellDto | null } | null {
  const canvas = canvasRef.value;
  if (!canvas) return null;
  const rect = canvas.getBoundingClientRect();
  const sx = clientX - rect.left;
  const sy = clientY - rect.top;
  const wx = (sx - camX.value) / camScale.value;
  const wy = (sy - camY.value) / camScale.value;

  for (const board of visibleBoards.value) {
    const { ox, oy } = boardOrigin(board);
    if (wx < ox || wx > ox + BOARD_DIM || wy < oy || wy > oy + BOARD_DIM) {
      continue;
    }

    const col = Math.floor((wx - ox) / CELL);
    const row = Math.floor((wy - oy) / CELL);
    const cell = board.cells.find((c) => c.row === row && c.col === col) ?? null;
    return { board, cell };
  }
  return null;
}

function handlePointerDown(e: PointerEvent) {
  if (e.button === 2) return;
  stopCamera();
  isDragging.value = true;
  didMoveDuringDrag = false;
  dragStartX = e.clientX;
  dragStartY = e.clientY;
  dragCamStartX = camX.value;
  dragCamStartY = camY.value;
  (e.currentTarget as HTMLElement)?.setPointerCapture?.(e.pointerId);
}

function handlePointerMove(e: PointerEvent) {
  if (isDragging.value) {
    const dx = e.clientX - dragStartX;
    const dy = e.clientY - dragStartY;
    if (Math.abs(dx) > 3 || Math.abs(dy) > 3) {
      didMoveDuringDrag = true;
      hovered.value = null;
    }
    camX.value = dragCamStartX + dx;
    camY.value = dragCamStartY + dy;
    requestDraw();
    return;
  }

  const hit = hitTest(e.clientX, e.clientY);
  const prevKey = hovered.value ? `${hovered.value.board.boardKey}:${hovered.value.cell.row}:${hovered.value.cell.col}` : '';
  const nextKey = hit?.cell ? `${hit.board.boardKey}:${hit.cell.row}:${hit.cell.col}` : '';
  if (hit?.cell) {
    const rect = containerRef.value?.getBoundingClientRect();
    hovered.value = {
      board: hit.board,
      cell: hit.cell,
      clientX: e.clientX - (rect?.left ?? 0),
      clientY: e.clientY - (rect?.top ?? 0),
    };
  } else {
    hovered.value = null;
  }
  if (prevKey !== nextKey) {
    requestDraw();
  }
}

function handlePointerUp(e: PointerEvent) {
  const wasMove = didMoveDuringDrag;
  isDragging.value = false;
  didMoveDuringDrag = false;

  if (wasMove || e.button !== 0) return;
  const hit = hitTest(e.clientX, e.clientY);
  if (!hit) return;

  if (hit.board.boardKey !== props.selectedBoardKey) {
    emit('update:selectedBoardKey', hit.board.boardKey);
  }
  if (hit.cell && hit.cell.isActive && e.shiftKey) {
    emit('toggleCheck', {
      boardKey: hit.board.boardKey,
      row: hit.cell.row,
      col: hit.cell.col,
    });
  }
}

function handleContextMenu(e: MouseEvent) {
  e.preventDefault();
  const hit = hitTest(e.clientX, e.clientY);
  if (hit?.cell && hit.cell.isActive) {
    emit('update:selectedBoardKey', hit.board.boardKey);
    emit('toggleCheck', {
      boardKey: hit.board.boardKey,
      row: hit.cell.row,
      col: hit.cell.col,
    });
  }
}

function handleWheel(e: WheelEvent) {
  e.preventDefault();
  const rect = containerRef.value?.getBoundingClientRect();
  if (!rect) return;
  const factor = e.deltaY < 0 ? 1.14 : 0.88;
  zoomAtScreenPoint(e.clientX - rect.left, e.clientY - rect.top, factor);
}

function tooltipRarityClass(cell: ParagonCellDto): string {
  if (cell.isSocket) return 'd4-tooltip-card--unique';
  if (cell.rarity >= 4) return 'd4-tooltip-card--legendary';
  if (cell.rarity === 3) return 'd4-tooltip-card--rare';
  if (cell.rarity === 2) return 'd4-tooltip-card--magic';
  return 'd4-tooltip-card--common';
}

function tooltipTitleColor(cell: ParagonCellDto): string {
  if (cell.isSocket) return 'text-d4-greater';
  if (cell.rarity >= 4) return 'text-rarity-legendary';
  if (cell.rarity === 3) return 'text-rarity-rare';
  if (cell.rarity === 2) return 'text-rarity-magic';
  if (cell.isGate) return 'text-status-success';
  return 'text-ink-gold';
}

function tooltipRarityLabel(cell: ParagonCellDto): string {
  if (cell.isSocket) return '雕文插槽';
  if (cell.rarity >= 4) return '传奇节点';
  if (cell.rarity === 3) return '稀有节点';
  if (cell.rarity === 2) return '魔法节点';
  if (cell.isGate) return '盘面连接关口';
  if (cell.isStart) return '巅峰起始点';
  return '普通属性节点';
}

const tooltipRef = ref<HTMLDivElement | null>(null);
const showTooltip = ref(false);
let hoverTimer: ReturnType<typeof setTimeout> | undefined;
watch(() => hovered.value?.cell, (cell) => {
  clearTimeout(hoverTimer);
  showTooltip.value = false;
  if (cell) hoverTimer = setTimeout(() => { showTooltip.value = true; }, 120);
});

watch([hovered, tooltipRef], ([hit, card]) => {
  const container = containerRef.value;
  if (!hit || !card || !container) return;
  const w = card.offsetWidth;
  const h = card.offsetHeight;
  const right = hit.clientX + 20;
  const left = right + w + 14 <= container.clientWidth ? right : hit.clientX - w - 20;
  card.style.left = Math.max(14, left) + 'px';
  card.style.top = Math.max(14, Math.min(hit.clientY + 14, container.clientHeight - h - 14)) + 'px';
}, { flush: 'post' });

watch(
  () => [props.boards, props.mode],
  () => {
    hovered.value = null;
    fitView(false);
  },
  { deep: true },
);

watch(
  () => [props.selectedBoardKey, props.checkedNodes],
  () => {
    requestDraw();
  },
  { deep: true },
);

onMounted(() => {
  if (containerRef.value && typeof ResizeObserver !== 'undefined') {
    resizeObserver = new ResizeObserver(() => {
      fitView(false);
    });
    resizeObserver.observe(containerRef.value);
  }
  fitView(false);
});

onBeforeUnmount(() => {
  clearTimeout(hoverTimer);
  resizeObserver?.disconnect();
  if (pendingDraw !== null) cancelAnimationFrame(pendingDraw);
  if (animFrameId !== null) cancelAnimationFrame(animFrameId);
});

defineExpose({
  fitView,
  focusNode,
});
</script>

<template>
  <div
    ref="containerRef"
    class="@container relative h-full w-full overflow-hidden rounded-md border border-edge-subtle bg-surface-0 select-none"
    @pointerdown="handlePointerDown"
    @pointermove="handlePointerMove"
    @pointerup="handlePointerUp"
    @pointerleave="isDragging = false; hovered = null; requestDraw()"
    @pointercancel="isDragging = false; hovered = null; requestDraw()"
    @contextmenu="handleContextMenu"
    @wheel="handleWheel"
  >
    <canvas ref="canvasRef" class="block h-full w-full cursor-grab active:cursor-grabbing" />

    <!-- 顶部悬浮控制条 -->
    <div
      class="absolute top-3 left-3 flex flex-wrap items-center gap-1.5 rounded-md border border-edge-subtle bg-surface-1/95 p-1"
      @pointerdown.stop
      @pointerup.stop
      @pointermove.stop="hovered = null"
    >
      <AppButton
        :variant="mode === 'multi' ? 'primary' : 'ghost'"
        size="sm"
        @click="emit('update:mode', 'multi')"
      >
        <Grid class="h-3.5 w-3.5" />
        <span>多盘总览</span>
      </AppButton>
      <AppButton
        :variant="mode === 'single' ? 'primary' : 'ghost'"
        size="sm"
        @click="emit('update:mode', 'single')"
      >
        <Focus class="h-3.5 w-3.5" />
        <span>单盘聚焦</span>
      </AppButton>

      <span class="mx-0.5 h-4 w-px bg-edge-subtle" />

      <AppButton variant="icon" size="sm" tooltip="放大 (+)" @click="zoomBy(1.2)">
        <ZoomIn class="h-3.5 w-3.5" />
      </AppButton>
      <AppButton variant="icon" size="sm" tooltip="缩小 (-)" @click="zoomBy(0.84)">
        <ZoomOut class="h-3.5 w-3.5" />
      </AppButton>
      <AppButton variant="icon" size="sm" tooltip="自适应居中全部巅峰盘" @click="fitView(true)">
        <Maximize2 class="h-3.5 w-3.5" />
      </AppButton>
    </div>

    <!-- 右上角高清 HTML 当前聚焦盘信息卡 -->
    <div
      v-if="focusedBoard"
      class="pointer-events-none absolute top-3 right-3 hidden @[660px]:flex items-center gap-2 rounded-md border border-edge-gold bg-surface-1/95 px-2.5 py-1.5 text-[12px] leading-[18px]"
    >
      <span class="rounded-sm bg-brand-gold-soft px-1.5 py-0.5 text-[11px] leading-[15px] font-semibold text-ink-gold tabular-nums">
        #{{ focusedBoard.index + 1 }}
      </span>
      <span class="font-semibold text-ink-primary">{{ focusedBoard.boardName }}</span>
      <span v-if="focusedBoard.glyph" class="text-ink-bronze tabular-nums">
        · {{ focusedBoard.glyph.name }}<template v-if="focusedBoard.glyph.rank > 0"> Lv.{{ focusedBoard.glyph.rank }}</template>
      </span>
      <AppBadge v-if="focusedBoard.rotate % 4 !== 0" tone="warning" size="sm">
        旋转 {{ focusedBoard.rotate % 4 }} 次
      </AppBadge>
    </div>

    <!-- 右下角图例与打卡提示 -->
    <div
      class="pointer-events-none absolute right-3 bottom-3 flex flex-wrap items-center gap-2 rounded-md border border-edge-subtle bg-surface-1/90 px-2.5 py-1.5 text-[11px] leading-[15px] text-ink-muted"
    >
      <span class="flex items-center gap-1 text-status-success">
        <Check class="h-3 w-3" />
        金圈下一步 · 蓝圈可选 · 右键打卡
      </span>
      <span class="flex items-center gap-1 text-ink-bronze tabular-nums">
        <RotateCw class="h-3 w-3" />
        缩放 {{ Math.round(camScale * 100) }}%
      </span>
    </div>

    <!-- 节点悬浮 L4 原版暗黑石纹浮卡 -->
    <div
      v-if="hovered && showTooltip"
      ref="tooltipRef"
      style="position: absolute; z-index: 30"
      :class="['d4-tooltip-card pointer-events-none absolute z-30 w-[292px] text-ink-primary', tooltipRarityClass(hovered.cell)]"
    >
      <div class="flex items-start justify-between gap-2">
        <div class="min-w-0">
          <p class="text-[11px] leading-[15px] text-ink-bronze">
            {{ tooltipRarityLabel(hovered.cell) }}
          </p>
          <p :class="['text-[14px] leading-[20px] font-bold', tooltipTitleColor(hovered.cell)]">
            {{ hovered.cell.name }}
          </p>
        </div>
        <AppBadge
          :tone="hovered.cell.isActive ? 'success' : 'neutral'"
          size="sm"
          class="shrink-0"
        >
          {{ hovered.cell.isActive ? '已点亮' : '未点亮' }}
        </AppBadge>
      </div>

      <div class="d4-ornate-divider">
        <span class="d4-ornate-divider__left" />
        <span class="d4-ornate-divider__center" />
        <span class="d4-ornate-divider__right" />
      </div>

      <p v-if="hovered.cell.description" class="whitespace-pre-line text-[12px] leading-[18px] text-ink-primary">
        {{ hovered.cell.description }}
      </p>

      <p class="mt-2 text-[11px] leading-[15px] text-ink-muted tabular-nums">
        {{ hovered.board.boardName }} · 坐标 ({{ hovered.cell.row }}, {{ hovered.cell.col }})
      </p>
    </div>
  </div>
</template>

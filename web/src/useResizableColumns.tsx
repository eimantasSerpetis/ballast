import {
  useCallback,
  useEffect,
  useRef,
  useState,
  type CSSProperties,
  type KeyboardEvent,
  type MouseEvent as ReactMouseEvent,
  type PointerEvent,
} from 'react';

/**
 * Shared resizable table columns (slice 35, decision 82): every table in the results,
 * suggestions and queue views uses the same CSS-grid track string. Columns have explicit
 * pixel widths; the last column is flexible (`minmax(width, 1fr)`) so the table still
 * fills its container when there is spare room. Dragging a header border resizes the
 * column to the left of that border and pushes the following columns right (the table
 * grows and scrolls horizontally if needed), so only the dragged border moves. Widths
 * are persisted per table in localStorage, double-click resets the table to defaults,
 * and keyboard users can focus a handle and use ArrowLeft / ArrowRight. The last column
 * has no right-edge handle.
 */

export interface ColumnSpec {
  key: string;
  label: string;
  defaultWidth: number;
  minWidth: number;
}

type WidthMap = Record<string, number>;

const STORAGE_PREFIX = 'ballast-cols:v3:';
const MAX_WIDTH = 2000;
const KEY_STEP = 16;

function clamp(value: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, value));
}

function defaultsFor(columns: ColumnSpec[]): WidthMap {
  const out: WidthMap = {};
  for (const c of columns) out[c.key] = c.defaultWidth;
  return out;
}

function loadWidths(tableId: string, columns: ColumnSpec[]): WidthMap {
  const defaults = defaultsFor(columns);
  try {
    const raw = localStorage.getItem(STORAGE_PREFIX + tableId);
    if (!raw) return defaults;
    const parsed = JSON.parse(raw) as unknown;
    if (parsed === null || typeof parsed !== 'object') return defaults;
    const stored = parsed as Record<string, unknown>;
    for (const c of columns) {
      const value = stored[c.key];
      if (typeof value === 'number' && Number.isFinite(value)) {
        defaults[c.key] = clamp(Math.round(value), c.minWidth, MAX_WIDTH);
      }
    }
  } catch {
    return defaults;
  }
  return defaults;
}

function saveWidths(tableId: string, widths: WidthMap) {
  try {
    localStorage.setItem(STORAGE_PREFIX + tableId, JSON.stringify(widths));
  } catch {
    // storage unavailable/full — resizing still works for this session
  }
}

/** Resizes the column whose right border is being dragged (last column has no handle). */
function applyBorderDelta(
  start: WidthMap,
  columns: ColumnSpec[],
  index: number,
  dx: number,
): WidthMap {
  if (index < 0 || index >= columns.length - 1) return start;
  const column = columns[index];
  const startWidth = start[column.key] ?? column.defaultWidth;
  return {
    ...start,
    [column.key]: clamp(Math.round(startWidth + dx), column.minWidth, MAX_WIDTH),
  };
}

export function useResizableColumns(tableId: string, columns: ColumnSpec[], gap = 8) {
  const [widths, setWidths] = useState<WidthMap>(() => loadWidths(tableId, columns));
  const widthsRef = useRef(widths);
  const columnsRef = useRef(columns);
  const cleanupRef = useRef<(() => void) | null>(null);

  useEffect(() => {
    saveWidths(tableId, widths);
  }, [tableId, widths]);

  useEffect(() => {
    columnsRef.current = columns;
  }, [columns]);

  useEffect(() => () => cleanupRef.current?.(), []);

  const commitWidths = useCallback((next: WidthMap) => {
    widthsRef.current = next;
    setWidths(next);
  }, []);

  // Track string: explicit pixel widths; the last column flexes to fill spare container room.
  const template = columns
    .map((c, index) => {
      const width = clamp(widths[c.key] ?? c.defaultWidth, c.minWidth, MAX_WIDTH);
      return index === columns.length - 1 ? `minmax(${width}px, 1fr)` : `${width}px`;
    })
    .join(' ');
  const totalWidth =
    columns.reduce(
      (sum, c) => sum + clamp(widths[c.key] ?? c.defaultWidth, c.minWidth, MAX_WIDTH),
      0,
    ) +
    gap * Math.max(0, columns.length - 1) +
    16;
  const gridStyle = { '--cols': template, '--table-min': `${totalWidth}px` } as CSSProperties;

  const resetAll = useCallback(() => {
    commitWidths(defaultsFor(columnsRef.current));
  }, [commitWidths]);

  const handleProps = useCallback(
    (index: number, label: string) => {
      const onPointerDown = (e: PointerEvent<HTMLSpanElement>) => {
        if (e.button !== 0) return;
        const cols = columnsRef.current;
        if (index < 0 || index >= cols.length - 1) return;
        e.preventDefault();
        e.stopPropagation();
        const startX = e.clientX;
        const startWidths = { ...widthsRef.current };

        const onMove = (ev: globalThis.PointerEvent) => {
          ev.preventDefault();
          commitWidths(applyBorderDelta(startWidths, cols, index, ev.clientX - startX));
        };
        const finish = () => {
          window.removeEventListener('pointermove', onMove);
          window.removeEventListener('pointerup', finish);
          window.removeEventListener('pointercancel', finish);
          document.body.classList.remove('col-resizing');
          cleanupRef.current = null;
        };
        cleanupRef.current?.();
        cleanupRef.current = finish;
        document.body.classList.add('col-resizing');
        window.addEventListener('pointermove', onMove);
        window.addEventListener('pointerup', finish);
        window.addEventListener('pointercancel', finish);
      };

      const onDoubleClick = (e: PointerEvent<HTMLSpanElement> | ReactMouseEvent<HTMLSpanElement>) => {
        e.preventDefault();
        e.stopPropagation();
        resetAll();
      };

      const onKeyDown = (e: KeyboardEvent<HTMLSpanElement>) => {
        if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
        const cols = columnsRef.current;
        if (index < 0 || index >= cols.length - 1) return;
        e.preventDefault();
        e.stopPropagation();
        const dx = e.key === 'ArrowRight' ? KEY_STEP : -KEY_STEP;
        commitWidths(applyBorderDelta(widthsRef.current, cols, index, dx));
      };

      return {
        className: 'resize-handle',
        role: 'separator' as const,
        tabIndex: 0,
        'aria-orientation': 'vertical' as const,
        'aria-label': `Resize ${label} column`,
        title: 'Drag to resize · double-click to reset · arrow keys',
        onPointerDown,
        onDoubleClick,
        onKeyDown,
      };
    },
    [commitWidths, resetAll],
  );

  return { gridStyle, handleProps, widths, resetAll };
}

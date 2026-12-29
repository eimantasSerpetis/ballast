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
 * suggestions and queue views uses the same CSS-grid track string. The first column is
 * the flexible one (`minmax(min, 1fr)`); dragging any header border changes the width
 * of the column after that border (or trades width with the first column). Widths are
 * persisted per table in localStorage, double-click resets the table to defaults, and
 * keyboard users can focus a handle and use ArrowLeft / ArrowRight.
 */

export interface ColumnSpec {
  key: string;
  label: string;
  defaultWidth: number;
  minWidth: number;
}

type WidthMap = Record<string, number>;

const STORAGE_PREFIX = 'ballast-cols:v1:';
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

export function useResizableColumns(tableId: string, columns: ColumnSpec[]) {
  const [widths, setWidths] = useState<WidthMap>(() => loadWidths(tableId, columns));
  const widthsRef = useRef(widths);
  const columnsRef = useRef(columns);
  const cleanupRef = useRef<(() => void) | null>(null);

  useEffect(() => {
    widthsRef.current = widths;
    saveWidths(tableId, widths);
  }, [tableId, widths]);

  useEffect(() => {
    columnsRef.current = columns;
  }, [columns]);

  useEffect(() => () => cleanupRef.current?.(), []);

  // Track string: first column flexes, the rest are fixed pixel widths.
  const template = columns
    .map((c, index) =>
      index === 0
        ? `minmax(${c.minWidth}px, 1fr)`
        : `${clamp(widths[c.key] ?? c.defaultWidth, c.minWidth, MAX_WIDTH)}px`,
    )
    .join(' ');
  const gridStyle = { '--cols': template } as CSSProperties;

  const setColumnWidth = useCallback((column: ColumnSpec, value: number) => {
    const next = clamp(Math.round(value), column.minWidth, MAX_WIDTH);
    setWidths((prev) => (prev[column.key] === next ? prev : { ...prev, [column.key]: next }));
  }, []);

  // Resizing the first column's right border actually grows/shrinks the second column;
  // the flexible first track absorbs the difference.
  const targetFor = useCallback(
    (index: number, cols: ColumnSpec[]) => {
      if (cols.length < 2) return null;
      const targetIndex = index === 0 ? 1 : index;
      const column = cols[targetIndex];
      if (!column) return null;
      return { column, direction: index === 0 ? -1 : 1 };
    },
    [],
  );

  const resetAll = useCallback(() => {
    setWidths(defaultsFor(columnsRef.current));
  }, []);

  const handleProps = useCallback(
    (index: number, label: string) => {
      const currentTarget = () => {
        const cols = columnsRef.current;
        return targetFor(index, cols);
      };

      const onPointerDown = (e: PointerEvent<HTMLSpanElement>) => {
        if (e.button !== 0) return;
        const target = currentTarget();
        if (!target) return;
        e.preventDefault();
        e.stopPropagation();
        const startX = e.clientX;
        const startWidth = widthsRef.current[target.column.key] ?? target.column.defaultWidth;
        const { column, direction } = target;

        const onMove = (ev: globalThis.PointerEvent) => {
          ev.preventDefault();
          setColumnWidth(column, startWidth + (ev.clientX - startX) * direction);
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
        const target = currentTarget();
        if (!target) return;
        e.preventDefault();
        e.stopPropagation();
        const step = (e.key === 'ArrowRight' ? 1 : -1) * KEY_STEP * target.direction;
        const startWidth = widthsRef.current[target.column.key] ?? target.column.defaultWidth;
        setColumnWidth(target.column, startWidth + step);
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
    [resetAll, setColumnWidth, targetFor],
  );

  return { gridStyle, handleProps, widths, resetAll };
}

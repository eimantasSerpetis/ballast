import { useEffect, useRef, useState } from 'react';
import {
  api,
  categoryColor,
  formatBytes,
  formatCount,
  formatRelative,
  isNotFound,
  type FilterResultDto,
  type FilterQuery,
  type StatsDto,
} from './api';
import { AddToQueueButton, ProtectedLock, RiskBadge, toQueueItem } from './QueueBits';
import { ContextMenu, revealItems, useContextMenu } from './ContextMenu';
import { useWindowedRows } from './useWindowedRows';
import { useResizableColumns } from './useResizableColumns';
import PathCell from './PathCell';

const FILTER_COLUMNS = [
  { key: 'name', label: 'Path', defaultWidth: 360, minWidth: 60 },
  { key: 'risk', label: 'Risk', defaultWidth: 56, minWidth: 36 },
  { key: 'size', label: 'Size', defaultWidth: 80, minWidth: 48 },
  { key: 'mod', label: 'Modified', defaultWidth: 96, minWidth: 56 },
  { key: 'action', label: 'Actions', defaultWidth: 80, minWidth: 76 },
];

/**
 * Filters tab (slice 22): extension multi-select chips (from the scan's top extensions),
 * size range (MB) and modified range (dates) → server-side NodeFilter query with bounded
 * result rows. The filter itself lives in Core; the client only builds URL parameters.
 * Slice 23: every result row carries a risk badge and [+] (lock for protected rows).
 */
export default function FiltersTab(props: { scanId: string; onQueued: () => void }) {
  const { scanId, onQueued } = props;
  const { menu, close, rowProps, triggerProps } = useContextMenu();
  const [stats, setStats] = useState<StatsDto | 'gone' | 'error' | null>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [minSizeMb, setMinSizeMb] = useState('');
  const [maxSizeMb, setMaxSizeMb] = useState('');
  const [after, setAfter] = useState('');
  const [before, setBefore] = useState('');
  const [result, setResult] = useState<FilterResultDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const listRef = useRef<HTMLDivElement | null>(null);
  const { gridStyle, handleProps } = useResizableColumns('filters', FILTER_COLUMNS);
  const ROW_H = 32;
  const resultRows = result?.rows ?? [];
  const { start, end, topOffset, totalHeight, onScroll } = useWindowedRows({
    count: resultRows.length,
    rowHeight: ROW_H,
    scrollRef: listRef,
    resetKey: result,
  });
  useEffect(() => {
    api
      .stats(scanId)
      .then(setStats)
      .catch((e: unknown) => setStats(isNotFound(e) ? 'gone' : 'error'));
  }, [scanId]);

  const run = (q: FilterQuery) => {
    setError(null);
    api
      .filter(scanId, q)
      .then((r) => setResult(r))
      .catch((e: unknown) => {
        setResult(null);
        setError(isNotFound(e) ? 'gone' : e instanceof Error ? e.message : String(e));
      });
  };

  const apply = () => {
    const num = (s: string) => (s.trim().length === 0 || Number.isNaN(Number(s)) ? null : Number(s));
    run({
      extensions: [...selected],
      minSizeMb: num(minSizeMb),
      maxSizeMb: num(maxSizeMb),
      after: after || null,
      before: before || null,
    });
  };

  const toggle = (ext: string) => {
    setSelected((prev) => {
      const next = new Set(prev);
      if (next.has(ext)) next.delete(ext);
      else next.add(ext);
      return next;
    });
  };

  const isBlank =
    selected.size === 0 && minSizeMb.trim() === '' && maxSizeMb.trim() === '' && after === '' && before === '';

  return (
    <div className="filters-tab">
      <h2>Extensions</h2>
      {stats === 'gone' ? (
        <p className="empty">
          These results are no longer in memory (the host restarted or the scan tree was evicted) — rescan from the
          sidebar history.
        </p>
      ) : stats === 'error' ? (
        <p className="empty">Could not load extensions.</p>
      ) : stats === null ? (
        <p className="empty">Loading extensions…</p>
      ) : stats.topExtensions.length === 0 ? (
        <p className="empty">No files with known extensions in this scan.</p>
      ) : (
        <div className="chip-row" role="group" aria-label="Extension filter">
          {stats.topExtensions.map((e) => (
            <button
              key={e.extension}
              className={`chip ${selected.has(e.extension) ? 'on' : ''}`}
              onClick={() => toggle(e.extension)}
              aria-pressed={selected.has(e.extension)}
            >
              <span className="dot" style={{ background: categoryColor(e.category) }} aria-hidden="true" />
              .{e.extension}
              <span className="chip-count">{formatCount(e.fileCount)}</span>
            </button>
          ))}
        </div>
      )}

      <h2>Size (MB)</h2>
      <div className="selector-row">
        <label>
          Min <input type="number" min="0" value={minSizeMb} onChange={(e) => setMinSizeMb(e.target.value)} />
        </label>
        <label>
          Max <input type="number" min="0" value={maxSizeMb} onChange={(e) => setMaxSizeMb(e.target.value)} />
        </label>
      </div>

      <h2>Modified</h2>
      <div className="selector-row">
        <label>
          After <input type="date" value={after} onChange={(e) => setAfter(e.target.value)} />
        </label>
        <label>
          Before <input type="date" value={before} onChange={(e) => setBefore(e.target.value)} />
        </label>
      </div>

      <div className="selector-row">
        <button className="primary" onClick={apply} disabled={isBlank}>
          Apply filter
        </button>
        {!isBlank && (
          <button
            className="ghost"
            onClick={() => {
              setSelected(new Set());
              setMinSizeMb('');
              setMaxSizeMb('');
              setAfter('');
              setBefore('');
              setResult(null);
              setError(null);
            }}
          >
            Reset
          </button>
        )}
      </div>

      {error && (
        <p className="empty" role="alert">
          {error === 'gone'
            ? 'These results are no longer in memory (the host restarted or the scan tree was evicted) — rescan from the sidebar history.'
            : `Filter failed: ${error}`}
        </p>
      )}

      {result !== null && (
        <>
          <p className="muted">
            {formatCount(result.matchedCount)} matches · {formatBytes(result.matchedBytes)}
            {result.truncated && <> — showing the largest {formatCount(result.rows.length)}</>}
          </p>
          {result.rows.length === 0 ? (
            <p className="empty">Nothing matches this filter.</p>
          ) : (
            <div className="result-table" style={gridStyle}>
              <div className="result-head" style={gridStyle}>
                <span className="col-name">
                  <span className="col-label">Path</span>
                  <span {...handleProps(0, 'Path')} />
                </span>
                <span className="col-risk">
                  <span className="col-label">Risk</span>
                  <span {...handleProps(1, 'Risk')} />
                </span>
                <span className="col-size">
                  <span className="col-label">Size</span>
                  <span {...handleProps(2, 'Size')} />
                </span>
                <span className="col-mod">
                  <span className="col-label">Modified</span>
                  <span {...handleProps(3, 'Modified')} />
                </span>
                <span className="col-action" aria-label="Actions" />
              </div>
              <div className="windowed-body" ref={listRef} onScroll={onScroll}>
                <div style={{ height: totalHeight, position: 'relative' }}>
                  <div style={{ position: 'absolute', top: topOffset, left: 0, right: 0 }}>
                    {resultRows.slice(start, end).map((r) => (
                      <div
                        key={r.path}
                        className={`result-row ${r.isDirectory ? 'dir' : 'file'}`}
                        title={r.path}
                        style={{ height: ROW_H, ...gridStyle }}
                        tabIndex={0}
                        {...rowProps(revealItems(r.path, r.isDirectory))}
                      >
                        <span className="col-name">
                          {r.category !== '' && (
                            <span className="dot" style={{ background: categoryColor(r.category) }} aria-hidden="true" />
                          )}
                          <PathCell path={r.path} />
                          {r.isReparsePoint && <span className="badge link">link</span>}
                          {r.isDirectory && <span className="badge muted">folder</span>}
                        </span>
                        <span className="col-risk">
                          <RiskBadge risk="review" />
                        </span>
                        <span className="col-size">{formatBytes(r.size)}</span>
                        <span className="col-mod">{formatRelative(r.modifiedUtc)}</span>
                        <span className="col-action">
                          {r.isProtected ? (
                            <ProtectedLock />
                          ) : (
                            <AddToQueueButton items={[toQueueItem(r, scanId)]} onQueued={onQueued} />
                          )}
                          <button
                            type="button"
                            className="row-menu-btn"
                            aria-label={`Actions for ${r.name}`}
                            title="Actions"
                            {...triggerProps(revealItems(r.path, r.isDirectory))}
                          >
                            ⋯
                          </button>
                        </span>
                      </div>
                    ))}
                  </div>
                </div>
              </div>
            </div>
          )}
        </>
      )}
      {result === null && !error && <p className="empty">Set a filter and press “Apply filter”.</p>}
      <ContextMenu menu={menu} onClose={close} />
    </div>
  );
}

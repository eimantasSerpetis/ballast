import { useEffect, useRef, useState } from 'react';
import {
  api,
  categoryColor,
  formatBytes,
  formatCount,
  formatRelative,
  isNotFound,
  type LargestDto,
  type StatsDto,
} from './api';
import { AddToQueueButton, ProtectedLock, RiskBadge, toQueueItem } from './QueueBits';
import { ContextMenu, revealItems, useContextMenu } from './ContextMenu';
import { useWindowedRows } from './useWindowedRows';
import { useResizableColumns } from './useResizableColumns';
import PathCell from './PathCell';

/**
 * Stats tab (slice 22): totals row, extension-category distribution bars with category
 * color dots, and top-N largest files/folders via a server-side selector (cap 1000,
 * decision 58). All queries run server-side over the retained tree.
 */

const TOP_OPTIONS = [25, 50, 100, 250, 500, 1000];
const STATS_COLUMNS = [
  { key: 'name', label: 'Path', defaultWidth: 360, minWidth: 60 },
  { key: 'risk', label: 'Risk', defaultWidth: 56, minWidth: 36 },
  { key: 'size', label: 'Size', defaultWidth: 80, minWidth: 48 },
  { key: 'mod', label: 'Modified', defaultWidth: 96, minWidth: 56 },
  { key: 'action', label: 'Actions', defaultWidth: 80, minWidth: 76 },
];

export default function StatsTab(props: { scanId: string; onQueued: () => void }) {
  const { scanId, onQueued } = props;
  const { menu, close, rowProps, triggerProps } = useContextMenu();
  const [stats, setStats] = useState<StatsDto | null>(null);
  const [statsError, setStatsError] = useState<string | null>(null);
  const [kind, setKind] = useState<'file' | 'folder'>('file');
  const [top, setTop] = useState(100);
  const [largest, setLargest] = useState<LargestDto | null>(null);
  const listRef = useRef<HTMLDivElement | null>(null);
  const { gridStyle, handleProps } = useResizableColumns('stats', STATS_COLUMNS);
  const ROW_H = 32;
  const largestRows = largest?.rows ?? [];
  const { start, end, topOffset, totalHeight, onScroll } = useWindowedRows({
    count: largestRows.length,
    rowHeight: ROW_H,
    scrollRef: listRef,
    resetKey: `${scanId}|${kind}|${top}`,
  });

  useEffect(() => {
    setStats(null);
    api
      .stats(scanId)
      .then(setStats)
      .catch((e: unknown) => setStatsError(isNotFound(e) ? 'gone' : 'error'));
  }, [scanId]);

  useEffect(() => {
    setLargest(null);
    api
      .largest(scanId, kind, top)
      .then(setLargest)
      .catch(() => setLargest(null));
  }, [scanId, kind, top]);

  if (statsError !== null)
    return (
      <p className="empty">
        {statsError === 'gone'
          ? 'These results are no longer in memory (the host restarted or the scan tree was evicted) — rescan from the sidebar history.'
          : 'Could not load the scan statistics.'}
      </p>
    );
  if (!stats) return <p className="empty">Loading…</p>;

  const totalBytes = Math.max(1, stats.totalBytes);

  return (
    <div className="stats-tab">
      <div className="stat-row" role="list" aria-label="Scan totals">
        <span role="listitem">{formatBytes(stats.totalBytes)}</span>
        <span role="listitem">{formatCount(stats.files)} files</span>
        <span role="listitem">{formatCount(stats.folders)} folders</span>
        {stats.reparsePoints > 0 && <span role="listitem">{formatCount(stats.reparsePoints)} links</span>}
        {stats.errors > 0 && (
          <span role="listitem" className="badge skipped">
            ⚠ {formatCount(stats.errors)} skipped
          </span>
        )}
      </div>

      <h2>By file type</h2>
      <div className="cat-bars">
        {stats.categories
          .filter((c) => c.bytes > 0)
          .map((c) => (
            <div key={c.category} className="cat-bar-row">
              <span className="dot" style={{ background: categoryColor(c.category) }} aria-hidden="true" />
              <span className="cat-label">{c.category}</span>
              <span className="cat-bar-track">
                <span
                  className="cat-bar"
                  style={{ width: `${(100 * c.bytes) / totalBytes}%`, background: categoryColor(c.category) }}
                />
              </span>
              <span className="cat-figures">
                {formatBytes(c.bytes)} · {formatCount(c.fileCount)} files
              </span>
            </div>
          ))}
      </div>

      <h2>
        Largest {kind === 'file' ? 'files' : 'folders'}
        {largest && (
          <span className="muted">
            {' '}
            ({formatCount(largest.matchedCount)} {kind === 'file' ? 'files' : 'folders'},{' '}
            {formatBytes(largest.matchedBytes)} total)
          </span>
        )}
      </h2>
      <div className="selector-row">
        <label>
          Show{' '}
          <select value={top} onChange={(e) => setTop(Number(e.target.value))}>
            {TOP_OPTIONS.map((n) => (
              <option key={n} value={n}>
                {n}
              </option>
            ))}
          </select>
        </label>
        <span className="seg" role="group" aria-label="Files or folders">
          <button className={kind === 'file' ? 'active' : ''} onClick={() => setKind('file')}>
            Files
          </button>
          <button className={kind === 'folder' ? 'active' : ''} onClick={() => setKind('folder')}>
            Folders
          </button>
        </span>
      </div>

      {largest === null ? (
        <p className="empty">Loading…</p>
      ) : largest.rows.length === 0 ? (
        <p className="empty">Nothing to list.</p>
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
                {largestRows.slice(start, end).map((r) => (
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
                        <AddToQueueButton
                          items={[toQueueItem(r, scanId)]}
                          onQueued={onQueued}
                        />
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
      <ContextMenu menu={menu} onClose={close} />
    </div>
  );
}

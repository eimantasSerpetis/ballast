import { useCallback, useEffect, useRef, useState } from 'react';
import {
  api,
  formatBytes,
  formatCount,
  formatRelative,
  isConfirmStale,
  samePath,
  type QueueDeleteResultDto,
  type QueueDryRunDto,
  type QueueDryRunItemDto,
  type QueueDto,
  type QueueLogEntryDto,
  type QueueResultStatus,
} from './api';
import { RiskBadge } from './QueueBits';
import { ContextMenu, revealItems, useContextMenu } from './ContextMenu';
import { useWindowedRows } from './useWindowedRows';
import { useResizableColumns } from './useResizableColumns';
import PathCell from './PathCell';

/**
 * Cleanup queue page (slice 24): cross-scan entries + the full safe-delete chain.
 * Dry-run review (quota-aware) → confirmation dialog with risk-summary totals,
 * permanent-gate items and the missing report → guarded delete (per-item or all) →
 * per-item results → undo last batch → action-log view. All destructive calls send
 * the session confirm header + confirmed=true; the server re-checks everything
 * (Brief §6). Numbers shown in the dialog come from the server's dry-run DTO —
 * never recomputed client-side.
 */

const QUEUE_COLUMNS = [
  { key: 'path', label: 'Path', defaultWidth: 340, minWidth: 60 },
  { key: 'risk', label: 'Risk', defaultWidth: 56, minWidth: 36 },
  { key: 'size', label: 'Size', defaultWidth: 76, minWidth: 48 },
  { key: 'scan', label: 'Source scan', defaultWidth: 78, minWidth: 48 },
  { key: 'added', label: 'Added', defaultWidth: 84, minWidth: 56 },
  { key: 'action', label: 'Actions', defaultWidth: 112, minWidth: 104 },
];

/** One delete/confirm target: the whole queue or a single path. */
type DialogTarget = { kind: 'all' } | { kind: 'one'; path: string };

const STATUS_LABEL: Record<QueueResultStatus, string> = {
  recycled: 'recycled',
  permanent: 'permanent',
  restored: 'restored',
  failed: 'failed',
  missing: 'missing',
};

export default function QueueView(props: { onChanged: () => void }) {
  const { onChanged } = props;
  const { menu, close, rowProps, triggerProps } = useContextMenu();
  const [queue, setQueue] = useState<QueueDto | null>(null);
  const [error, setError] = useState(false);
  const [busy, setBusy] = useState(false);
  const [dryRun, setDryRun] = useState<QueueDryRunDto | null>(null);
  const [dialog, setDialog] = useState<DialogTarget | null>(null);
  const [permanentChecked, setPermanentChecked] = useState(false);
  const [results, setResults] = useState<QueueDeleteResultDto | null>(null);
  const [resultsKind, setResultsKind] = useState<'delete' | 'undo'>('delete');
  const [log, setLog] = useState<QueueLogEntryDto[] | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [reloadRequired, setReloadRequired] = useState(false);
  const listRef = useRef<HTMLDivElement | null>(null);
  const { gridStyle, handleProps } = useResizableColumns('queue', QUEUE_COLUMNS);
  const QUEUE_ROW_H = 38;
  const queueEntries = queue?.entries ?? [];
  const { start, end, topOffset, totalHeight, onScroll } = useWindowedRows({
    count: queueEntries.length,
    rowHeight: QUEUE_ROW_H,
    scrollRef: listRef,
    resetKey: queue?.count ?? 0,
  });

  const load = useCallback(() => {
    api
      .queue()
      .then(setQueue)
      .catch(() => setError(true));
  }, []);

  useEffect(load, [load]);

  const reportError = (e: unknown) => {
    setActionError(String(e instanceof Error ? e.message : e));
    setReloadRequired(isConfirmStale(e));
  };

  const clearError = () => {
    setActionError(null);
    setReloadRequired(false);
  };

  const remove = (path: string) => {
    if (busy) return;
    setBusy(true);
    api
      .queueRemove([path])
      .then(() => {
        setQueue(null);
        load();
        onChanged();
      })
      .catch(() => setError(true))
      .finally(() => setBusy(false));
  };

  const clearAll = () => {
    if (busy || !queue || queue.count === 0) return;
    setBusy(true);
    api
      .queueClear()
      .then(() => {
        setQueue({ count: 0, entries: [] });
        onChanged();
      })
      .catch(() => setError(true))
      .finally(() => setBusy(false));
  };

  /** Fresh dry-run, then open the confirmation dialog over its server-computed numbers. */
  const openConfirm = (target: DialogTarget) => {
    if (busy) return;
    setBusy(true);
    setPermanentChecked(false);
    clearError();
    api
      .queueDryRun()
      .then((review) => {
        setDryRun(review);
        setDialog(target);
      })
      .catch(reportError)
      .finally(() => setBusy(false));
  };

  const runReview = () => {
    if (busy) return;
    setBusy(true);
    clearError();
    api
      .queueDryRun()
      .then((review) => setDryRun(review))
      .catch(reportError)
      .finally(() => setBusy(false));
  };

  /** The rows the dialog shows: the whole dry-run, or only the one path (same server DTO). */
  const dialogRows = (review: QueueDryRunDto, target: DialogTarget) => {
    if (target.kind === 'all') return review;
    const keep = (i: QueueDryRunItemDto) => samePath(i.path, target.path);
    return {
      ...review,
      totals: {
        ...review.totals,
        totalCount: review.trashItems.filter(keep).length
          + review.permanentItems.filter(keep).length
          + review.missingItems.filter(keep).length,
        totalBytes:
          review.trashItems.filter(keep).reduce((s, i) => s + i.bytes, 0)
          + review.permanentItems.filter(keep).reduce((s, i) => s + i.bytes, 0)
          + review.missingItems.filter(keep).reduce((s, i) => s + i.bytes, 0),
      },
      trashItems: review.trashItems.filter(keep),
      permanentItems: review.permanentItems.filter(keep),
      missingItems: review.missingItems.filter(keep),
    };
  };

  const confirmDelete = (permanent: boolean) => {
    if (busy || dialog === null) return;
    setBusy(true);
    clearError();
    const call =
      dialog.kind === 'all'
        ? api.queueDeleteAll(permanent)
        : api.queueDelete([dialog.path], permanent);
    call
      .then((result) => {
        setDialog(null);
        setResultsKind('delete');
        setResults(result);
        setQueue(null);
        load();
        onChanged();
      })
      .catch(reportError)
      .finally(() => setBusy(false));
  };

  const undo = () => {
    if (busy) return;
    setBusy(true);
    clearError();
    api
      .queueUndo()
      .then((result) => {
        setResultsKind('undo');
        setResults(result);
        setQueue(null);
        load();
      })
      .catch(reportError)
      .finally(() => setBusy(false));
  };

  const openLog = () => {
    if (busy) return;
    setBusy(true);
    clearError();
    api
      .queueLog()
      .then(setLog)
      .catch(reportError)
      .finally(() => setBusy(false));
  };

  if (error)
    return (
      <div className="queue-page">
        <h1>Queue</h1>
        <p className="empty" role="alert">
          Could not load the cleanup queue.
        </p>
      </div>
    );

  if (queue === null)
    return (
      <div className="queue-page">
        <h1>Queue</h1>
        <p className="empty">Loading…</p>
      </div>
    );

  return (
    <div className="queue-page">
      <div className="results-head">
        <div className="results-summary">
          <h1>Queue</h1>
          <p>
            {formatCount(queue.count)} item{queue.count === 1 ? '' : 's'} queued
            {queue.count > 0 && <> · {formatBytes(queue.entries.reduce((sum, e) => sum + e.bytes, 0))}</>} · collected
            from all scans
          </p>
        </div>
        <div className="queue-actions">
          <button onClick={openLog} disabled={busy}>
            Open log
          </button>
          <button onClick={clearAll} disabled={busy || queue.count === 0} title="Remove all entries from the queue (deletes nothing)">
            Clear all
          </button>
          <button
            className="danger"
            onClick={() => openConfirm({ kind: 'all' })}
            disabled={busy || queue.count === 0}
          >
            Delete all…
          </button>
        </div>
      </div>

      {actionError && (
        <p className="queue-error" role="alert">
          {actionError}
          {reloadRequired && (
            <button type="button" onClick={() => window.location.reload()}>
              Reload
            </button>
          )}
        </p>
      )}

      {results && (
        <section className="queue-results" aria-label="Deletion results">
          <h2>{resultsKind === 'undo' ? 'Undo results' : 'Deletion results'}</h2>
          {results.freedBytes > 0 && resultsKind === 'delete' && (
            <p>
              Freed {formatBytes(results.freedBytes)}.
            </p>
          )}
          {results.results.length === 0 && (
            <p className="empty">
              {resultsKind === 'undo'
                ? 'Nothing to undo — the last delete batch is kept only in memory and a restart clears it.'
                : 'Nothing to do.'}
            </p>
          )}
          {results.results.length > 0 && (
            <ResultCounts results={results.results} />
          )}
          {resultsKind === 'delete' && (
            <>
              <button className="primary" onClick={undo} disabled={busy || !results.canUndo}>
                Undo last batch
              </button>
              <p className="queue-review-hint">“Undo last batch” is available only until the app restarts.</p>
            </>
          )}
        </section>
      )}

      {queue.count === 0 ? (
        <p className="empty">
          Nothing queued yet. Add items from Suggestions (checkbox + “Add checked”), Stats or Filters rows, or the
          scan tree with [+] — the queue survives host restarts.
        </p>
      ) : (
        <>
          <div className="result-table queue-table" style={gridStyle}>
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
              <span className="col-scan">
                <span className="col-label">Source scan</span>
                <span {...handleProps(3, 'Source scan')} />
              </span>
              <span className="col-mod">
                <span className="col-label">Added</span>
                <span {...handleProps(4, 'Added')} />
              </span>
              <span className="col-action" aria-label="Actions" />
            </div>
            <div className="windowed-body" ref={listRef} onScroll={onScroll}>
              <div style={{ height: totalHeight, position: 'relative' }}>
                <div style={{ position: 'absolute', top: topOffset, left: 0, right: 0 }}>
                  {queueEntries.slice(start, end).map((e) => (
                    <div
                      key={e.path}
                      className={`result-row ${e.isDirectory ? 'dir' : 'file'}`}
                      title={e.path}
                      style={{ height: QUEUE_ROW_H, ...gridStyle }}
                      tabIndex={0}
                      {...rowProps(revealItems(e.path, e.isDirectory))}
                    >
                      <span className="col-name">
                        {e.isDirectory && <span className="badge muted">folder</span>}
                        <PathCell path={e.path} />
                        {e.missing && (
                          <span
                            className="badge missing"
                            title="This path no longer exists on disk (checked when the queue is listed)"
                          >
                            missing
                          </span>
                        )}
                      </span>
                      <span className="col-risk">
                        <RiskBadge risk={e.risk} />
                      </span>
                      <span className="col-size">{formatBytes(e.bytes)}</span>
                      <span className="col-scan queue-scan" title={e.sourceScanId === '' ? 'unknown' : e.sourceScanId}>
                        {e.sourceScanId === '' ? '—' : `…${e.sourceScanId.slice(-8)}`}
                      </span>
                      <span className="col-mod">{formatRelative(e.addedUtc)}</span>
                      <span className="col-action">
                        <button
                          className="queue-delete"
                          onClick={() => openConfirm({ kind: 'one', path: e.path })}
                          disabled={busy}
                          title="Delete this item (with confirmation)"
                        >
                          Delete
                        </button>
                        <button className="queue-remove" onClick={() => remove(e.path)} disabled={busy} title="Remove from queue">
                          ✕
                        </button>
                        <button
                          type="button"
                          className="row-menu-btn"
                          aria-label={`Actions for ${e.path}`}
                          title="Actions"
                          {...triggerProps(revealItems(e.path, e.isDirectory))}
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
          <div className="queue-review-bar">
            <button onClick={runReview} disabled={busy}>
              {dryRun ? 'Refresh review' : 'Dry run'}
            </button>
            <span className="queue-review-hint">
              Review shows the risk breakdown, the recycle-bin quota check and missing entries — before anything is
              deleted. “Undo last batch” is available only until the app restarts.
            </span>
          </div>
        </>
      )}

      {dryRun && (
        <section className="queue-review" aria-label="Dry-run review">
          <h2>Dry run — nothing deleted yet</h2>
          <ReviewTable review={dryRun} />
        </section>
      )}

      {dialog !== null && dryRun && (
        <ConfirmDialog
          rows={dialogRows(dryRun, dialog)}
          busy={busy}
          permanentChecked={permanentChecked}
          onPermanentChecked={setPermanentChecked}
          error={actionError}
          reloadRequired={reloadRequired}
          onCancel={() => {
            setDialog(null);
            clearError();
          }}
          onDeleteTrash={() => confirmDelete(false)}
          onDeletePermanent={() => confirmDelete(true)}
        />
      )}

      <ContextMenu menu={menu} onClose={close} />

      {log !== null && (
        <div className="dialog-overlay" role="dialog" aria-modal="true" aria-label="Action log">
          <div className="dialog dialog-wide">
            <h2>Action log (last {log.length})</h2>
            {log.length === 0 && <p className="empty">No entries yet.</p>}
            <div className="log-table">
              {log.map((entry, index) => (
                <div key={index} className={`log-row ${entry.success ? '' : 'log-failed'}`}>
                  <span>{new Date(entry.timestampUtc).toLocaleString()}</span>
                  <span className="badge muted">{entry.method}</span>
                  <span className="log-path" title={entry.fullPath}>
                    {entry.fullPath}
                  </span>
                  <span>{entry.success ? 'ok' : `failed: ${entry.error ?? 'unknown'}`}</span>
                </div>
              ))}
            </div>
            <div className="dialog-actions">
              <button onClick={() => setLog(null)}>Close</button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

/** Per-item delete/undo results collapse to counts; only failures stay listed (slice 31). */
function ResultCounts({ results }: { results: QueueDeleteResultDto['results'] }) {
  const counts = new Map<QueueResultStatus, number>();
  for (const r of results) counts.set(r.status, (counts.get(r.status) ?? 0) + 1);
  const failures = results.filter((r) => r.status === 'failed');
  const order: QueueResultStatus[] = ['recycled', 'permanent', 'restored', 'failed', 'missing'];
  return (
    <>
      <p className="result-counts">
        {order
          .filter((status) => (counts.get(status) ?? 0) > 0)
          .map((status) => (
            <span key={status} className={`badge status-${status}`}>
              {formatCount(counts.get(status) ?? 0)} {STATUS_LABEL[status]}
            </span>
          ))}
      </p>
      {failures.length > 0 && (
        <div className="result-failures">
          <h3>Failures ({failures.length})</h3>
          <ul className="queue-path-list">
            {failures.map((r) => (
              <li key={`${r.path}-${r.status}`} title={r.path}>
                <span className="fail-path">{r.path}</span>
                <span className="queue-reason">{r.error ?? 'unknown error'}</span>
              </li>
            ))}
          </ul>
        </div>
      )}
    </>
  );
}

function ReviewTable(props: { review: QueueDryRunDto }) {
  const { review } = props;
  const t = review.totals;
  return (
    <>
      <p className="queue-totals">
        {formatCount(t.totalCount)} item{t.totalCount === 1 ? '' : 's'}, {formatBytes(t.totalBytes)} — safe:{' '}
        {formatCount(t.safeCount)} ({formatBytes(t.safeBytes)}), review: {formatCount(t.reviewCount)} (
        {formatBytes(t.reviewBytes)}), risky: {formatCount(t.riskyCount)} ({formatBytes(t.riskyBytes)})
      </p>
      {review.missingItems.length > 0 && (
        <div className="queue-section queue-missing">
          <h3>Missing ({review.missingItems.length})</h3>
          <p>
            These paths no longer exist on disk. They will be reported as missing, not fatal — the rest of the batch
            proceeds.
          </p>
          <PathList items={review.missingItems} />
        </div>
      )}
      <div className="queue-section">
        <h3>To recycle bin ({review.trashItems.length})</h3>
        {review.trashItems.length === 0 ? (
          <p className="empty">No items fit the recycle-bin quota.</p>
        ) : (
          <PathList items={review.trashItems} />
        )}
      </div>
      {review.permanentItems.length > 0 && (
        <div className="queue-section queue-permanent">
          <h3>Permanent gate ({review.permanentItems.length})</h3>
          <p className="queue-warning">
            These items do not fit in the recycle bin. If confirmed, they are PERMANENTLY deleted and cannot be undone.
          </p>
          <PathList items={review.permanentItems} showReason />
        </div>
      )}
    </>
  );
}

function PathList(props: { items: QueueDryRunItemDto[]; showReason?: boolean }) {
  return (
    <ul className="queue-path-list">
      {props.items.map((i) => (
        <li key={i.path}>
          <RiskBadge risk={i.risk} /> <span title={i.path}>{i.path}</span> · {formatBytes(i.bytes)}
          {props.showReason && i.reason && <span className="queue-reason">{i.reason}</span>}
        </li>
      ))}
    </ul>
  );
}

function ConfirmDialog(props: {
  rows: QueueDryRunDto;
  busy: boolean;
  permanentChecked: boolean;
  onPermanentChecked: (checked: boolean) => void;
  error: string | null;
  reloadRequired: boolean;
  onCancel: () => void;
  onDeleteTrash: () => void;
  onDeletePermanent: () => void;
}) {
  const {
    rows,
    busy,
    permanentChecked,
    onPermanentChecked,
    error,
    reloadRequired,
    onCancel,
    onDeleteTrash,
    onDeletePermanent,
  } = props;
  const t = rows.totals;
  return (
    <div className="dialog-overlay" role="dialog" aria-modal="true" aria-label="Confirm deletion">
      <div className="dialog dialog-wide">
        <h2>Confirm deletion</h2>
        <p className="confirm-count">
          {formatCount(t.totalCount)} item{t.totalCount === 1 ? '' : 's'}
          <span className="confirm-count-size"> · {formatBytes(t.totalBytes)}</span>
        </p>
        <p className="queue-totals">
          safe: {formatCount(t.safeCount)} ({formatBytes(t.safeBytes)}), review: {formatCount(t.reviewCount)} (
          {formatBytes(t.reviewBytes)}), risky: {formatCount(t.riskyCount)} ({formatBytes(t.riskyBytes)})
        </p>
        {rows.missingItems.length > 0 && (
          <div className="queue-section queue-missing">
            <h3>Missing ({rows.missingItems.length})</h3>
            <p>Already gone from disk — reported as missing, the rest of the batch proceeds.</p>
            <PathList items={rows.missingItems} />
          </div>
        )}
        {rows.trashItems.length > 0 && (
          <div className="queue-section">
            <h3>To recycle bin ({rows.trashItems.length})</h3>
            <p>Restorable via “Undo last batch” until the app restarts.</p>
            <PathList items={rows.trashItems} />
          </div>
        )}
        {rows.permanentItems.length > 0 && (
          <div className="queue-section queue-permanent">
            <h3>Permanent gate ({rows.permanentItems.length})</h3>
            <p className="queue-warning">
              These items do not fit in the recycle bin. They are PERMANENTLY deleted and cannot be undone.
            </p>
            <PathList items={rows.permanentItems} showReason />
            <label className="queue-perm-confirm">
              <input
                type="checkbox"
                checked={permanentChecked}
                onChange={(e) => onPermanentChecked(e.target.checked)}
              />
              I understand these {rows.permanentItems.length} item
              {rows.permanentItems.length === 1 ? ' is' : 's are'} permanently deleted
            </label>
          </div>
        )}
        {error !== null && (
          <p className="queue-error" role="alert">
            {error}
            {reloadRequired && (
              <button type="button" onClick={() => window.location.reload()}>
                Reload
              </button>
            )}
          </p>
        )}
        <div className="dialog-actions">
          <button onClick={onCancel} disabled={busy}>
            Cancel
          </button>
          <button className="danger" onClick={onDeleteTrash} disabled={busy || rows.trashItems.length === 0}>
            Move {rows.trashItems.length} to recycle bin
          </button>
          {rows.permanentItems.length > 0 && (
            <button
              className="danger"
              onClick={onDeletePermanent}
              disabled={busy || !permanentChecked}
              title="Requires the explicit checkbox above"
            >
              Delete {rows.permanentItems.length} permanently
            </button>
          )}
        </div>
      </div>
    </div>
  );
}

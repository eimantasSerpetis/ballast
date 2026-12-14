import { useCallback, useEffect, useState } from 'react';
import { api, formatBytes, formatCount, formatRelative, type QueueDto } from './api';
import { RiskBadge } from './QueueBits';

/**
 * Cleanup queue page (slice 23): cross-scan entries collected from multiple scans —
 * path, size (at add time), risk badge, source scan, missing badge. Per-item
 * [Remove], [Clear all], and a live count via the sidebar badge. Nothing here
 * deletes anything on disk — deletion is slice 24; the queue only manages entries.
 */
export default function QueueView(props: { onChanged: () => void }) {
  const { onChanged } = props;
  const [queue, setQueue] = useState<QueueDto | null>(null);
  const [error, setError] = useState(false);
  const [busy, setBusy] = useState(false);

  const load = useCallback(() => {
    api
      .queue()
      .then(setQueue)
      .catch(() => setError(true));
  }, []);

  useEffect(load, [load]);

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
        <button className="danger" onClick={clearAll} disabled={busy || queue.count === 0}>
          Clear all
        </button>
      </div>

      {queue.count === 0 ? (
        <p className="empty">
          Nothing queued yet. Add items from Suggestions (checkbox + “Add checked”), Stats or Filters rows, or the
          scan tree with [+] — the queue survives host restarts.
        </p>
      ) : (
        <div className="result-table queue-table">
          <div className="result-head">
            <span className="col-name">Path</span>
            <span className="col-risk">Risk</span>
            <span className="col-size">Size</span>
            <span className="col-scan">Source scan</span>
            <span className="col-mod">Added</span>
            <span className="col-action" aria-label="Actions" />
          </div>
          {queue.entries.map((e) => (
            <div key={e.path} className={`result-row ${e.isDirectory ? 'dir' : 'file'}`} title={e.path}>
              <span className="col-name">
                {e.isDirectory && <span className="badge muted">folder</span>}
                <span className="queue-path">{e.path}</span>
                {e.missing && (
                  <span className="badge missing" title="This path no longer exists on disk (checked when the queue is listed)">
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
                <button className="queue-remove" onClick={() => remove(e.path)} disabled={busy} title="Remove from queue">
                  ✕
                </button>
              </span>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
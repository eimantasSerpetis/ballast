import { useEffect, useState } from 'react';
import { api, formatBytes, formatCount, isNotFound, type SuggestionsDto } from './api';

/**
 * Suggestions tab (slice 22): rule-engine output grouped by rule, risk badges
 * (safe/review/risky), rendered "why" explanation, group totals. Everything is
 * unchecked by default (decision 12); the [+] add-to-queue button and per-item
 * checkboxes arrive with slice 23 — nothing interactive is rendered yet.
 */
export default function SuggestionsTab(props: { scanId: string }) {
  const { scanId } = props;
  const [data, setData] = useState<SuggestionsDto | null>(null);
  const [error, setError] = useState<'gone' | 'error' | null>(null);

  useEffect(() => {
    setData(null);
    api
      .suggestions(scanId)
      .then(setData)
      .catch((e: unknown) => setError(isNotFound(e) ? 'gone' : 'error'));
  }, [scanId]);

  if (error !== null)
    return (
      <p className="empty">
        {error === 'gone'
          ? 'These results are no longer in memory (the host restarted or the scan tree was evicted) — rescan from the sidebar history.'
          : 'Could not load suggestions.'}
      </p>
    );
  if (!data) return <p className="empty">Loading…</p>;
  if (data.groups.length === 0) {
    return (
      <p className="empty">
        No cleanup suggestions for this scan — the built-in rules found nothing to flag.
      </p>
    );
  }

  return (
    <div className="suggestions-tab">
      <p className="muted">
        {formatCount(data.groups.length)} rule{data.groups.length === 1 ? '' : 's'} matched ·{' '}
        {formatBytes(data.totalBytes)} total. Nothing is selected — review each group before adding to the queue
        (arriving in an upcoming slice).
      </p>
      {data.groups.map((g) => (
        <section key={g.ruleId} className={`suggestion-group risk-${g.risk}`}>
          <header className="suggestion-head">
            <span className={`badge risk-${g.risk}`}>{g.risk === 'safe' ? 'Safe' : g.risk === 'review' ? 'Review' : 'Risky'}</span>
            <span className="suggestion-title">{g.description}</span>
            <span className="suggestion-total">
              {formatCount(g.items.length)} item{g.items.length === 1 ? '' : 's'} · {formatBytes(g.totalBytes)}
            </span>
          </header>
          <p className="suggestion-why muted">{g.explanation}</p>
          <ul className="suggestion-items">
            {g.items.map((item) => (
              <li key={item.path} title={item.path}>
                <span className="suggestion-path">
                  {item.isDirectory && <span className="badge muted">folder</span>}
                  {item.path}
                </span>
                <span className="suggestion-meta">
                  {formatBytes(item.bytes)}
                  {item.evidenceCount > 1 && <> · {formatCount(item.evidenceCount)} files inside</>}
                </span>
              </li>
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}

import { useEffect, useState } from 'react';
import { api, formatBytes, formatCount, isNotFound, type SuggestionGroupDto, type SuggestionsDto } from './api';
import { AddToQueueButton, ProtectedLock, RiskBadge, toQueueItem } from './QueueBits';

/**
 * Suggestions tab (slice 22, queue wiring from slice 23): rule-engine output grouped
 * by rule with risk badges and a rendered "why" explanation. Every item is unchecked
 * by default (decision 12); [Add checked] per group queues the checked items with the
 * rule's risk level — risk travels with the entry at add time. Protected items show a
 * lock glyph and cannot be queued.
 */
export default function SuggestionsTab(props: { scanId: string; onQueued: () => void }) {
  const { scanId, onQueued } = props;
  const [data, setData] = useState<SuggestionsDto | null>(null);
  const [error, setError] = useState<'gone' | 'error' | null>(null);
  /** Checked item paths per group (all unchecked by default — decision 12). */
  const [checked, setChecked] = useState<Record<string, Set<string>>>({});

  useEffect(() => {
    setData(null);
    api
      .suggestions(scanId)
      .then(setData)
      .catch((e: unknown) => setError(isNotFound(e) ? 'gone' : 'error'));
  }, [scanId]);

  const toggleItem = (ruleId: string, path: string) => {
    setChecked((prev) => {
      const forGroup = new Set(prev[ruleId] ?? []);
      if (forGroup.has(path)) {
        forGroup.delete(path);
      } else {
        forGroup.add(path);
      }
      return { ...prev, [ruleId]: forGroup };
    });
  };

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
        {formatBytes(data.totalBytes)} total. Nothing is selected — check items and press “Add checked” to queue them.
      </p>
      {data.groups.map((g) => (
        <SuggestionGroup
          key={g.ruleId}
          group={g}
          scanId={scanId}
          checked={checked[g.ruleId]}
          onToggle={toggleItem}
          onClear={() => setChecked((prev) => ({ ...prev, [g.ruleId]: new Set<string>() }))}
          onQueued={onQueued}
        />
      ))}
    </div>
  );
}

function SuggestionGroup(props: {
  group: SuggestionGroupDto;
  scanId: string;
  checked: Set<string> | undefined;
  onToggle: (ruleId: string, path: string) => void;
  onClear: () => void;
  onQueued: () => void;
}) {
  const { group: g, scanId, checked, onToggle, onClear, onQueued } = props;
  const selected = checked ?? new Set<string>();
  const queueable = g.items.filter((i) => !i.isProtected);
  const selectedCount = queueable.filter((i) => selected.has(i.path)).length;
  const selectedBytes = queueable.filter((i) => selected.has(i.path)).reduce((sum, i) => sum + i.bytes, 0);

  return (
    <section className={`suggestion-group risk-${g.risk}`}>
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
            {item.isProtected ? (
              <ProtectedLock />
            ) : (
              <label className="item-check">
                <input
                  type="checkbox"
                  checked={selected.has(item.path)}
                  onChange={() => onToggle(g.ruleId, item.path)}
                  aria-label={`Queue ${item.path}`}
                />
              </label>
            )}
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
      <footer className="suggestion-foot">
        <span className="muted">
          {selectedCount > 0
            ? `${selectedCount} checked · ${formatBytes(selectedBytes)} · risk `
            : 'Check items to add them · risk '}
        </span>
        <RiskBadge risk={g.risk} />
        <AddToQueueButton
          label={selectedCount > 0 ? `Add checked (${selectedCount})` : 'Add checked'}
          items={queueable.filter((i) => selected.has(i.path)).map((i) => toQueueItem({ path: i.path, isDirectory: i.isDirectory, size: i.bytes }, scanId, g.risk))}
          onQueued={() => {
            // Fire before unchecking so a throwing handler keeps the selection (decision 40).
            onQueued();
            onClear();
          }}
        />
      </footer>
    </section>
  );
}
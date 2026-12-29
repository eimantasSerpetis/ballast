import { useEffect, useMemo, useState } from 'react';
import { api, formatBytes, formatCount, isNotFound, type SuggestionGroupDto, type SuggestionsDto } from './api';
import { AddToQueueButton, ProtectedLock, RiskBadge, toQueueItem } from './QueueBits';

/**
 * Suggestions tab (slice 22, queue wiring from slice 23, slice 29 restructure):
 * rule-engine output split into three visually separated risk sections (Safe /
 * Review / Risky). Each section header carries the risk badge plus item/bytes totals;
 * each rule group has its header row (badge, count, total, [Add checked]) at the top
 * with explanation and items below. Groups sort by total bytes desc and items by
 * bytes desc (client-side — DTOs unchanged). Every item is unchecked by default
 * (decision 12); [Add checked] queues the checked items with the rule's risk level.
 * Protected items show a lock glyph and cannot be queued.
 */

const RISK_ORDER = ['safe', 'review', 'risky'] as const;
type Risk = (typeof RISK_ORDER)[number];

const RISK_LABEL: Record<Risk, string> = { safe: 'Safe', review: 'Review', risky: 'Risky' };

export default function SuggestionsTab(props: { scanId: string; onQueued: () => void }) {
  const { scanId, onQueued } = props;
  const [data, setData] = useState<SuggestionsDto | null>(null);
  const [error, setError] = useState<'gone' | 'error' | null>(null);
  /** Checked item paths per group (all unchecked by default — decision 12). */
  const [checked, setChecked] = useState<Record<string, Set<string>>>({});

  useEffect(() => {
    setData(null);
    setError(null);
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

  // Client-side ordering (slice 29): groups by total bytes desc, items by bytes desc.
  const sections = useMemo(() => {
    if (!data) return [];
    return RISK_ORDER.map((risk) => {
      const groups = data.groups
        .filter((g) => g.risk === risk)
        .map((g) => ({ ...g, items: [...g.items].sort((a, b) => b.bytes - a.bytes) }))
        .sort((a, b) => b.totalBytes - a.totalBytes);
      return {
        risk,
        groups,
        itemCount: groups.reduce((sum, g) => sum + g.items.length, 0),
        totalBytes: groups.reduce((sum, g) => sum + g.totalBytes, 0),
      };
    }).filter((s) => s.groups.length > 0);
  }, [data]);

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
      <p className="muted suggestions-intro">
        {formatCount(data.groups.length)} rule{data.groups.length === 1 ? '' : 's'} matched ·{' '}
        {formatBytes(data.totalBytes)} total. Nothing is selected — check items and press “Add checked” to queue them.
      </p>
      {sections.map((s) => (
        <section key={s.risk} className={`risk-section risk-${s.risk}`} aria-label={`${RISK_LABEL[s.risk]} suggestions`}>
          <header className="risk-section-head">
            <RiskBadge risk={s.risk} />
            <h2>{RISK_LABEL[s.risk]}</h2>
            <span className="risk-section-totals">
              {formatCount(s.itemCount)} item{s.itemCount === 1 ? '' : 's'} · {formatBytes(s.totalBytes)} ·{' '}
              {formatCount(s.groups.length)} rule{s.groups.length === 1 ? '' : 's'}
            </span>
          </header>
          {s.groups.map((g) => (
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
        </section>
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

  return (
    <section className={`suggestion-group risk-${g.risk}`}>
      <header className="suggestion-head">
        <RiskBadge risk={g.risk} />
        <span className="suggestion-title" title={g.description}>
          {g.description}
        </span>
        <span className="suggestion-total">
          {formatCount(g.items.length)} item{g.items.length === 1 ? '' : 's'} · {formatBytes(g.totalBytes)}
        </span>
        <AddToQueueButton
          label={selectedCount > 0 ? `Add checked (${selectedCount})` : 'Add checked'}
          items={queueable.filter((i) => selected.has(i.path)).map((i) => toQueueItem({ path: i.path, isDirectory: i.isDirectory, size: i.bytes }, scanId, g.risk))}
          onQueued={() => {
            // Fire before unchecking so a throwing handler keeps the selection (decision 40).
            onQueued();
            onClear();
          }}
        />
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
    </section>
  );
}

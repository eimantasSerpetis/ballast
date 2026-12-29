import { useState } from 'react';
import { formatBytes, formatCount, formatSeconds, type ScanSummaryDto } from './api';
import FiltersTab from './FiltersTab';
import StatsTab from './StatsTab';
import SuggestionsTab from './SuggestionsTab';
import TreeView from './TreeView';

/** The four result views (decision 58); slice 22 fills Stats / Filters / Suggestions. */
type Tab = 'tree' | 'stats' | 'filters' | 'suggestions';

const TABS: Array<{ id: Tab; label: string }> = [
  { id: 'tree', label: 'Tree' },
  { id: 'stats', label: 'Stats' },
  { id: 'filters', label: 'Filters' },
  { id: 'suggestions', label: 'Suggestions' },
];

/**
 * Results view (docs/ui-design.md): replaces the explorer content after a scan.
 * Summary header + tab strip; Tree is lazy per-level, Stats/Filters/Suggestions are
 * server-side queries over the retained tree (slice 22). [New scan] returns to the
 * explorer at the scanned location.
 */
export default function ResultsView(props: {
  summary: ScanSummaryDto;
  scanId: string;
  onNewScan: (rootPath: string) => void;
  onQueueChanged: () => void;
}) {
  const { summary, scanId, onNewScan, onQueueChanged } = props;
  const [tab, setTab] = useState<Tab>('tree');
  const isEmpty = summary.files === 0 && summary.directories === 0 && summary.errors === 0;

  return (
    <div className="results">
      {summary.status === 'cancelled' && (
        <p className="cancelled-note" role="status">
          This scan was cancelled — results are partial.
        </p>
      )}
      <div className="results-head">
        <div className="results-summary">
          <h1 title={summary.rootPath}>{summary.rootPath}</h1>
          <p>
            {formatBytes(summary.totalBytes)} · {formatCount(summary.files)} files ·{' '}
            {formatCount(summary.directories)} folders · {formatSeconds(summary.elapsedSeconds)}
            {summary.errors > 0 && (
              <span className="badge skipped" title="Items that could not be read were skipped">
                ⚠ {formatCount(summary.errors)} skipped
              </span>
            )}
          </p>
        </div>
        {!isEmpty && (
          <button className="primary" onClick={() => onNewScan(summary.rootPath)}>
            New scan
          </button>
        )}
      </div>

      {isEmpty ? (
        <div className="results-empty">
          <p>This folder is empty — nothing to analyze.</p>
          <button className="primary" onClick={() => onNewScan(summary.rootPath)}>
            New scan
          </button>
        </div>
      ) : (
        <>
          <div className="tabstrip" role="tablist" aria-label="Result views">
            {TABS.map((t) => (
              <button
                key={t.id}
                className={`tab ${tab === t.id ? 'active' : ''}`}
                role="tab"
                aria-selected={tab === t.id}
                onClick={() => setTab(t.id)}
              >
                {t.label}
              </button>
            ))}
          </div>

          <div className="tab-body" role="tabpanel">
            {tab === 'tree' && <TreeView scanId={scanId} root={summary.rootPath} onQueued={onQueueChanged} />}
            {tab === 'stats' && <StatsTab scanId={scanId} onQueued={onQueueChanged} />}
            {tab === 'filters' && <FiltersTab scanId={scanId} onQueued={onQueueChanged} />}
            {tab === 'suggestions' && (
              <SuggestionsTab scanId={scanId} rootPath={summary.rootPath} onQueued={onQueueChanged} />
            )}
          </div>
        </>
      )}
    </div>
  );
}

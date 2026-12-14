import { formatBytes, formatCount, formatSeconds, type ScanSummaryDto } from './api';
import TreeView from './TreeView';

/**
 * Results view (docs/ui-design.md): replaces the explorer content after a scan.
 * Summary header + tab strip; Tree tab is live (slice 21), Stats / Filters /
 * Suggestions are disabled placeholders for slice 22. [New scan] returns to the
 * explorer at the scanned location.
 */
export default function ResultsView(props: {
  summary: ScanSummaryDto;
  scanId: string;
  onNewScan: (rootPath: string) => void;
}) {
  const { summary, scanId, onNewScan } = props;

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
                {' '}
                ⚠ {formatCount(summary.errors)} skipped
              </span>
            )}
          </p>
        </div>
        <button className="primary" onClick={() => onNewScan(summary.rootPath)}>
          New scan
        </button>
      </div>

      <div className="tabstrip" role="tablist" aria-label="Result views">
        <button className="tab active" role="tab" aria-selected="true">
          Tree
        </button>
        <button className="tab" role="tab" aria-selected="false" disabled title="Coming in the next slice">
          Stats
        </button>
        <button className="tab" role="tab" aria-selected="false" disabled title="Coming in the next slice">
          Filters
        </button>
        <button className="tab" role="tab" aria-selected="false" disabled title="Coming in the next slice">
          Suggestions
        </button>
      </div>

      <div className="tab-body" role="tabpanel">
        <TreeView scanId={scanId} root={summary.rootPath} />
      </div>
    </div>
  );
}

import { useState } from 'react';
import { formatBytes, formatCount, formatSeconds, type ProgressDto } from './api';

/**
 * Bottom bar (docs/ui-design.md): [Scan this folder] becomes [Cancel] while a scan
 * runs; inline progress next to the button (determinate % for drive roots only —
 * decision 45; honest counters, ETA, current dir, skipped badge). Browsing stays
 * enabled during a scan; a refused second start (HTTP 409) surfaces as a message.
 */
export default function BottomBar(props: {
  currentPath: string;
  scanActive: boolean;
  progress: ProgressDto | null;
  driveUsedBytes: number;
  error: string | null;
  cancelling: boolean;
  onStart: (path: string) => void;
  onCancel: () => void;
}) {
  const { currentPath, scanActive, progress, driveUsedBytes, error, cancelling, onStart, onCancel } = props;
  const [showSkipped, setShowSkipped] = useState(false);

  // Determinate % only for a scanned drive root with known used-space (decision 45),
  // capped at 99 until the final snapshot.
  const percent =
    scanActive && driveUsedBytes > 0 && progress !== null
      ? Math.min(99, Math.round((progress.bytes / driveUsedBytes) * 100))
      : null;

  return (
    <footer className="bottombar">
      {scanActive ? (
        <button className="primary cancel" onClick={onCancel} disabled={cancelling}>
          {cancelling ? 'Cancelling…' : 'Cancel'}
        </button>
      ) : (
        <button className="primary" onClick={() => onStart(currentPath)}>
          Scan this folder
        </button>
      )}

      {scanActive && (
        <div className="scan-progress" role="status">
          <div className={`bar ${percent === null ? 'indeterminate' : ''}`}>
            {percent !== null && <div className="bar-fill" style={{ width: `${percent}%` }} />}
          </div>
          <div className="scan-counters">
            {percent !== null && <span className="percent">{percent}%</span>}
            {progress !== null && (
              <>
                <span>{formatCount(progress.files)} files</span>
                <span>{formatBytes(progress.bytes)}</span>
                <span>{formatSeconds(progress.elapsedSeconds)} elapsed</span>
                {progress.etaSeconds !== null && <span>~{formatSeconds(progress.etaSeconds)} left</span>}
                {progress.errors > 0 && (
                  <button
                    className={`badge skipped${showSkipped ? ' open' : ''}`}
                    aria-expanded={showSkipped}
                    onClick={() => setShowSkipped((v) => !v)}
                  >
                    ⚠ {formatCount(progress.errors)} skipped
                  </button>
                )}
              </>
            )}
          </div>
          {progress?.currentDirectory != null && <div className="current-dir">{progress.currentDirectory}</div>}
          {showSkipped && progress !== null && (
            <p className="skipped-note">
              {formatCount(progress.errors)} item(s) could not be read (access denied or in use) and were skipped.
            </p>
          )}
        </div>
      )}

      {!scanActive && error !== null && (
        <p className="error scan-error" role="alert">
          {error}
        </p>
      )}
    </footer>
  );
}

import { useEffect, useRef, useState } from 'react';
import { api, formatBytes, formatCount, formatSeconds, type ProgressDto, type ScanSummaryDto } from './api';

/**
 * Scan progress (docs/ui-design.md screen 2): honest counters, indeterminate bar
 * for folder scans, determinate % only when the target is a known drive root
 * (bytes scanned ÷ used space, capped at 99% until the final snapshot — decision 45).
 * SSE on /api/scan/progress; the EventSource is closed on the terminal "done" event.
 */
export default function ProgressView(props: {
  /** The scan session this view streams progress for (slice 20: scans are addressed by id). */
  scanId: string;
  root: string;
  /** Used bytes of the target drive when it is a drive root (from the Home cards); 0 = unknown. */
  driveUsedBytes: number;
  onDone: (summary: ScanSummaryDto) => void;
  onHome: () => void;
}) {
  const { scanId, root, driveUsedBytes, onDone, onHome } = props;
  const [progress, setProgress] = useState<ProgressDto | null>(null);
  const [streamError, setStreamError] = useState<string | null>(null);
  const [cancelling, setCancelling] = useState(false);
  const doneRef = useRef(false);

  useEffect(() => {
    const source = new EventSource(`/api/scan/${encodeURIComponent(scanId)}/progress`);
    source.addEventListener('progress', (event) => {
      setProgress(JSON.parse((event as MessageEvent<string>).data) as ProgressDto);
    });
    source.addEventListener('done', (event) => {
      doneRef.current = true;
      source.close();
      onDone(JSON.parse((event as MessageEvent<string>).data) as ScanSummaryDto);
    });
    source.onerror = () => {
      source.close();
      if (!doneRef.current) {
        setStreamError('Progress stream lost — the host may have restarted.');
      }
    };
    return () => source.close();
  }, [scanId, onDone]);

  const cancel = () => {
    setCancelling(true);
    api.cancelScan(scanId).catch(() => setCancelling(false));
  };

  // Determinate % only for a scanned drive root with known used-space (decision 45).
  const percent =
    driveUsedBytes > 0 && progress !== null
      ? Math.min(99, Math.round((progress.bytes / driveUsedBytes) * 100))
      : null;

  return (
    <main className="progress">
      <div className="progress-head">
        <h1>Scanning {root}</h1>
        <button className="danger" onClick={cancel} disabled={cancelling}>
          {cancelling ? 'Cancelling…' : 'Cancel'}
        </button>
      </div>

      {streamError !== null && (
        <>
          <p className="error" role="alert">{streamError}</p>
          <button onClick={onHome}>Back to Home</button>
        </>
      )}

      {progress !== null && (
        <>
          <div className={`bar ${percent === null ? 'indeterminate' : ''}`}>
            {percent !== null && <div className="bar-fill" style={{ width: `${percent}%` }} />}
          </div>
          {percent !== null && <p className="percent">{percent}%</p>}

          <ul className="counters">
            <li>{formatCount(progress.files)} files</li>
            <li>{formatBytes(progress.bytes)}</li>
            <li>{formatSeconds(progress.elapsedSeconds)} elapsed</li>
            {progress.filesPerSecond !== null && <li>{formatCount(Math.round(progress.filesPerSecond))} files/s</li>}
            {progress.etaSeconds !== null && <li>~{formatSeconds(progress.etaSeconds)} left</li>}
            {progress.errors > 0 && <li className="warn-text">⚠ {formatCount(progress.errors)} errors</li>}
            {progress.directoriesPending > 0 && <li>{formatCount(progress.directoriesPending)} folders pending</li>}
          </ul>

          {progress.currentDirectory !== null && (
            <p className="current-dir">current: {progress.currentDirectory}</p>
          )}
        </>
      )}

      {progress === null && streamError === null && <p>Connecting…</p>}
    </main>
  );
}

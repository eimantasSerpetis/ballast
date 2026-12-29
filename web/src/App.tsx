import { useCallback, useEffect, useRef, useState } from 'react';
import {
  api,
  samePath,
  type HistoryEntryDto,
  type ProgressDto,
  type ScanSummaryDto,
  type SessionDto,
  type TargetsDto,
} from './api';
import BottomBar from './BottomBar';
import ExplorerView from './ExplorerView';
import QueueView from './QueueView';
import ResultsView from './ResultsView';
import Sidebar from './Sidebar';
import { ToastHost } from './Toast';

type View = 'explorer' | 'results' | 'queue';

/** The one active scan the shell tracks (409 refuses any second — decision 58). */
interface ActiveScan {
  scanId: string;
  root: string;
  driveUsedBytes: number;
}

/** A finished scan whose results are shown (retained session). */
interface FinishedScan {
  scanId: string;
  summary: ScanSummaryDto;
}

/**
 * Cutover shell (docs/ui-design.md, decision 58): persistent sidebar + main view
 * (explorer / results / queue) + bottom bar. Scans run in the background while
 * browsing continues; a completed scan switches the content area to the results
 * tabs, a cancelled one returns to a clean explorer state.
 */
export default function App() {
  const [view, setView] = useState<View>('explorer');
  const [targets, setTargets] = useState<TargetsDto | null>(null);
  const [, setSessions] = useState<SessionDto[]>([]);
  const [explorerPath, setExplorerPath] = useState<string | null>(null);
  const [scan, setScan] = useState<ActiveScan | null>(null);
  const [progress, setProgress] = useState<ProgressDto | null>(null);
  const [cancelling, setCancelling] = useState(false);
  const [finished, setFinished] = useState<FinishedScan | null>(null);
  const [scanError, setScanError] = useState<string | null>(null);
  const [rescanPrompt, setRescanPrompt] = useState<HistoryEntryDto | null>(null);
  const [queueCount, setQueueCount] = useState(0);
  const doneRef = useRef(false);

  const refresh = useCallback(() => {
    api
      .targets()
      .then(setTargets)
      .catch((e: unknown) => setScanError(String(e instanceof Error ? e.message : e)));
    api.sessions().then(setSessions).catch(() => setSessions([]));
  }, []);

  /** Sidebar badge + queue-page refresh after any add/remove/clear (slice 23). */
  const refreshQueue = useCallback(() => {
    api
      .queue()
      .then((q) => setQueueCount(q.count))
      .catch(() => undefined);
  }, []);

  useEffect(refresh, [refresh]);
  useEffect(refreshQueue, [refreshQueue]);

  // Default explorer location: first drive root once targets arrive.
  useEffect(() => {
    if (explorerPath === null) {
      setExplorerPath(targets?.drives[0]?.rootPath ?? 'C:\\');
    }
  }, [targets, explorerPath]);

  // One SSE stream for the active scan; the bottom bar renders snapshots inline.
  useEffect(() => {
    if (scan === null) return undefined;
    doneRef.current = false;
    const source = new EventSource(`/api/scan/${encodeURIComponent(scan.scanId)}/progress`);
    source.addEventListener('progress', (event) => {
      setProgress(JSON.parse((event as MessageEvent<string>).data) as ProgressDto);
    });
    source.addEventListener('done', (event) => {
      doneRef.current = true;
      source.close();
      const summary = JSON.parse((event as MessageEvent<string>).data) as ScanSummaryDto;
      setScan(null);
      setProgress(null);
      setCancelling(false);
      refresh();
      if (summary.status === 'cancelled') {
        // Cancel returns to a clean explorer state (slice 21 acceptance).
        setView('explorer');
      } else if (summary.status === 'completed') {
        setFinished({ scanId: scan.scanId, summary });
        setView('results');
      } else {
        setScanError(`Scan failed: ${summary.errorMessage ?? 'unknown error'}`);
        setView('explorer');
      }
    });
    source.onerror = () => {
      source.close();
      if (!doneRef.current) {
        setScan(null);
        setProgress(null);
        setScanError('Progress stream lost — the host may have restarted.');
      }
    };
    return () => source.close();
  }, [scan, refresh]);

  const navigate = useCallback((path: string) => {
    setExplorerPath(path);
    setView('explorer');
  }, []);

  const startScan = useCallback(
    (path: string) => {
      if (scan !== null) {
        // Refused client-side; the host answers 409 regardless (one active scan).
        setScanError('A scan is already running.');
        return;
      }
      setScanError(null);
      setProgress(null);
      api
        .startScan(path)
        .then((started) => {
          const drive = targets?.drives.find((d) => samePath(d.rootPath, path));
          // Determinate % only when the target IS the drive root (decision 45).
          const isRoot = drive !== undefined && samePath(drive.rootPath, path);
          setScan({ scanId: started.scanId, root: path, driveUsedBytes: isRoot ? (drive?.usedBytes ?? 0) : 0 });
        })
        .catch((e: unknown) => {
          const message = e instanceof Error ? e.message : String(e);
          setScanError(message.includes('already running') ? 'A scan is already running.' : `Could not start scan: ${message}`);
        });
    },
    [scan, targets],
  );

  const cancelScan = useCallback(() => {
    if (scan === null) return;
    setCancelling(true);
    api.cancelScan(scan.scanId).catch(() => setCancelling(false));
  }, [scan]);

  /** History row click: reopen retained results, otherwise offer a rescan.
   *  Sessions are re-fetched first — the in-memory list can be stale after a host
   *  restart (old scanIds would make every tab request 404). */
  const openHistory = useCallback((entry: HistoryEntryDto) => {
    api.sessions()
      .then((fresh) => {
        setSessions(fresh);
        // Retained = a tree is still in memory (cancelled scans keep a partial tree).
        const match = fresh.find(
          (s) =>
            s.hasTree &&
            (s.status === 'completed' || s.status === 'cancelled') &&
            samePath(s.path, entry.path),
        );
        if (match !== undefined) {
          setFinished({
            scanId: match.scanId,
            summary: {
              status: match.status,
              rootPath: match.path,
              files: match.files,
              directories: match.folders,
              reparsePoints: 0,
              errors: match.errors,
              totalBytes: match.bytes,
              elapsedSeconds: match.elapsedSeconds,
              errorMessage: null,
            },
          });
          setView('results');
        } else {
          setRescanPrompt(entry);
        }
      })
      .catch(() => setRescanPrompt(entry));
  }, []);

  const newScanFromResults = useCallback(
    (rootPath: string) => {
      setExplorerPath(rootPath);
      setView('explorer');
    },
    [],
  );

  return (
    <div className="app">
      <Sidebar
        targets={targets}
        currentPath={explorerPath}
        queueCount={queueCount}
        onNavigate={navigate}
        onOpenHistory={openHistory}
        onOpenQueue={() => setView('queue')}
      />

      <div className="main">
        {view === 'explorer' && explorerPath !== null && (
          <ExplorerView path={explorerPath} onNavigate={setExplorerPath} />
        )}
        {view === 'results' && finished !== null && (
          <ResultsView
            summary={finished.summary}
            scanId={finished.scanId}
            onNewScan={newScanFromResults}
            onQueueChanged={refreshQueue}
          />
        )}
        {view === 'queue' && <QueueView onChanged={refreshQueue} />}
      </div>

      <BottomBar
        currentPath={explorerPath ?? ''}
        scanActive={scan !== null}
        progress={progress}
        driveUsedBytes={scan?.driveUsedBytes ?? 0}
        error={scanError}
        cancelling={cancelling}
        onStart={startScan}
        onCancel={cancelScan}
      />

      <ToastHost />

      {rescanPrompt !== null && (
        <div className="dialog-overlay" role="dialog" aria-modal="true" aria-label="Rescan prompt">
          <div className="dialog">
            <h2>Results not retained</h2>
            <p>
              Results for <strong>{rescanPrompt.path}</strong> are no longer in memory. Scan it again?
            </p>
            <div className="dialog-actions">
              <button onClick={() => setRescanPrompt(null)}>Not now</button>
              <button
                className="primary"
                onClick={() => {
                  const path = rescanPrompt.path;
                  setRescanPrompt(null);
                  navigate(path);
                  startScan(path);
                }}
              >
                Scan again
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

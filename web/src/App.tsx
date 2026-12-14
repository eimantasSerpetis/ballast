import { useCallback, useEffect, useState } from 'react';
import { api, type ScanSummaryDto, type TargetsDto } from './api';
import HomeView from './HomeView';
import ProgressView from './ProgressView';
import TreeView from './TreeView';

type View = 'home' | 'progress' | 'tree';

/**
 * Top-level state machine mirroring the App shell (docs/ui-design.md):
 * Home (target) → scan progress → tree. [New scan] returns to Home.
 */
export default function App() {
  const [view, setView] = useState<View>('home');
  const [targets, setTargets] = useState<TargetsDto | null>(null);
  const [targetsError, setTargetsError] = useState<string | null>(null);
  const [scanId, setScanId] = useState<string | null>(null);
  const [scanRoot, setScanRoot] = useState<string | null>(null);
  const [scanDriveUsedBytes, setScanDriveUsedBytes] = useState(0);

  const refreshTargets = useCallback(() => {
    api
      .targets()
      .then((t) => {
        setTargets(t);
        setTargetsError(null);
      })
      .catch((e: unknown) => setTargetsError(String(e)));
  }, []);

  useEffect(refreshTargets, [refreshTargets]);

  const startScan = useCallback((path: string, driveUsedBytes = 0) => {
    api
      .startScan(path)
      .then((started) => {
        setScanId(started.scanId);
        setScanRoot(path);
        setScanDriveUsedBytes(driveUsedBytes);
        setView('progress');
      })
      .catch((e: unknown) => setTargetsError(`Could not start scan: ${String(e)}`));
  }, []);

  const onScanDone = useCallback(
    (summary: ScanSummaryDto) => {
      refreshTargets(); // recents were recorded at scan start
      if (summary.status === 'cancelled') {
        setView('home');
      } else {
        setView('tree');
      }
    },
    [refreshTargets],
  );

  const goHome = useCallback(() => {
    refreshTargets();
    setScanId(null);
    setView('home');
  }, [refreshTargets]);

  if (view === 'progress' && scanId !== null && scanRoot !== null) {
    return (
      <ProgressView
        scanId={scanId}
        root={scanRoot}
        driveUsedBytes={scanDriveUsedBytes}
        onDone={onScanDone}
        onHome={goHome}
      />
    );
  }

  if (view === 'tree' && scanId !== null && scanRoot !== null) {
    return <TreeView scanId={scanId} root={scanRoot} onHome={goHome} />;
  }

  return <HomeView targets={targets} error={targetsError} onScan={startScan} />;
}

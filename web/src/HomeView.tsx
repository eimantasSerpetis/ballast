import { formatBytes, type DriveDto, type TargetsDto } from './api';

/**
 * Home / target screen (docs/ui-design.md screen 1): drive cards with
 * threshold-colored usage bars, quick-target + recents chips, [Scan] action.
 */
export default function HomeView(props: {
  targets: TargetsDto | null;
  error: string | null;
  onScan: (path: string, driveUsedBytes?: number) => void;
}) {
  const { targets, error, onScan } = props;

  return (
    <main className="home">
      <h1>Ballast</h1>
      <p className="subtitle">What do you want to scan?</p>

      {error !== null && <p className="error" role="alert">{error}</p>}

      {targets !== null && (
        <>
          {targets.quickTargets.length > 0 && (
            <section aria-label="Quick targets">
              <h2>Quick targets</h2>
              <div className="chips">
                {targets.quickTargets.map((q) => (
                  <button key={q.path} className="chip" onClick={() => onScan(q.path)}>
                    {q.label}
                  </button>
                ))}
              </div>
            </section>
          )}

          {targets.recentTargets.length > 0 && (
            <section aria-label="Recent targets">
              <h2>Recent</h2>
              <div className="chips">
                {targets.recentTargets.map((r) => (
                  <button key={r} className="chip recent" onClick={() => onScan(r)}>
                    {r}
                  </button>
                ))}
              </div>
            </section>
          )}

          <section aria-label="Drives">
            <h2>Drives</h2>
            <div className="cards">
              {targets.drives.map((d) => (
                <DriveCard key={d.rootPath} drive={d} onScan={onScan} />
              ))}
              {targets.drives.length === 0 && <p>No drives found.</p>}
            </div>
          </section>
        </>
      )}

      {targets === null && error === null && <p>Loading targets…</p>}
    </main>
  );
}

function DriveCard(props: { drive: DriveDto; onScan: (path: string, driveUsedBytes?: number) => void }) {
  const { drive, onScan } = props;
  const percent = Math.round(drive.usedFraction * 100);
  return (
    <div className="card drive-card">
      <div className="drive-head">
        <span className="drive-label">
          {drive.rootPath}
          {drive.volumeLabel ? ` ${drive.volumeLabel}` : ''}
        </span>
        <button className="primary" onClick={() => onScan(drive.rootPath, drive.usedBytes)}>
          Scan
        </button>
      </div>
      <div className="drive-text">
        {formatBytes(drive.usedBytes)} used / {formatBytes(drive.totalBytes)} · {percent}%
      </div>
      <div
        className={`bar ${drive.usageLevel}`}
        role="img"
        aria-label={`${percent}% used (${drive.usageLevel})`}
      >
        <div className="bar-fill" style={{ width: `${Math.min(100, percent)}%` }} />
      </div>
    </div>
  );
}

import { useEffect, useState } from 'react';
import { formatBytes, formatCount, formatRelative, samePath, type HistoryEntryDto, type TargetsDto } from './api';
import { DriveIcon, HistoryIcon, MoonIcon, QueueIcon, SunIcon } from './icons';

/** Theme choice (decision 66): follow prefers-color-scheme until the user pins one. */
type Theme = 'light' | 'dark';
const THEME_KEY = 'ballast-theme';

function effectiveTheme(): Theme {
  const pinned = document.documentElement.dataset.theme;
  if (pinned === 'light' || pinned === 'dark') return pinned;
  return window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
}

function ThemeToggle() {
  const [theme, setTheme] = useState<Theme>(effectiveTheme);

  useEffect(() => {
    const media = window.matchMedia('(prefers-color-scheme: dark)');
    const onChange = () => {
      if (document.documentElement.dataset.theme === undefined) setTheme(media.matches ? 'dark' : 'light');
    };
    media.addEventListener('change', onChange);
    return () => media.removeEventListener('change', onChange);
  }, []);

  const toggle = () => {
    const next: Theme = theme === 'dark' ? 'light' : 'dark';
    document.documentElement.dataset.theme = next;
    try {
      localStorage.setItem(THEME_KEY, next);
    } catch {
      /* private mode: the choice still applies for this session */
    }
    setTheme(next);
  };

  const label = theme === 'dark' ? 'Light theme' : 'Dark theme';
  return (
    <button className="theme-toggle" onClick={toggle} title={label} aria-label={`Switch to ${label.toLowerCase()}`}>
      <span className="theme-glyph" aria-hidden="true">
        {theme === 'dark' ? <SunIcon /> : <MoonIcon />}
      </span>
      <span className="theme-label">{label}</span>
    </button>
  );
}

/**
 * Persistent sidebar (docs/ui-design.md, decision 58): drives with threshold-colored
 * usage bars, quick targets, recents, scan history, bottom-pinned queue entry.
 * Clicking any location navigates the explorer. Below ~720px the CSS collapses this
 * to an icon rail (drive letters + queue badge only).
 */
export default function Sidebar(props: {
  targets: TargetsDto | null;
  currentPath: string | null;
  queueCount: number;
  onNavigate: (path: string) => void;
  onOpenHistory: (entry: HistoryEntryDto) => void;
  onOpenQueue: () => void;
}) {
  const { targets, currentPath, queueCount, onNavigate, onOpenHistory, onOpenQueue } = props;
  const history = targets?.history ?? [];

  return (
    <aside className="sidebar" aria-label="Locations">
      <h1 className="brand">
        <img className="brand-mark" src="/favicon.svg" alt="" aria-hidden="true" />
        Ballast
      </h1>

      <section aria-label="Drives">
        <h2>Drives</h2>
        {targets === null && <p className="side-muted">Loading…</p>}
        {targets !== null && targets.drives.length === 0 && <p className="side-muted">No drives found.</p>}
        <ul className="side-list">
          {targets?.drives.map((d) => (
            <li key={d.rootPath}>
              <button
                className={`drive-row${currentPath !== null && samePath(currentPath, d.rootPath) ? ' active' : ''}`}
                onClick={() => onNavigate(d.rootPath)}
                title={`${d.rootPath} ${d.volumeLabel} — ${formatBytes(d.usedBytes)} of ${formatBytes(d.totalBytes)} used`}
              >
                <span className="drive-letter">{d.rootPath}</span>
                <span className="drive-body">
                  <span className="drive-text">
                    {d.volumeLabel !== '' ? `${d.volumeLabel} · ` : ''}
                    {Math.round(d.usedFraction * 100)}%
                  </span>
                  <span className={`bar ${d.usageLevel}`}>
                    <span className="bar-fill" style={{ width: `${Math.min(100, Math.round(d.usedFraction * 100))}%` }} />
                  </span>
                </span>
                <span className="rail-glyph" aria-hidden="true">
                  <DriveIcon />
                </span>
              </button>
            </li>
          ))}
        </ul>
      </section>

      {targets !== null && targets.quickTargets.length > 0 && (
        <section aria-label="Quick targets">
          <h2>Quick targets</h2>
          <div className="side-chips">
            {targets.quickTargets.map((q) => (
              <button key={q.path} className="chip" onClick={() => onNavigate(q.path)} title={q.path}>
                {q.label}
              </button>
            ))}
          </div>
        </section>
      )}

      {targets !== null && targets.recentTargets.length > 0 && (
        <section aria-label="Recents">
          <h2>Recents</h2>
          <div className="side-chips">
            {targets.recentTargets.map((r) => (
              <button key={r} className="chip" onClick={() => onNavigate(r)} title={r}>
                {r}
              </button>
            ))}
          </div>
        </section>
      )}

      <section aria-label="History" className="history-section">
        <h2>History</h2>
        {history.length === 0 && <p className="side-muted">No scans yet.</p>}
        <ul className="side-list">
          {history.map((h) => (
            <li key={`${h.path}|${h.startedUtc}`}>
              <button
                className={`history-row${h.status === 'cancelled' ? ' cancelled' : ''}`}
                onClick={() => onOpenHistory(h)}
                title={`${h.path} — ${h.status}, ${formatCount(h.files)} files, ${formatBytes(h.bytes)}`}
              >
                <span className="history-icon" aria-hidden="true">
                  <HistoryIcon />
                </span>
                <span className="history-body">
                  <span className="history-path">{h.path}</span>
                  <span className="history-meta">
                    {formatRelative(h.startedUtc)} · {formatCount(h.files)} files · {formatBytes(h.bytes)}
                  </span>
                </span>
              </button>
            </li>
          ))}
        </ul>
      </section>

      <div className="queue-pin">
        <ThemeToggle />
        <button className="queue-entry" onClick={onOpenQueue}>
          <span className="rail-glyph" aria-hidden="true">
            <QueueIcon />
          </span>
          <span className="queue-label">Queue</span>
          <span className={`queue-badge${queueCount === 0 ? ' zero' : ''}`} aria-label={`${queueCount} queued items`}>
            {queueCount}
          </span>
        </button>
      </div>
    </aside>
  );
}

// Typed client for the Ballast.WebApi prototype API (mirrors Ballast.WebApi/Dtos.cs).
// Read-only by construction: no endpoint here mutates or deletes anything.

export interface QuickTargetDto {
  label: string;
  path: string;
}

export interface DriveDto {
  rootPath: string;
  volumeLabel: string;
  usedBytes: number;
  totalBytes: number;
  usedFraction: number;
  /** "ok" (<70%) / "warn" (70-90%) / "full" (>=90%) — decision 48 thresholds. */
  usageLevel: 'ok' | 'warn' | 'full';
}

export interface HistoryEntryDto {
  path: string;
  startedUtc: string;
  durationMs: number;
  status: string;
  files: number;
  folders: number;
  bytes: number;
}

export interface TargetsDto {
  drives: DriveDto[];
  quickTargets: QuickTargetDto[];
  recentTargets: string[];
  /** Scan-history metadata rows (slice 20); not yet rendered by the prototype UI. */
  history?: HistoryEntryDto[];
}

export interface ProgressDto {
  status: string;
  rootPath: string | null;
  files: number;
  bytes: number;
  directoriesDiscovered: number;
  directoriesPending: number;
  errors: number;
  currentDirectory: string | null;
  elapsedSeconds: number;
  filesPerSecond: number | null;
  bytesPerSecond: number | null;
  etaSeconds: number | null;
}

export interface ScanSummaryDto {
  status: string;
  rootPath: string;
  files: number;
  directories: number;
  reparsePoints: number;
  errors: number;
  totalBytes: number;
  elapsedSeconds: number;
  errorMessage: string | null;
}

export interface NodeDto {
  name: string;
  path: string;
  isDirectory: boolean;
  isReparsePoint: boolean;
  fileSize: number;
  totalSize: number;
  isComplete: boolean;
  hasErrors: boolean;
  modifiedUtc: string;
}

export interface ChildrenDto {
  path: string;
  totalSize: number;
  isComplete: boolean;
  children: NodeDto[];
}

export interface ExplorerRowDto {
  name: string;
  path: string;
  isDir: boolean;
  size: number;
  modifiedUtc: string;
  isReparsePoint: boolean;
  accessDenied: boolean;
}

export interface ExplorerStatsDto {
  fileCount: number;
  folderCount: number;
  totalSize: number;
}

export interface ExplorerListDto {
  path: string;
  name: string;
  accessDenied: boolean;
  stats: ExplorerStatsDto;
  rows: ExplorerRowDto[];
}

/** One finished scan session still known to the host (retained or evicted tree). */
export interface SessionDto {
  scanId: string;
  path: string;
  status: string;
  files: number;
  folders: number;
  bytes: number;
  elapsedSeconds: number;
  hasTree: boolean;
}

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init);
  if (!response.ok) {
    let message = `${response.status}`;
    try {
      const body = (await response.json()) as { error?: string };
      if (body.error) message = body.error;
    } catch {
      // non-JSON error body — keep the status text
    }
    throw new Error(message);
  }
  if (response.status === 204) return undefined as T;
  // 202 Accepted (and other empty bodies) must not be parsed as JSON.
  const text = await response.text();
  return (text.length > 0 ? JSON.parse(text) : undefined) as T;
}

export const api = {
  targets: () => request<TargetsDto>('/api/targets'),
  /** Starts a scan and resolves with the scanId the session is addressed by (slice 20). */
  startScan: (path: string) =>
    request<{ scanId: string }>('/api/scan', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ path }),
    }),
  cancelScan: (scanId: string) => request<void>(`/api/scan/${encodeURIComponent(scanId)}/cancel`, { method: 'POST' }),
  children: (scanId: string, path: string) =>
    request<ChildrenDto>(`/api/tree/children?scanId=${encodeURIComponent(scanId)}&path=${encodeURIComponent(path)}`),
  /** Arbitrary-path listing; pass an AbortSignal so navigation cancels in-flight requests. */
  explorer: (path: string, signal?: AbortSignal) =>
    request<ExplorerListDto>(`/api/explorer/list?path=${encodeURIComponent(path)}`, { signal }),
  /** Finished sessions known to the host, newest first (retained-results lookup). */
  sessions: () => request<SessionDto[]>('/api/sessions'),
};

const units = ['B', 'KB', 'MB', 'GB', 'TB'];

export function formatBytes(bytes: number): string {
  let value = bytes;
  let unit = 0;
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit++;
  }
  return `${value >= 100 || unit === 0 ? Math.round(value) : value.toFixed(1)} ${units[unit]}`;
}

export function formatCount(n: number): string {
  return n.toLocaleString('en-US');
}

export function formatSeconds(seconds: number): string {
  const total = Math.max(0, Math.floor(seconds));
  const m = Math.floor(total / 60);
  const s = total % 60;
  return `${m}:${String(s).padStart(2, '0')}`;
}

/** Coarse relative time for history rows ("just now", "5m ago", "2h ago", "3d ago"). */
export function formatRelative(iso: string): string {
  const seconds = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000);
  if (seconds < 60) return 'just now';
  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) return `${minutes}m ago`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours}h ago`;
  const days = Math.floor(hours / 24);
  if (days < 30) return `${days}d ago`;
  const months = Math.floor(days / 30);
  return `${months}mo ago`;
}

/** Case-insensitive path comparison with trailing-separator tolerance (decision 52). */
export function samePath(a: string, b: string): boolean {
  const norm = (p: string) => p.replace(/[\\/]+$/, '').toLowerCase();
  return norm(a) === norm(b);
}

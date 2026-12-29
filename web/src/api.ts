// Typed client for the Ballast.WebApi prototype API (mirrors Ballast.WebApi/Dtos.cs).
// Slice 24: destructive calls send the session confirm header + confirmed=true payload
// (Brief §6 transport); the token is injected into index.html by the host and never
// exposed over any JSON route. There is no CORS — same-origin only.
declare global {
  interface Window {
    __ballastConfirm?: string;
  }
}

/** Session confirm token (injected by the host into served HTML). */
export function confirmToken(): string | undefined {
  return window.__ballastConfirm;
}

function confirmHeaders(): Record<string, string> {
  const token = confirmToken();
  return {
    'Content-Type': 'application/json',
    ...(token ? { 'X-Ballast-Confirm': token } : {}),
  };
}

/** Shown when a fresh token is fetched and the confirmed call is still refused. */
export const CONFIRM_STALE_MESSAGE = 'The app was restarted. Reload the page and try again.';

/** True for the bounded, retry-after-refresh failure (confirm token stale after a restart). */
export function isConfirmStale(e: unknown): boolean {
  return (e as { code?: string } | null)?.code === 'confirm-stale';
}

function isConfirmRequired(e: unknown): boolean {
  const err = e as { status?: number; message?: string } | null;
  return (
    err?.status === 400 &&
    typeof err.message === 'string' &&
    err.message.startsWith('confirmation required')
  );
}

/** Re-reads the served HTML (never cached) for the current session token (decision 79). */
async function refreshConfirmToken(): Promise<boolean> {
  try {
    const response = await fetch('/', { cache: 'no-store' });
    if (!response.ok) return false;
    const html = await response.text();
    const match = /window\.__ballastConfirm="([^"]+)"/.exec(html);
    if (!match) return false;
    window.__ballastConfirm = match[1];
    return true;
  } catch {
    return false;
  }
}

function staleConfirmError(): Error {
  const error = new Error(CONFIRM_STALE_MESSAGE) as Error & { status?: number; code?: string };
  error.status = 400;
  error.code = 'confirm-stale';
  return error;
}

/**
 * Destructive call (Brief §6 transport): on a 400 "confirmation required" the page
 * re-fetches `/` with no-store, reads the new token and retries the exact same
 * confirmed payload once. Still refused → a reload message, never a loop.
 */
async function confirmGuardedPost<T>(url: string, body: object): Promise<T> {
  const payload = JSON.stringify(body);
  const send = () =>
    request<T>(url, {
      method: 'POST',
      headers: confirmHeaders(),
      body: payload,
    });
  try {
    return await send();
  } catch (e) {
    if (!isConfirmRequired(e)) throw e;
    if (!(await refreshConfirmToken())) throw staleConfirmError();
    try {
      return await send();
    } catch (e2) {
      if (isConfirmRequired(e2)) throw staleConfirmError();
      throw e2;
    }
  }
}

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
  /** Protected system path — lock glyph, never queued (Brief §6). */
  isProtected: boolean;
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
  errors: number;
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
    const error = new Error(message) as Error & { status?: number };
    error.status = response.status;
    throw error;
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
  /** Slice 22 results queries — all server-side over the retained tree, bounded responses. */
  stats: (scanId: string) => request<StatsDto>(`/api/scan/${encodeURIComponent(scanId)}/stats`),
  largest: (scanId: string, kind: 'file' | 'folder', top: number) =>
    request<LargestDto>(
      `/api/scan/${encodeURIComponent(scanId)}/largest?kind=${kind}&top=${top}`),
  filter: (scanId: string, q: FilterQuery, signal?: AbortSignal) => {
    const params = new URLSearchParams();
    for (const ext of q.extensions) params.append('ext', ext);
    if (q.minSizeMb !== null) params.set('minSize', String(Math.round(q.minSizeMb * 1024 * 1024)));
    if (q.maxSizeMb !== null) params.set('maxSize', String(Math.round(q.maxSizeMb * 1024 * 1024)));
    if (q.after) params.set('after', new Date(`${q.after}T00:00:00`).toISOString());
    if (q.before) params.set('before', new Date(`${q.before}T23:59:59`).toISOString());
    const qs = params.toString();
    return request<FilterResultDto>(
      `/api/scan/${encodeURIComponent(scanId)}/filter${qs ? `?${qs}` : ''}`, { signal });
  },
  suggestions: (scanId: string) =>
    request<SuggestionSummariesDto>(`/api/scan/${encodeURIComponent(scanId)}/suggestions`),
  suggestionRows: (scanId: string, ruleId: string, q: SuggestionRowsQuery, signal?: AbortSignal) => {
    const params = new URLSearchParams();
    params.set('view', q.view);
    if (q.path !== undefined) params.set('path', q.path);
    if (q.offset !== undefined) params.set('offset', String(q.offset));
    if (q.limit !== undefined) params.set('limit', String(q.limit));
    if (q.minBytes !== null && q.minBytes !== undefined) params.set('minBytes', String(q.minBytes));
    if (q.scope !== undefined) params.set('scope', q.scope);
    return request<SuggestionRowsDto>(
      `/api/scan/${encodeURIComponent(scanId)}/suggestions/${encodeURIComponent(ruleId)}/rows?${params.toString()}`,
      { signal },
    );
  },
  queueAddSuggestion: (body: QueueAddSuggestionRequest) =>
    request<QueueAddResultDto>('/api/queue/add-suggestion', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    }),
  // --- Slice 23: cleanup queue (read + queue management only; nothing destructive) ---
  queue: () => request<QueueDto>('/api/queue'),
  queueAdd: (items: QueueAddItem[]) =>
    request<QueueAddResultDto>('/api/queue/add', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(items),
    }),
  queueRemove: (paths: string[]) =>
    request<void>('/api/queue/remove', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ paths }),
    }),
  queueClear: () => request<void>('/api/queue/clear', { method: 'POST' }),
  // --- Slice 24: safe delete (guarded destructive chain) ---
  /** Read-only review step: totals, per-risk breakdown, permanent gate, missing report. */
  queueDryRun: () => request<QueueDryRunDto>('/api/queue/dry-run', { method: 'POST' }),
  queueDelete: (paths: string[], permanent: boolean) =>
    confirmGuardedPost<QueueDeleteResultDto>('/api/queue/delete', { paths, confirmed: true, permanent }),
  queueDeleteAll: (permanent: boolean) =>
    confirmGuardedPost<QueueDeleteResultDto>('/api/queue/delete-all', {
      paths: null,
      confirmed: true,
      permanent,
    }),
  queueUndo: () => confirmGuardedPost<QueueDeleteResultDto>('/api/queue/undo', { confirmed: true }),
  queueLog: (tail = 200) => request<QueueLogEntryDto[]>(`/api/queue/log?tail=${tail}`),
  // --- Slice 32: show in OS file manager (non-destructive, no confirm header) ---
  reveal: (path: string) =>
    request<void>('/api/shell/reveal', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ path }),
    }),
};

/** True when a failed request was a 404 (unknown scan id / evicted tree / unknown path). */
export function isNotFound(e: unknown): boolean {
  return (e as { status?: number } | null)?.status === 404;
}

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

// --- Slice 22: results tabs (stats / largest / filter / suggestions) ---

export interface CategoryStatDto {
  category: string;
  fileCount: number;
  bytes: number;
}

export interface ExtensionStatDto {
  extension: string;
  category: string;
  fileCount: number;
  bytes: number;
}

export interface StatsDto {
  files: number;
  folders: number;
  totalBytes: number;
  reparsePoints: number;
  errors: number;
  categories: CategoryStatDto[];
  topExtensions: ExtensionStatDto[];
}

export interface ResultRowDto {
  name: string;
  path: string;
  isDirectory: boolean;
  size: number;
  modifiedUtc: string;
  /** Core ExtensionCategory display name ("Docs"/"Media"/…); empty for folders. */
  category: string;
  isReparsePoint: boolean;
  /** Protected system path — lock glyph, never queued (Brief §6). */
  isProtected: boolean;
}

export interface LargestDto {
  kind: 'file' | 'folder';
  top: number;
  matchedCount: number;
  matchedBytes: number;
  rows: ResultRowDto[];
}

export interface FilterResultDto {
  matchedCount: number;
  matchedBytes: number;
  truncated: boolean;
  rows: ResultRowDto[];
}

export interface SuggestionEvidenceDto {
  path: string;
  bytes: number;
  modifiedUtc: string;
}

export interface SuggestionItemDto {
  path: string;
  isDirectory: boolean;
  bytes: number;
  evidenceCount: number;
  evidence: SuggestionEvidenceDto[];
  /** True when the path is a protected system root itself or an ancestor of one — lock glyph, never queued. */
  isProtected: boolean;
}

/** Group summary served by GET /suggestions (slice 31: summaries only, no item arrays). */
export interface SuggestionSummaryGroupDto {
  ruleId: string;
  category: string;
  description: string;
  risk: 'safe' | 'review' | 'risky';
  explanation: string;
  itemCount: number;
  totalBytes: number;
  /** "files" = file-target rule (groupable); "folders" = folder-subtree rule (one row per folder). */
  layout: 'files' | 'folders';
}

export interface SuggestionSummariesDto {
  totalBytes: number;
  groups: SuggestionSummaryGroupDto[];
}

/** One grouped suggestion row: folder row or matched file row (decision 72). */
export interface SuggestionRowDto {
  path: string;
  name: string;
  isDirectory: boolean;
  bytes: number;
  fileCount: number;
  modifiedUtc: string | null;
  isProtected: boolean;
}

export type SuggestionScope = 'matchedFiles' | 'folderTotal';

export interface SuggestionRowsQuery {
  view: 'folders' | 'files';
  path?: string;
  offset?: number;
  limit?: number;
  minBytes?: number | null;
  scope?: SuggestionScope;
}

/** One page of rows plus the "… more" totals and header counters (slice 31). */
export interface SuggestionRowsDto {
  ruleId: string;
  view: 'folders' | 'files';
  path: string;
  offset: number;
  limit: number;
  remainingCount: number;
  remainingBytes: number;
  matchedCount: number;
  matchedBytes: number;
  shownCount: number;
  shownBytes: number;
  rows: SuggestionRowDto[];
}

export interface QueueAddSuggestionRequest {
  scanId: string;
  ruleId: string;
  folderPath: string;
  minBytes?: number | null;
  scope?: SuggestionScope;
}

// --- Slice 23: cleanup queue ---

type Risk = 'safe' | 'review' | 'risky';

/** One item offered to the queue; risk level + source scan travel with the entry. */
export interface QueueAddItem {
  path: string;
  isDirectory: boolean;
  bytes: number;
  risk: Risk;
  sourceScanId: string;
}

export interface QueueEntryDto {
  path: string;
  isDirectory: boolean;
  bytes: number;
  risk: Risk;
  sourceScanId: string;
  addedUtc: string;
  /** Advisory: the path no longer exists on disk (existence re-checked server-side); the entry stays queued. */
  missing: boolean;
}

export interface QueueDto {
  count: number;
  entries: QueueEntryDto[];
}

/** Outcome values: "added" | "duplicate" | "protected" | "invalid" (reason when not added). */
export interface QueueAddOutcomeDto {
  path: string;
  outcome: 'added' | 'duplicate' | 'protected' | 'invalid';
  reason: string | null;
}

export interface QueueAddResultDto {
  addedCount: number;
  outcomes: QueueAddOutcomeDto[];
}

export interface FilterQuery {
  extensions: string[];
  minSizeMb: number | null;
  maxSizeMb: number | null;
  after: string | null;
  before: string | null;
}

// --- Slice 24: safe delete (guarded destructive chain) ---

export interface QueueDryRunTotalsDto {
  totalCount: number;
  totalBytes: number;
  safeCount: number;
  safeBytes: number;
  reviewCount: number;
  reviewBytes: number;
  riskyCount: number;
  riskyBytes: number;
}

export interface QueueDryRunItemDto {
  path: string;
  isDirectory: boolean;
  bytes: number;
  risk: Risk;
  /** Why the item sits in the permanent gate (quota pre-check); null otherwise. */
  reason: string | null;
}

export interface QueueDryRunDto {
  totals: QueueDryRunTotalsDto;
  trashItems: QueueDryRunItemDto[];
  permanentItems: QueueDryRunItemDto[];
  missingItems: QueueDryRunItemDto[];
}

/** "recycled" | "permanent" | "restored" | "failed" | "missing". */
export type QueueResultStatus = 'recycled' | 'permanent' | 'restored' | 'failed' | 'missing';

export interface QueueResultRow {
  path: string;
  isDirectory: boolean;
  bytes: number;
  status: QueueResultStatus;
  error: string | null;
  trashDestination: string | null;
}

export interface QueueDeleteResultDto {
  freedBytes: number;
  canUndo: boolean;
  results: QueueResultRow[];
}

export interface QueueLogEntryDto {
  timestampUtc: string;
  fullPath: string;
  isDirectory: boolean;
  bytes: number;
  method: 'trash' | 'permanent' | 'restore';
  trashDestination: string | null;
  success: boolean;
  error: string | null;
}

/** Category token → CSS color variable (tokens.css, decision 58). */
const CATEGORY_VARS: Record<string, string> = {
  Docs: 'var(--cat-docs)',
  Media: 'var(--cat-media)',
  Code: 'var(--cat-code)',
  Archives: 'var(--cat-archives)',
  Executables: 'var(--cat-executables)',
  Other: 'var(--cat-other)',
};

export function categoryColor(category: string): string {
  return CATEGORY_VARS[category] ?? 'var(--cat-other)';
}

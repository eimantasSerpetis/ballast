import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  api,
  formatBytes,
  formatCount,
  isNotFound,
  type QueueAddItem,
  type SuggestionRowDto,
  type SuggestionRowsDto,
  type SuggestionScope,
  type SuggestionSummariesDto,
  type SuggestionSummaryGroupDto,
} from './api';
import { ProtectedLock, RiskBadge } from './QueueBits';
import { ContextMenu, revealItems, useContextMenu } from './ContextMenu';
import { ChevronIcon } from './icons';
import { useWindowedRows } from './useWindowedRows';
import { useResizableColumns } from './useResizableColumns';
import PathCell from './PathCell';

/**
 * Suggestions tab (slice 31, decisions 72–74): three risk columns (Safe / Review / Risky)
 * side by side above ~1100px, stacked below. Rules with ≤50 matches list files flat;
 * larger rules show folder rows from the scan root, expandable level by level. Every
 * level pages 10 + "… show more" (next 50). Per column: Folders / Files view and a
 * "Size at least" filter with a Matched files / Folder total scope. Checking a folder
 * row queues the matched files under it (never the folder itself; folder-subtree rules
 * queue the folder). Everything is unchecked by default (decision 12); protected rows
 * show a lock and cannot be checked (decision 60). Lists are windowed (decision 75).
 */

const RISK_ORDER = ['safe', 'review', 'risky'] as const;
type Risk = (typeof RISK_ORDER)[number];
const RISK_LABEL: Record<Risk, string> = { safe: 'Safe', review: 'Review', risky: 'Risky' };

const SUGGESTION_COLUMNS = [
  { key: 'main', label: 'Path', defaultWidth: 150, minWidth: 44 },
  { key: 'size', label: 'Size', defaultWidth: 46, minWidth: 36 },
  { key: 'mod', label: 'Modified', defaultWidth: 50, minWidth: 40 },
  { key: 'action', label: 'Actions', defaultWidth: 24, minWidth: 24 },
];

type ResizableHandleProps = ReturnType<typeof useResizableColumns>['handleProps'];
type ResizableGridStyle = ReturnType<typeof useResizableColumns>['gridStyle'];

const SIZE_PRESETS: Array<{ value: string; label: string; bytes: number | null }> = [
  { value: 'any', label: 'Any size', bytes: null },
  { value: '100mb', label: '100 MB', bytes: 100 * 1024 * 1024 },
  { value: '500mb', label: '500 MB', bytes: 500 * 1024 * 1024 },
  { value: '1gb', label: '1 GB', bytes: 1024 * 1024 * 1024 },
  { value: 'custom', label: 'Custom…', bytes: null },
];

type ColumnView = 'auto' | 'folders' | 'files';

interface ColumnFilter {
  view: ColumnView;
  minBytes: number | null;
  scope: SuggestionScope;
  customOpen: boolean;
  customMb: string;
}

const DEFAULT_FILTER: ColumnFilter = {
  view: 'auto',
  minBytes: null,
  scope: 'matchedFiles',
  customOpen: false,
  customMb: '',
};

export default function SuggestionsTab(props: { scanId: string; rootPath: string; onQueued: () => void }) {
  const { scanId, rootPath, onQueued } = props;
  const [data, setData] = useState<SuggestionSummariesDto | null>(null);
  const [error, setError] = useState<'gone' | 'error' | null>(null);
  const [filters, setFilters] = useState<Record<Risk, ColumnFilter>>({
    safe: { ...DEFAULT_FILTER },
    review: { ...DEFAULT_FILTER },
    risky: { ...DEFAULT_FILTER },
  });
  const [shown, setShown] = useState<Record<string, { shown: number; matched: number }>>({});
  const { gridStyle, handleProps } = useResizableColumns('suggestions', SUGGESTION_COLUMNS, 4);

  useEffect(() => {
    setData(null);
    setError(null);
    api
      .suggestions(scanId)
      .then(setData)
      .catch((e: unknown) => setError(isNotFound(e) ? 'gone' : 'error'));
  }, [scanId]);

  const setFilter = (risk: Risk, patch: Partial<ColumnFilter>) => {
    setFilters((prev) => ({ ...prev, [risk]: { ...prev[risk], ...patch } }));
    setShown({});
  };

  const reportShown = useCallback((ruleId: string, shownCount: number, matchedCount: number) => {
    setShown((prev) => {
      const existing = prev[ruleId];
      if (existing && existing.shown === shownCount && existing.matched === matchedCount) return prev;
      return { ...prev, [ruleId]: { shown: shownCount, matched: matchedCount } };
    });
  }, []);

  const columns = useMemo(() => {
    if (!data) return [];
    return RISK_ORDER.map((risk) => {
      const groups = data.groups
        .filter((g) => g.risk === risk)
        .sort((a, b) => b.totalBytes - a.totalBytes);
      return {
        risk,
        groups,
        itemCount: groups.reduce((sum, g) => sum + g.itemCount, 0),
        totalBytes: groups.reduce((sum, g) => sum + g.totalBytes, 0),
      };
    }).filter((c) => c.groups.length > 0);
  }, [data]);

  if (error !== null)
    return (
      <p className="empty">
        {error === 'gone'
          ? 'These results are no longer in memory (the host restarted or the scan tree was evicted) — rescan from the sidebar history.'
          : 'Could not load suggestions.'}
      </p>
    );
  if (!data) return <p className="empty">Loading…</p>;
  if (data.groups.length === 0) {
    return (
      <p className="empty">
        No cleanup suggestions for this scan — the built-in rules found nothing to flag.
      </p>
    );
  }

  return (
    <div className="suggestions-tab">
      <p className="muted suggestions-intro">
        {formatCount(data.groups.length)} rule{data.groups.length === 1 ? '' : 's'} matched ·{' '}
        {formatBytes(data.totalBytes)} total. Nothing is selected — check rows and press “Add checked” to queue them.
      </p>
      <div className="suggestion-columns">
        {columns.map((col) => {
          const filter = filters[col.risk];
          const hasLarge = col.groups.some((g) => g.itemCount > 50 || g.layout === 'folders');
          const foldersActive = filter.view === 'folders' || (filter.view === 'auto' && hasLarge);
          const filterActive = filter.minBytes !== null;
          const shownCount = col.groups.reduce((sum, g) => sum + (shown[g.ruleId]?.shown ?? g.itemCount), 0);
          const matchedCount = col.groups.reduce((sum, g) => sum + g.itemCount, 0);
          return (
            <section key={col.risk} className={`suggestion-column risk-${col.risk}`} aria-label={`${RISK_LABEL[col.risk]} suggestions`}>
              <header className="suggestion-column-head">
                <div className="suggestion-column-title">
                  <RiskBadge risk={col.risk} />
                  <h2>{RISK_LABEL[col.risk]}</h2>
                </div>
                <span className="suggestion-column-totals">
                  {formatCount(col.itemCount)} item{col.itemCount === 1 ? '' : 's'} · {formatBytes(col.totalBytes)}
                </span>
                {filterActive && (
                  <span className="suggestion-column-showing">
                    Showing {formatCount(shownCount)} of {formatCount(matchedCount)}
                  </span>
                )}
              </header>

              <div className="suggestion-controls">
                <span className="seg" role="group" aria-label={`${RISK_LABEL[col.risk]} view`}>
                  <button
                    className={foldersActive ? 'active' : ''}
                    onClick={() => setFilter(col.risk, { view: 'folders' })}
                  >
                    Folders
                  </button>
                  <button
                    className={!foldersActive ? 'active' : ''}
                    onClick={() => setFilter(col.risk, { view: 'files' })}
                  >
                    Files
                  </button>
                </span>
                <label className="suggestion-size-filter">
                  Size at least{' '}
                  <select
                    value={
                      filter.customOpen
                        ? 'custom'
                        : (SIZE_PRESETS.find((p) => p.bytes !== null && p.bytes === filter.minBytes)?.value ?? 'any')
                    }
                    onChange={(e) => {
                      const value = e.target.value;
                      if (value === 'custom') {
                        setFilter(col.risk, { customOpen: true, minBytes: null });
                        return;
                      }
                      const preset = SIZE_PRESETS.find((p) => p.value === value);
                      setFilter(col.risk, { customOpen: false, customMb: '', minBytes: preset?.bytes ?? null });
                    }}
                    aria-label={`${RISK_LABEL[col.risk]} minimum size`}
                  >
                    {SIZE_PRESETS.map((p) => (
                      <option key={p.value} value={p.value}>
                        {p.label}
                      </option>
                    ))}
                  </select>
                </label>
                {filter.customOpen && (
                  <label className="suggestion-size-custom">
                    <input
                      type="number"
                      min="0"
                      value={filter.customMb}
                      placeholder="MB"
                      onChange={(e) => {
                        const raw = e.target.value;
                        const mb = Number(raw);
                        const bytes = raw.trim().length === 0 || Number.isNaN(mb) || mb <= 0 ? null : Math.round(mb * 1024 * 1024);
                        setFilter(col.risk, { customMb: raw, minBytes: bytes });
                      }}
                      aria-label={`${RISK_LABEL[col.risk]} custom minimum size in MB`}
                    />
                    MB
                  </label>
                )}
                {foldersActive && (
                  <span className="seg" role="group" aria-label={`${RISK_LABEL[col.risk]} filter scope`}>
                    <button
                      className={filter.scope === 'matchedFiles' ? 'active' : ''}
                      onClick={() => setFilter(col.risk, { scope: 'matchedFiles' })}
                      title="A folder qualifies when at least one matched file is above the size"
                    >
                      Matched files
                    </button>
                    <button
                      className={filter.scope === 'folderTotal' ? 'active' : ''}
                      onClick={() => setFilter(col.risk, { scope: 'folderTotal' })}
                      title="A folder qualifies when its matched bytes total is above the size"
                    >
                      Folder total
                    </button>
                  </span>
                )}
              </div>

              {col.groups.map((group) => {
                const effectiveView: 'folders' | 'files' =
                  group.layout === 'folders'
                    ? 'folders'
                    : filter.view === 'auto'
                      ? group.itemCount > 50
                        ? 'folders'
                        : 'files'
                      : filter.view;
                return (
                  <RuleCard
                    key={`${group.ruleId}|${group.layout}|${effectiveView}|${filter.minBytes ?? 'none'}|${filter.scope}`}
                    group={group}
                    scanId={scanId}
                    rootPath={rootPath}
                    view={effectiveView}
                    minBytes={filter.minBytes}
                    scope={filter.scope}
                    onShown={reportShown}
                    onQueued={onQueued}
                    gridStyle={gridStyle}
                    handleProps={handleProps}
                  />
                );
              })}
            </section>
          );
        })}
      </div>
    </div>
  );
}

// ---------- Rule card ----------

interface LevelState {
  rows: SuggestionRowDto[];
  remainingCount: number;
  remainingBytes: number;
  loading: boolean;
  loaded: boolean;
  error: boolean;
}

interface SelectedEntry {
  path: string;
  kind: 'file' | 'folder' | 'folderRule';
  bytes: number;
  count: number;
}

type FlatItem =
  | { kind: 'row'; row: SuggestionRowDto; depth: number; levelPath: string; rowKind: 'file' | 'folder' | 'folderRule' }
  | { kind: 'more'; levelPath: string; depth: number; remainingCount: number; remainingBytes: number }
  | { kind: 'state'; levelPath: string; depth: number; text: string };

const CARD_ROW_H = 36;
const PAGE_FIRST = 10;
const PAGE_MORE = 50;
const FILES_LEVEL = '__files__';

function RuleCard(props: {
  group: SuggestionSummaryGroupDto;
  scanId: string;
  rootPath: string;
  view: 'folders' | 'files';
  minBytes: number | null;
  scope: SuggestionScope;
  onShown: (ruleId: string, shown: number, matched: number) => void;
  onQueued: () => void;
  gridStyle: ResizableGridStyle;
  handleProps: ResizableHandleProps;
}) {
  const { group, scanId, rootPath, view, minBytes, scope, onShown, onQueued, gridStyle, handleProps } = props;
  const { menu, close, rowProps, triggerProps } = useContextMenu();
  const isFolderRule = group.layout === 'folders';
  const [levels, setLevels] = useState<Record<string, LevelState>>({});
  const [expanded, setExpanded] = useState<Set<string>>(new Set());
  const [selected, setSelected] = useState<Record<string, SelectedEntry>>({});
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const listRef = useRef<HTMLDivElement | null>(null);

  const rootKey = view === 'files' ? FILES_LEVEL : '';

  const fetchPage = useCallback(
    (levelKey: string, offset: number, append: boolean) => {
      setLevels((prev) => {
        const existing = prev[levelKey];
        if (existing?.loading && offset === 0) return prev;
        return {
          ...prev,
          [levelKey]: existing
            ? { ...existing, loading: true, error: false }
            : { rows: [], remainingCount: 0, remainingBytes: 0, loading: true, loaded: false, error: false },
        };
      });
      const requestView = view === 'files' || isFolderRule ? 'files' : 'folders';
      api
        .suggestionRows(scanId, group.ruleId, {
          view: requestView,
          path: view === 'files' || isFolderRule ? '' : levelKey,
          offset,
          limit: offset === 0 ? PAGE_FIRST : PAGE_MORE,
          minBytes,
          scope,
        })
        .then((page: SuggestionRowsDto) => {
          setLevels((prev) => {
            const existing = prev[levelKey];
            const rows = append && existing ? [...existing.rows, ...page.rows] : page.rows;
            return {
              ...prev,
              [levelKey]: {
                rows,
                remainingCount: page.remainingCount,
                remainingBytes: page.remainingBytes,
                loading: false,
                loaded: true,
                error: false,
              },
            };
          });
          if (levelKey === rootKey) {
            onShown(group.ruleId, page.shownCount, page.matchedCount);
          }
        })
        .catch(() => {
          setLevels((prev) => ({
            ...prev,
            [levelKey]: {
              rows: prev[levelKey]?.rows ?? [],
              remainingCount: prev[levelKey]?.remainingCount ?? 0,
              remainingBytes: prev[levelKey]?.remainingBytes ?? 0,
              loading: false,
              loaded: prev[levelKey]?.loaded ?? false,
              error: true,
            },
          }));
        });
    },
    [scanId, group.ruleId, view, isFolderRule, minBytes, scope, rootKey, onShown],
  );

  useEffect(() => {
    fetchPage(rootKey, 0, false);
  }, [fetchPage, rootKey]);

  const toggleExpand = (row: SuggestionRowDto) => {
    if (isFolderRule) return;
    const isOpen = expanded.has(row.path);
    setExpanded((prev) => {
      const next = new Set(prev);
      if (next.has(row.path)) next.delete(row.path);
      else next.add(row.path);
      return next;
    });
    if (!isOpen && levels[row.path] === undefined) {
      fetchPage(row.path, 0, false);
    }
  };

  const toggleCheck = (row: SuggestionRowDto, rowKind: 'file' | 'folder' | 'folderRule') => {
    if (row.isProtected) return;
    setSelected((prev) => {
      const next = { ...prev };
      if (next[row.path]) {
        delete next[row.path];
      } else {
        next[row.path] = {
          path: row.path,
          kind: rowKind,
          bytes: row.bytes,
          count: rowKind === 'file' || rowKind === 'folderRule' ? 1 : Math.max(1, row.fileCount),
        };
      }
      return next;
    });
  };

  // Flatten loaded levels + expanded children into one windowed row list.
  const flat = useMemo(() => {
    const acc: FlatItem[] = [];
    const visit = (levelKey: string, depth: number) => {
      const level = levels[levelKey];
      if (!level || (!level.loaded && level.loading)) {
        if (level?.loading) acc.push({ kind: 'state', levelPath: levelKey, depth, text: 'Loading…' });
        return;
      }
      if (level.error) {
        acc.push({ kind: 'state', levelPath: levelKey, depth, text: 'Could not load rows.' });
        return;
      }
      for (const row of level.rows) {
        const rowKind: 'file' | 'folder' | 'folderRule' = isFolderRule
          ? 'folderRule'
          : row.isDirectory
            ? 'folder'
            : 'file';
        acc.push({ kind: 'row', row, depth, levelPath: levelKey, rowKind });
        if (rowKind === 'folder' && expanded.has(row.path)) {
          const child = levels[row.path];
          if (child === undefined) {
            acc.push({ kind: 'state', levelPath: row.path, depth: depth + 1, text: 'Loading…' });
          } else {
            visit(row.path, depth + 1);
          }
        }
      }
      if (level.remainingCount > 0) {
        acc.push({ kind: 'more', levelPath: levelKey, depth, remainingCount: level.remainingCount, remainingBytes: level.remainingBytes });
      }
    };
    visit(rootKey, 0);
    return acc;
  }, [levels, expanded, rootKey, isFolderRule]);

  const { start, end, topOffset, totalHeight, onScroll } = useWindowedRows({
    count: flat.length,
    rowHeight: CARD_ROW_H,
    scrollRef: listRef,
  });

  const selectedList = Object.values(selected);
  const selectedCount = selectedList.reduce((sum, s) => sum + s.count, 0);
  const selectedBytes = selectedList.reduce((sum, s) => sum + s.bytes, 0);

  const addChecked = () => {
    if (busy || selectedList.length === 0) return;
    setBusy(true);
    setMessage(null);
    const direct: QueueAddItem[] = selectedList
      .filter((s) => s.kind === 'file' || s.kind === 'folderRule')
      .map((s) => ({
        path: s.path,
        isDirectory: s.kind === 'folderRule',
        bytes: s.bytes,
        risk: group.risk,
        sourceScanId: scanId,
      }));
    const folderGroups = selectedList.filter((s) => s.kind === 'folder');

    const calls: Array<Promise<{ addedCount: number }>> = [];
    if (direct.length > 0) calls.push(api.queueAdd(direct));
    for (const folder of folderGroups) {
      calls.push(
        api.queueAddSuggestion({
          scanId,
          ruleId: group.ruleId,
          folderPath: folder.path,
          minBytes,
          scope,
        }),
      );
    }

    Promise.all(calls)
      .then((results) => {
        const added = results.reduce((sum, r) => sum + r.addedCount, 0);
        setMessage(added > 0 ? `Added ${formatCount(added)} to queue` : 'Already queued');
        onQueued();
        setSelected({});
        setTimeout(() => setMessage(null), 2000);
      })
      .catch((e: unknown) => {
        setMessage(e instanceof Error ? `Add failed: ${e.message}` : 'Add failed');
      })
      .finally(() => setBusy(false));
  };

  return (
    <section className={`suggestion-group risk-${group.risk}`}>
      <header className="suggestion-head">
        <RiskBadge risk={group.risk} />
        <span className="suggestion-title" title={group.description}>
          {group.description}
        </span>
        <span className="suggestion-total">
          {formatCount(group.itemCount)} item{group.itemCount === 1 ? '' : 's'} · {formatBytes(group.totalBytes)}
        </span>
        <button
          className="add-queue add-checked"
          onClick={addChecked}
          disabled={busy || selectedList.length === 0}
          title="Queue the checked rows with this rule's risk"
        >
          {busy
            ? '…'
            : selectedList.length > 0
              ? `Add checked (${formatCount(selectedCount)} · ${formatBytes(selectedBytes)})`
              : 'Add checked'}
        </button>
      </header>
      <p className="suggestion-why muted">{group.explanation}</p>
      {message && <p className="suggestion-message" role="status">{message}</p>}
      <div className="suggestion-table-scroll" style={gridStyle}>
      <div className="suggestion-col-head" style={gridStyle}>
        <span>
          <span className="col-label">Path</span>
          <span {...handleProps(0, 'Path')} />
        </span>
        <span>
          <span className="col-label">Size</span>
          <span {...handleProps(1, 'Size')} />
        </span>
        <span>
          <span className="col-label">Modified</span>
          <span {...handleProps(2, 'Modified')} />
        </span>
        <span aria-label="Actions" />
      </div>
      <div className="suggestion-list windowed-body" ref={listRef} onScroll={onScroll}>
        {flat.length === 0 && <p className="empty">Nothing matches this filter.</p>}
        {flat.length > 0 && (
          <div style={{ height: totalHeight, position: 'relative' }}>
            <div style={{ position: 'absolute', top: topOffset, left: 0, right: 0 }}>
              {flat.slice(start, end).map((item, index) => {
                if (item.kind === 'state') {
                  return (
                    <div key={`state-${item.levelPath}-${index}`} className="suggestion-row muted" style={{ height: CARD_ROW_H }}>
                      {item.text}
                    </div>
                  );
                }
                if (item.kind === 'more') {
                  return (
                    <div
                      key={`more-${item.levelPath}-${index}`}
                      className="suggestion-row suggestion-more"
                      style={{ height: CARD_ROW_H, paddingLeft: 8 + item.depth * 16 }}
                    >
                      <button
                        className="suggestion-more-btn"
                        onClick={() => fetchPage(item.levelPath, levels[item.levelPath]?.rows.length ?? 0, true)}
                      >
                        … {formatCount(item.remainingCount)} more file{item.remainingCount === 1 ? '' : 's'} ·{' '}
                        {formatBytes(item.remainingBytes)} — show more
                      </button>
                    </div>
                  );
                }
                return (
                  <SuggestionRowView
                    key={`${item.row.path}|${item.depth}`}
                    row={item.row}
                    rowKind={item.rowKind}
                    depth={item.depth}
                    rootPath={rootPath}
                    expanded={expanded.has(item.row.path)}
                    checked={selected[item.row.path] !== undefined}
                    onToggleExpand={() => toggleExpand(item.row)}
                    onToggleCheck={() => toggleCheck(item.row, item.rowKind)}
                    menuRowProps={rowProps(revealItems(item.row.path, item.row.isDirectory))}
                    menuTriggerProps={triggerProps(revealItems(item.row.path, item.row.isDirectory))}
                    gridStyle={gridStyle}
                  />
                );
              })}
            </div>
          </div>
        )}
      </div>
      </div>
      <ContextMenu menu={menu} onClose={close} />
    </section>
  );
}

function SuggestionRowView(props: {
  row: SuggestionRowDto;
  rowKind: 'file' | 'folder' | 'folderRule';
  depth: number;
  rootPath: string;
  expanded: boolean;
  checked: boolean;
  onToggleExpand: () => void;
  onToggleCheck: () => void;
  menuRowProps: React.HTMLAttributes<HTMLDivElement>;
  menuTriggerProps: {
    onClick: (e: React.MouseEvent<HTMLButtonElement>) => void;
    'aria-haspopup': 'menu';
  };
  gridStyle: ResizableGridStyle;
}) {
  const {
    row,
    rowKind,
    depth,
    rootPath,
    expanded,
    checked,
    onToggleExpand,
    onToggleCheck,
    menuRowProps,
    menuTriggerProps,
    gridStyle,
  } = props;
  const isFolder = row.isDirectory;
  const canExpand = rowKind === 'folder' && isFolder;
  const relative = relativePath(rootPath, row.path);
  const shownPath = relative.length > 0 ? relative : row.name;

  return (
    <div
      className={`suggestion-row ${isFolder ? 'folder' : 'file'}`}
      style={{ height: CARD_ROW_H, ...gridStyle }}
      title={row.path}
      tabIndex={0}
      {...menuRowProps}
    >
      <span className="suggestion-row-main" style={{ paddingLeft: depth * 16 }}>
        {canExpand ? (
          <button
            className="suggestion-chevron"
            onClick={onToggleExpand}
            aria-expanded={expanded}
            aria-label={`${expanded ? 'Collapse' : 'Expand'} ${row.name}`}
          >
            <ChevronIcon open={expanded} />
          </button>
        ) : (
          <span className="suggestion-chevron-spacer" />
        )}
        {row.isProtected ? (
          <ProtectedLock />
        ) : (
          <label className="item-check">
            <input
              type="checkbox"
              checked={checked}
              onChange={onToggleCheck}
              aria-label={`Queue ${row.name}`}
            />
          </label>
        )}
        <span className="suggestion-row-text">
          <PathCell path={row.path} display={shownPath} />
          {isFolder && row.fileCount > 0 && (
            <span className="suggestion-row-path">
              {formatCount(row.fileCount)} file{row.fileCount === 1 ? '' : 's'}
            </span>
          )}
        </span>
      </span>
      <span className="suggestion-row-meta">{formatBytes(row.bytes)}</span>
      <span className="suggestion-row-mod">
        {!isFolder && row.modifiedUtc && !row.modifiedUtc.startsWith('0001')
          ? new Date(row.modifiedUtc).toLocaleDateString()
          : ''}
      </span>
      <span className="suggestion-row-actions">
        <button
          type="button"
          className="row-menu-btn"
          aria-label={`Actions for ${row.name}`}
          title="Actions"
          {...menuTriggerProps}
        >
          ⋯
        </button>
      </span>
    </div>
  );
}

function relativePath(rootPath: string, fullPath: string): string {
  const root = rootPath.replace(/[\\/]+$/, '');
  const target = fullPath.replace(/[\\/]+$/, '');
  if (target.toLowerCase() === root.toLowerCase()) return '';
  const prefix = root.toLowerCase() + '\\';
  if (target.toLowerCase().startsWith(prefix)) {
    return target.slice(root.length + 1);
  }
  return target;
}


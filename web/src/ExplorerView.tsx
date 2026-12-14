import { useEffect, useMemo, useRef, useState } from 'react';
import { api, formatBytes, formatCount, type ExplorerListDto, type ExplorerRowDto } from './api';
import { ChevronIcon, FolderIcon, LinkIcon, LockIcon } from './icons';

/**
 * Explorer (docs/ui-design.md, decision 58): the default main view for choosing
 * what to scan. Breadcrumb + non-recursive quick stats + windowed rows (folders
 * first, then files, name-sorted). Navigation aborts the previous listing fetch,
 * so stale responses never land. No recursion here — that's the scan's job.
 */
export default function ExplorerView(props: { path: string; onNavigate: (path: string) => void }) {
  const { path, onNavigate } = props;
  const [listing, setListing] = useState<ExplorerListDto | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const [expandedNotes, setExpandedNotes] = useState<Set<string>>(new Set());

  useEffect(() => {
    const controller = new AbortController();
    setSelected(null);
    setExpandedNotes(new Set());
    setLoadError(null);
    api
      .explorer(path, controller.signal)
      .then((result) => {
        if (!controller.signal.aborted) setListing(result);
      })
      .catch((e: unknown) => {
        if (controller.signal.aborted || (e instanceof DOMException && e.name === 'AbortError')) return;
        setLoadError(String(e instanceof Error ? e.message : e));
      });
    return () => controller.abort();
  }, [path]);

  // Folders first, then files, name-sorted within each group (docs/ui-design.md).
  const rows = useMemo(() => {
    if (listing === null) return [];
    const collator = new Intl.Collator(undefined, { sensitivity: 'base', numeric: true });
    const sorted = [...listing.rows];
    sorted.sort((a, b) => (a.isDir === b.isDir ? collator.compare(a.name, b.name) : a.isDir ? -1 : 1));
    return sorted;
  }, [listing]);

  const toggleNote = (rowPath: string) => {
    setExpandedNotes((prev) => {
      const next = new Set(prev);
      if (next.has(rowPath)) next.delete(rowPath);
      else next.add(rowPath);
      return next;
    });
  };

  // Breadcrumb: drive root + path segments, each clickable.
  const crumbs = useMemo(() => {
    const parts: Array<{ label: string; path: string }> = [];
    const normalized = path.replace(/\//g, '\\');
    const rootMatch = /^([A-Za-z]:\\)/.exec(normalized);
    const root = rootMatch !== null ? rootMatch[1] : `${normalized.split('\\')[0]}\\`;
    parts.push({ label: root, path: root });
    let acc = root;
    for (const segment of normalized.slice(root.length).split('\\').filter((s) => s.length > 0)) {
      acc = acc.endsWith('\\') ? acc + segment : `${acc}\\${segment}`;
      parts.push({ label: segment, path: acc });
    }
    return parts;
  }, [path]);

  const isCurrentFolderLocked = listing?.accessDenied === true;
  const stats = listing?.stats;

  return (
    <div className="explorer">
      <nav className="crumbs" aria-label="Breadcrumb">
        {crumbs.map((c, i) => (
          <span key={c.path}>
            {i > 0 && <span className="crumb-sep">›</span>}
            <button className="crumb" onClick={() => onNavigate(c.path)} disabled={i === crumbs.length - 1}>
              {c.label}
            </button>
          </span>
        ))}
      </nav>

      <p className="quick-stats" aria-live="polite">
        {isCurrentFolderLocked ? (
          <>
            <LockIcon /> This folder cannot be read (access denied).
          </>
        ) : stats !== undefined ? (
          <>
            {formatCount(stats.fileCount)} files · {formatCount(stats.folderCount)} folders ·{' '}
            {formatBytes(stats.totalSize)} in this folder
          </>
        ) : loadError !== null ? (
          <span className="error">Could not load this folder: {loadError}</span>
        ) : (
          'Loading…'
        )}
      </p>

      <RowList
        rows={rows}
        hasLoaded={listing !== null}
        selected={selected}
        expandedNotes={expandedNotes}
        onSelect={(row) => (row.isDir ? onNavigate(row.path) : setSelected(row.path))}
        onToggleNote={toggleNote}
      />
    </div>
  );
}

const ROW_H = 28;
const OVERSCAN = 10;

function RowList(props: {
  rows: ExplorerRowDto[];
  hasLoaded: boolean;
  selected: string | null;
  expandedNotes: Set<string>;
  onSelect: (row: ExplorerRowDto) => void;
  onToggleNote: (path: string) => void;
}) {
  const { rows, hasLoaded, selected, expandedNotes, onSelect, onToggleNote } = props;

  // Scroll windowing (same approach as the tree): render only the viewport + overscan.
  const listRef = useRef<HTMLDivElement | null>(null);
  const [scrollTop, setScrollTop] = useState(0);
  const [viewHeight, setViewHeight] = useState(480);
  useEffect(() => {
    const measure = () => {
      if (listRef.current) setViewHeight(listRef.current.clientHeight);
    };
    measure();
    window.addEventListener('resize', measure);
    return () => window.removeEventListener('resize', measure);
  }, []);

  // Expanded lock notes live inside the scroll flow; account for their extra height.
  const rowHeights = useMemo(
    () => rows.map((r) => (r.accessDenied && expandedNotes.has(r.path) ? ROW_H + 34 : ROW_H)),
    [rows, expandedNotes],
  );
  const offsets = useMemo(() => {
    const acc: number[] = [0];
    for (let i = 0; i < rowHeights.length - 1; i++) acc.push(acc[i] + rowHeights[i]);
    return acc;
  }, [rowHeights]);

  const totalHeight = offsets.length > 0 ? offsets[offsets.length - 1] + rowHeights[rowHeights.length - 1] : 0;
  let firstVisible = 0;
  while (firstVisible < offsets.length - 1 && offsets[firstVisible + 1] <= scrollTop) firstVisible++;
  const start = Math.max(0, firstVisible - OVERSCAN);
  let end = start;
  while (end < rows.length && offsets[end] < scrollTop + viewHeight) end++;
  end = Math.min(rows.length, end + OVERSCAN);

  return (
    <div className="row-list" ref={listRef} onScroll={(e) => setScrollTop((e.target as HTMLDivElement).scrollTop)}>
      {rows.length > 0 && (
        <div style={{ height: totalHeight, position: 'relative' }}>
          <div style={{ position: 'absolute', top: offsets[start], left: 0, right: 0 }}>
            {rows.slice(start, end).map((row) => (
              <ExplorerRow
                key={row.path}
                row={row}
                noteOpen={expandedNotes.has(row.path)}
                isSelected={row.path === selected}
                onSelect={onSelect}
                onToggleNote={onToggleNote}
              />
            ))}
          </div>
        </div>
      )}
      {hasLoaded && rows.length === 0 && <p className="empty">This folder is empty.</p>}
    </div>
  );
}

function ExplorerRow(props: {
  row: ExplorerRowDto;
  noteOpen: boolean;
  isSelected: boolean;
  onSelect: (row: ExplorerRowDto) => void;
  onToggleNote: (path: string) => void;
}) {
  const { row, noteOpen, isSelected, onSelect, onToggleNote } = props;
  const locked = row.accessDenied;

  return (
    <>
      <div
        className={`xrow${row.isDir ? ' dir' : ''}${locked ? ' locked' : ''}${isSelected ? ' selected' : ''}`}
        style={{ height: ROW_H }}
        role={row.isDir ? 'button' : undefined}
        aria-disabled={locked || undefined}
        aria-selected={isSelected || undefined}
        tabIndex={locked ? -1 : 0}
        onClick={() => !locked && onSelect(row)}
        onKeyDown={(e) => {
          if (!locked && (e.key === 'Enter' || e.key === ' ')) {
            e.preventDefault();
            onSelect(row);
          }
        }}
      >
        <span className="xrow-glyph">
          {locked ? (
            <span className="glyph locked-glyph" title="Access denied">
              <LockIcon />
            </span>
          ) : row.isDir ? (
            <span className="glyph folder-glyph">
              <FolderIcon />
            </span>
          ) : (
            <span className="glyph file-glyph" aria-hidden="true" />
          )}
        </span>
        <span className="xrow-name" title={row.path}>
          {row.name}
        </span>
        {row.isReparsePoint && (
          <span className="badge link" title="Reparse point (junction/symlink) — never followed">
            <LinkIcon /> reparse
          </span>
        )}
        <span className="xrow-size">{locked || row.isDir ? '—' : formatBytes(row.size)}</span>
        <span className="xrow-modified">
          {locked || row.isDir || row.modifiedUtc.startsWith('0001') ? '' : new Date(row.modifiedUtc).toLocaleDateString()}
        </span>
        {locked && (
          <button
            className="note-toggle"
            aria-expanded={noteOpen}
            aria-label={`${noteOpen ? 'Hide' : 'Show'} details for ${row.name}`}
            onClick={(e) => {
              e.stopPropagation();
              onToggleNote(row.path);
            }}
          >
            <ChevronIcon open={noteOpen} />
          </button>
        )}
      </div>
      {locked && noteOpen && (
        <div className="lock-note" style={{ height: 34 }}>
          <LockIcon /> Access denied — Windows protects this folder; it is skipped by scans.
        </div>
      )}
    </>
  );
}

import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { api, formatBytes, formatCount, isNotFound, type ChildrenDto, type NodeDto } from './api';
import { AddToQueueButton, ProtectedLock, RiskBadge, toQueueItem } from './QueueBits';
import { ContextMenu, revealItems, useContextMenu } from './ContextMenu';
import { useWindowedRows } from './useWindowedRows';
import { useResizableColumns } from './useResizableColumns';
import PathCell from './PathCell';

const TREE_COLUMNS = [
  { key: 'name', label: 'Name', defaultWidth: 500, minWidth: 60 },
  { key: 'size', label: 'Size', defaultWidth: 80, minWidth: 48 },
  { key: 'action', label: 'Actions', defaultWidth: 104, minWidth: 100 },
];

/**
 * Lazy tree (docs/ui-design.md tree tab): expanding a folder loads exactly one
 * level via GET /api/tree/children; the browser never receives the whole tree.
 * Breadcrumb navigation; simple scroll windowing keeps large folders smooth.
 * Slice 21: re-scoped to a results-tab body — the shell owns the outer chrome.
 */
export default function TreeView(props: { scanId: string; root: string; onQueued: () => void }) {
  const { scanId, root, onQueued } = props;
  const { menu, close, rowProps, triggerProps } = useContextMenu();
  const { gridStyle, handleProps } = useResizableColumns('tree', TREE_COLUMNS);
  const [levels, setLevels] = useState<Record<string, ChildrenDto | 'loading' | 'error' | 'gone'>>({});
  const [expanded, setExpanded] = useState<Set<string>>(new Set(['']));
  const [current, setCurrent] = useState('');

  const loadLevel = useCallback(
    (path: string) => {
      setLevels((prev) => {
        if (prev[path] !== undefined) return prev;
        return { ...prev, [path]: 'loading' };
      });
      api
        .children(scanId, path)
        .then((level) => setLevels((prev) => ({ ...prev, [path]: level })))
        .catch((e: unknown) => setLevels((prev) => ({ ...prev, [path]: isNotFound(e) ? 'gone' : 'error' })));
    },
    [scanId],
  );

  useEffect(() => loadLevel(''), [loadLevel]);

  const toggle = (node: NodeDto) => {
    setCurrent(node.path);
    loadLevel(node.path);
    setExpanded((prev) => {
      const next = new Set(prev);
      if (next.has(node.path)) {
        next.delete(node.path);
      } else {
        next.add(node.path);
      }
      return next;
    });
  };

  // Breadcrumb: [scan root] + segments of the current path below it.
  const crumbs = useMemo(() => {
    const parts: Array<{ label: string; path: string }> = [{ label: root, path: '' }];
    const lowerRoot = root.toLowerCase() + '\\';
    const rel = current.toLowerCase().startsWith(lowerRoot)
      ? current.slice(root.length).replace(/^[\\/]+/, '')
      : current.replace(/^[\\/]+/, '');
    if (rel.length > 0) {
      let acc = '';
      for (const segment of rel.split(/[\\/]/)) {
        acc = acc.length === 0 ? segment : `${acc}\\${segment}`;
        parts.push({ label: segment, path: currentOfSegment(parts[0].label, acc) });
      }
    }
    return parts;
  }, [root, current]);

  const navigate = (path: string) => {
    setCurrent(path);
    loadLevel(path);
    // Keep the tree focused on the chosen folder: expand it + its ancestors only.
    const keep = new Set<string>(['']);
    for (const crumb of crumbs) {
      keep.add(crumb.path);
      if (crumb.path === path) break;
    }
    loadLevelsAlong(keep);
    setExpanded(keep);
  };

  const loadLevelsAlong = (paths: Set<string>) => {
    for (const p of paths) loadLevel(p);
  };

  // Flatten expanded nodes into windowed rows.
  const rows = useMemo(() => {
    const acc: Array<{ node: NodeDto; depth: number; isOpen: boolean }> = [];
    const walk = (path: string, depth: number) => {
      const level = levels[path];
      if (typeof level !== 'object') return;
      for (const child of level.children) {
        const isOpen = child.isDirectory && expanded.has(child.path);
        acc.push({ node: child, depth, isOpen });
        if (isOpen) walk(child.path, depth + 1);
      }
    };
    walk('', 0);
    return acc;
  }, [levels, expanded]);

  // Shared scroll windowing (decision 75): only viewport rows + overscan are in the DOM.
  const ROW_H = 26;
  const listRef = useRef<HTMLDivElement | null>(null);
  const { start, end, topOffset, totalHeight, onScroll } = useWindowedRows({
    count: rows.length,
    rowHeight: ROW_H,
    scrollRef: listRef,
  });
  const visible = rows.slice(start, end);

  const rootLevel = levels[''];
  const isObj = (l: ChildrenDto | 'loading' | 'error' | 'gone' | undefined): l is ChildrenDto =>
    typeof l === 'object';

  return (
    <div className="tree-tab">
      <nav className="crumbs" aria-label="Breadcrumb">
          {crumbs.map((c, i) => (
            <span key={`${c.path}|${i}`}>
              {i > 0 && <span className="crumb-sep"> &gt; </span>}
              <button className="crumb" onClick={() => navigate(c.path)} disabled={c.path === current}>
                {c.label}
              </button>
            </span>
          ))}
      </nav>

      {isObj(rootLevel) && (
        <p className="tree-summary">
          {formatBytes(rootLevel.totalSize)}
          {` · ${formatCount(rootLevel.children.length)} items at this level`}
          {!rootLevel.isComplete && ' · incomplete (errors during scan)'}
        </p>
      )}

      <div className="result-table tree-table" style={gridStyle}>
        <div className="result-head" style={gridStyle}>
          <span className="col-name">
            <span className="col-label">Name</span>
            <span {...handleProps(0, 'Name')} />
          </span>
          <span className="col-size">
            <span className="col-label">Size</span>
            <span {...handleProps(1, 'Size')} />
          </span>
          <span className="col-action" aria-label="Actions" />
        </div>
        <div className="tree-list" ref={listRef} onScroll={onScroll}>
          <div style={{ height: totalHeight, position: 'relative' }}>
            <div style={{ position: 'absolute', top: topOffset, left: 0, right: 0 }}>
              {visible.map(({ node, depth, isOpen }, i) => (
                <div
                  key={`${node.path}|${i}`}
                  className={`result-row tree-row ${node.isDirectory ? 'dir' : 'file'}`}
                  style={{ height: ROW_H, ...gridStyle }}
                  onClick={() => node.isDirectory && toggle(node)}
                  tabIndex={0}
                  {...rowProps(revealItems(node.path, node.isDirectory))}
                >
                  <span className="col-name tree-name" style={{ paddingLeft: depth * 18 }}>
                    <span className="tree-caret">{node.isDirectory ? (isOpen ? '▾' : '▸') : ''}</span>
                    <PathCell path={node.path} />
                    {levels[node.path] === 'loading' && <span className="muted">…</span>}
                    {node.isReparsePoint && <span className="badge link">link</span>}
                    {node.hasErrors && <span className="badge warn">⚠</span>}
                  </span>
                  <span className="col-size">{formatBytes(node.isDirectory ? node.totalSize : node.fileSize)}</span>
                  <span className="col-action">
                    {node.isProtected ? (
                      <ProtectedLock />
                    ) : (
                      <>
                        <RiskBadge risk="review" />
                        <AddToQueueButton
                        items={[
                          toQueueItem(
                            { path: node.path, isDirectory: node.isDirectory, size: node.isDirectory ? node.totalSize : node.fileSize },
                            scanId,
                          ),
                        ]}
                        onQueued={onQueued}
                      />
                      </>
                    )}
                    <button
                      type="button"
                      className="row-menu-btn"
                      aria-label={`Actions for ${node.name}`}
                      title="Actions"
                      {...triggerProps(revealItems(node.path, node.isDirectory))}
                    >
                      ⋯
                    </button>
                  </span>
                </div>
              ))}
            </div>
          </div>

          {rows.length === 0 && (
            <p className="empty">
              {rootLevel === 'error' ? 'Could not load the scan result.' :
               rootLevel === 'gone' ? 'These results are no longer in memory (the host restarted or the scan tree was evicted) — rescan from the sidebar history.' :
               rootLevel === 'loading' ? 'Loading…' :
               'This folder is empty.'}
            </p>
          )}
        </div>
      </div>
      <ContextMenu menu={menu} onClose={close} />
    </div>
  );
}

function currentOfSegment(rootLabel: string, relative: string): string {
  return relative.length === 0 ? rootLabel : `${rootLabel}\\${relative}`;
}

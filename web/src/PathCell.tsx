/**
 * Path cell with middle ellipsis (slice 35, decision 82): the directory part is the
 * flexible part and truncates with a leading ellipsis (`direction: rtl` trick); the
 * file/folder name is a separate non-shrinking span so it is never shortened to fit.
 * The full path stays on hover (`title`) and in the row context menu's Copy path.
 */
export interface PathParts {
  dir: string;
  sep: string;
  name: string;
}

export function splitPath(path: string): PathParts {
  if (path.length === 0) return { dir: '', sep: '', name: '' };
  let end = path.length;
  while (end > 1 && (path[end - 1] === '\\' || path[end - 1] === '/')) end--;
  const trimmed = path.slice(0, end);
  const idx = Math.max(trimmed.lastIndexOf('\\'), trimmed.lastIndexOf('/'));
  if (idx < 0) return { dir: '', sep: '', name: trimmed };
  const sep = trimmed[idx];
  const dir = trimmed.slice(0, idx);
  const name = trimmed.slice(idx + 1);
  if (dir.length === 0) return { dir: sep, sep: '', name };
  return { dir, sep, name };
}

export default function PathCell(props: { path: string; display?: string; className?: string }) {
  const { path, display, className } = props;
  const { dir, sep, name } = splitPath(display ?? path);
  return (
    <span className={`path-cell${className ? ` ${className}` : ''}`} title={path}>
      {dir.length > 0 && <span className="path-dir">{dir}</span>}
      <span className="path-name">
        {sep}
        {name}
      </span>
    </span>
  );
}

import { useCallback, useEffect, useRef, useState } from 'react';
import type { HTMLAttributes, MouseEvent as ReactMouseEvent } from 'react';
import { api } from './api';
import { showToast } from './Toast';

/**
 * Shared row context menu (slice 32, decision 76): plain React, rendered in place (no
 * portal), closes on Escape / outside click / window blur, arrow-key navigable. Opened
 * by right-click, the Menu key / Shift+F10 on a focused row, or the row's ⋯ button.
 */

export interface MenuItem {
  label: string;
  onSelect: () => void;
}

export interface MenuState {
  x: number;
  y: number;
  items: MenuItem[];
}

/** Non-destructive reveal; a refused launch shows the inline message instead of doing nothing. */
export async function revealPath(path: string): Promise<void> {
  try {
    await api.reveal(path);
  } catch {
    showToast('Could not open Explorer');
  }
}

export async function copyPath(path: string): Promise<void> {
  try {
    await navigator.clipboard.writeText(path);
    showToast('Path copied');
  } catch {
    showToast('Could not copy path');
  }
}

/** Menu items for one row: the reveal label depends on folder vs file. */
export function revealItems(path: string, isDirectory: boolean): MenuItem[] {
  return [
    {
      label: isDirectory ? 'Open in File Explorer' : 'Show in File Explorer',
      onSelect: () => void revealPath(path),
    },
    { label: 'Copy path', onSelect: () => void copyPath(path) },
  ];
}

export function useContextMenu() {
  const [menu, setMenu] = useState<MenuState | null>(null);
  const close = useCallback(() => setMenu(null), []);

  const rowProps = (items: MenuItem[]): HTMLAttributes<HTMLDivElement> => ({
    onContextMenu: (e: ReactMouseEvent<HTMLDivElement>) => {
      e.preventDefault();
      e.stopPropagation();
      setMenu({ x: e.clientX, y: e.clientY, items });
    },
    onKeyDown: (e) => {
      if (e.key === 'ContextMenu' || (e.shiftKey && e.key === 'F10')) {
        e.preventDefault();
        const rect = (e.currentTarget as HTMLElement).getBoundingClientRect();
        setMenu({ x: rect.left + 24, y: rect.bottom, items });
      }
    },
  });

  const triggerProps = (items: MenuItem[]) => ({
    onClick: (e: ReactMouseEvent<HTMLButtonElement>) => {
      e.stopPropagation();
      const rect = e.currentTarget.getBoundingClientRect();
      setMenu({ x: rect.left, y: rect.bottom + 2, items });
    },
    'aria-haspopup': 'menu' as const,
  });

  return { menu, close, rowProps, triggerProps };
}

const MENU_WIDTH = 200;
const ITEM_HEIGHT = 32;

export function ContextMenu({ menu, onClose }: { menu: MenuState | null; onClose: () => void }) {
  const ref = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    if (menu === null) return undefined;
    const onDocDown = (e: MouseEvent) => {
      if (ref.current && !ref.current.contains(e.target as Node)) onClose();
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        e.stopPropagation();
        onClose();
      }
    };
    const onBlur = () => onClose();
    document.addEventListener('mousedown', onDocDown, true);
    document.addEventListener('keydown', onKey, true);
    window.addEventListener('blur', onBlur);
    ref.current?.querySelector<HTMLButtonElement>('[role="menuitem"]')?.focus();
    return () => {
      document.removeEventListener('mousedown', onDocDown, true);
      document.removeEventListener('keydown', onKey, true);
      window.removeEventListener('blur', onBlur);
    };
  }, [menu, onClose]);

  if (menu === null) return null;

  const x = Math.max(4, Math.min(menu.x, window.innerWidth - MENU_WIDTH - 4));
  const y = Math.max(4, Math.min(menu.y, window.innerHeight - menu.items.length * ITEM_HEIGHT - 4));

  const onKeyDown = (e: React.KeyboardEvent<HTMLDivElement>) => {
    const items = [...(ref.current?.querySelectorAll<HTMLButtonElement>('[role="menuitem"]') ?? [])];
    if (items.length === 0) return;
    const idx = items.indexOf(document.activeElement as HTMLButtonElement);
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      items[(idx + 1) % items.length].focus();
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      items[(idx - 1 + items.length) % items.length].focus();
    } else if (e.key === 'Home') {
      e.preventDefault();
      items[0].focus();
    } else if (e.key === 'End') {
      e.preventDefault();
      items[items.length - 1].focus();
    } else if (e.key === 'Tab') {
      e.preventDefault();
      onClose();
    }
  };

  return (
    <div ref={ref} className="context-menu" role="menu" style={{ left: x, top: y, width: MENU_WIDTH }} onKeyDown={onKeyDown}>
      {menu.items.map((item) => (
        <button
          key={item.label}
          type="button"
          role="menuitem"
          className="context-menu-item"
          onClick={() => {
            onClose();
            item.onSelect();
          }}
        >
          {item.label}
        </button>
      ))}
    </div>
  );
}

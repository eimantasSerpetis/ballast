import { useState } from 'react';
import { api, type QueueAddItem, type QueueAddResultDto } from './api';
import { LockIcon } from './icons';

/** One manually picked row (stats/filters/tree): no rule behind it, so it queues as review risk. */
export function toQueueItem(
  row: { path: string; isDirectory: boolean; size: number },
  scanId: string,
  risk: QueueAddItem['risk'] = 'review',
): QueueAddItem {
  return { path: row.path, isDirectory: row.isDirectory, bytes: row.size, risk, sourceScanId: scanId };
}

/** Risk badge shared by every queueable row (safe/review/risky — decision 48 color-on-data). */
export function RiskBadge({ risk }: { risk: string }) {
  return <span className={`badge risk-${risk}`}>{risk === 'safe' ? 'Safe' : risk === 'review' ? 'Review' : 'Risky'}</span>;
}

/** Protected rows show this glyph instead of the add button — the server also rejects them. */
export function ProtectedLock() {
  return (
    <span className="add-lock" title="Protected system path — never queued" aria-label="Protected system path">
      <LockIcon />
    </span>
  );
}

type AddState = 'idle' | 'busy' | 'added' | 'queued' | 'error';

/**
 * Add-to-queue button shared by every surface (Stats / Filters / Tree / Suggestions):
 * queues the given items, refreshes the sidebar badge via onQueued, and flashes the
 * outcome ("added" or "already queued") briefly. Protected items are handled by the
 * caller (lock glyph, no button); the server rejects them regardless.
 */
export function AddToQueueButton(props: { items: QueueAddItem[]; onQueued: () => void; label?: string }) {
  const { items, onQueued, label } = props;
  const [state, setState] = useState<AddState>('idle');

  const add = () => {
    if (items.length === 0 || state === 'busy') return;
    setState('busy');
    api
      .queueAdd(items)
      .then((result: QueueAddResultDto) => {
        onQueued();
        setState(result.addedCount > 0 ? 'added' : 'queued');
        setTimeout(() => setState('idle'), 1500);
      })
      .catch((e: unknown) => {
        onQueued();
        setState('error');
        setTimeout(() => setState('idle'), 2500);
        console.error('Add to queue failed:', e);
      });
  };

  const text =
    label ??
    (state === 'busy' ? '…' : state === 'added' ? '✓' : state === 'queued' ? '✓' : state === 'error' ? '!' : '+');

  return (
    <button
      className={`add-queue${state !== 'idle' ? ' busy' : ''}`}
      onClick={(e) => {
        e.stopPropagation(); // tree rows toggle expand on click — keep [+]-clicks local
        add();
      }}
      disabled={items.length === 0}
      title={state === 'error' ? 'Add failed — see console' : 'Add to cleanup queue'}
      aria-label="Add to cleanup queue"
    >
      {text}
    </button>
  );
}
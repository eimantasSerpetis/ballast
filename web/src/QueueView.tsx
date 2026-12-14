/**
 * Queue page placeholder (slice 21): real queue content arrives with slices 23–24.
 * Shows the design-doc empty state until then.
 */
export default function QueueView() {
  return (
    <div className="queue-page">
      <h1>Queue</h1>
      <p className="empty">
        Nothing queued yet. Add items from Suggestions, stats lists, or the tree — the queue arrives in an
        upcoming slice.
      </p>
    </div>
  );
}

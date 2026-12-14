// Inline SVG icons (docs/ui-design.md: no icon packages). All currentColor, 16px box.

export function LockIcon() {
  return (
    <svg width="14" height="14" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true">
      <path d="M4.5 7V5a3.5 3.5 0 1 1 7 0v2h.5A1.5 1.5 0 0 1 13.5 8.5v5A1.5 1.5 0 0 1 12 15H4a1.5 1.5 0 0 1-1.5-1.5v-5A1.5 1.5 0 0 1 4 7h.5Zm1.5 0h4V5a2 2 0 1 0-4 0v2Z" />
    </svg>
  );
}

export function LinkIcon() {
  return (
    <svg width="14" height="14" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true">
      <path d="M6.5 9.5a3 3 0 0 0 4.24 0l2.5-2.5a3 3 0 1 0-4.24-4.24l-1.1 1.1 1.06 1.06 1.1-1.1a1.5 1.5 0 0 1 2.12 2.12l-2.5 2.5a1.5 1.5 0 0 1-2.12 0L6.5 9.5Zm3-3a3 3 0 0 0-4.24 0l-2.5 2.5a3 3 0 1 0 4.24 4.24l1.1-1.1-1.06-1.06-1.1 1.1a1.5 1.5 0 0 1-2.12-2.12l2.5-2.5a1.5 1.5 0 0 1 2.12 0L9.5 6.5Z" />
    </svg>
  );
}

export function FolderIcon() {
  return (
    <svg width="14" height="14" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true">
      <path d="M1.5 3.5A1.5 1.5 0 0 1 3 2h3.2c.4 0 .78.16 1.06.44L8.5 3.5H13A1.5 1.5 0 0 1 14.5 5v7A1.5 1.5 0 0 1 13 13.5H3A1.5 1.5 0 0 1 1.5 12v-8.5Z" />
    </svg>
  );
}

export function ChevronIcon({ open }: { open: boolean }) {
  return (
    <svg
      width="12"
      height="12"
      viewBox="0 0 16 16"
      fill="currentColor"
      aria-hidden="true"
      style={{ transform: open ? 'rotate(90deg)' : 'none', transition: 'transform 0.1s' }}
    >
      <path d="M5.5 3.5 11 8l-5.5 4.5v-9Z" />
    </svg>
  );
}

export function DriveIcon() {
  return (
    <svg width="14" height="14" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true">
      <path d="M2 9.5A1.5 1.5 0 0 1 3.5 8h9A1.5 1.5 0 0 1 14 9.5v3a1.5 1.5 0 0 1-1.5 1.5h-9A1.5 1.5 0 0 1 2 12.5v-3Zm1 3.5h10v-1H3v1ZM4.6 1.9A1.5 1.5 0 0 1 5.9 1h4.2c.58 0 1.1.33 1.35.86L13.4 6H2.6l2-4.1Z" />
    </svg>
  );
}

export function QueueIcon() {
  return (
    <svg width="14" height="14" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true">
      <path d="M2 3h9v1.5H2V3Zm0 4.25h9v1.5H2v-1.5ZM2 11.5h6V13H2v-1.5ZM12.6 8.4l2.4 2.1-2.4 2.1-.8-.9 1-1.2-1-1.2.8-.9Z" />
    </svg>
  );
}

export function HistoryIcon() {
  return (
    <svg width="14" height="14" viewBox="0 0 16 16" fill="currentColor" aria-hidden="true">
      <path d="M8 1a7 7 0 1 1-6.7 9H3a6 6 0 1 0 .3-4H5v1.5L2 5.5 5 3.5V5h-.7A7 7 0 0 1 8 1Zm-.5 3h1v4.2l3 1.8-.5.9-3.5-2.1V4Z" />
    </svg>
  );
}

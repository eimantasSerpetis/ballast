import { useEffect, useState } from 'react';

/**
 * Minimal inline toast (slice 32): one module-level listener renders a status line in the
 * corner. Used for reveal/copy feedback ("Could not open Explorer") so views don't need
 * to thread message state through every row.
 */
type Listener = (message: string) => void;
let listener: Listener | null = null;

export function showToast(message: string): void {
  listener?.(message);
}

export function ToastHost() {
  const [message, setMessage] = useState<string | null>(null);

  useEffect(() => {
    let timer: number | undefined;
    listener = (next) => {
      setMessage(next);
      window.clearTimeout(timer);
      timer = window.setTimeout(() => setMessage(null), 3000);
    };
    return () => {
      listener = null;
      window.clearTimeout(timer);
    };
  }, []);

  if (message === null) return null;
  return (
    <div className="toast" role="status" aria-live="polite">
      {message}
    </div>
  );
}

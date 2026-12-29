import { useCallback, useEffect, useMemo, useState, type RefObject, type UIEvent } from 'react';

/**
 * Shared scroll windowing (slice 31, decision 75): returns the visible row range
 * (viewport + overscan) for a scroll container so long lists only put the visible
 * rows in the DOM. Keeps theme toggles instant regardless of list length.
 *
 * Rows may have a fixed height or a per-row height function (e.g. Explorer lock notes).
 * The container must be a bounded scroll element (overflow-y: auto with a height).
 */
export function useWindowedRows(params: {
  count: number;
  rowHeight: number | ((index: number) => number);
  scrollRef: RefObject<HTMLDivElement | null>;
  overscan?: number;
  resetKey?: unknown;
}) {
  const { count, rowHeight, scrollRef, overscan = 10, resetKey } = params;
  const [scrollTop, setScrollTop] = useState(0);
  const [viewHeight, setViewHeight] = useState(480);

  // Measure the container (and follow resizes); runs every render so it also picks
  // up a container that only mounts once data arrives.
  useEffect(() => {
    const el = scrollRef.current;
    if (!el) return;
    const measure = () => setViewHeight(el.clientHeight || 480);
    measure();
    const observer = typeof ResizeObserver !== 'undefined' ? new ResizeObserver(measure) : null;
    observer?.observe(el);
    window.addEventListener('resize', measure);
    return () => {
      observer?.disconnect();
      window.removeEventListener('resize', measure);
    };
  });

  // Reset to the top when the list identity changes (filter/view switch).
  useEffect(() => {
    setScrollTop(0);
    if (scrollRef.current) scrollRef.current.scrollTop = 0;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [resetKey]);

  const variable = typeof rowHeight !== 'number';
  const offsets = useMemo(() => {
    if (!variable) return null;
    const fn = rowHeight as (index: number) => number;
    const acc = new Array<number>(count + 1);
    acc[0] = 0;
    for (let i = 0; i < count; i++) acc[i + 1] = acc[i] + fn(i);
    return acc;
  }, [count, rowHeight, variable]);

  const onScroll = useCallback((event: UIEvent<HTMLDivElement>) => {
    setScrollTop(event.currentTarget.scrollTop);
  }, []);

  if (offsets) {
    const totalHeight = offsets[count];
    let first = 0;
    while (first < count && offsets[first + 1] <= scrollTop) first++;
    const start = Math.max(0, first - overscan);
    let end = start;
    while (end < count && offsets[end] < scrollTop + viewHeight) end++;
    end = Math.min(count, end + overscan);
    return { start, end, topOffset: offsets[start], totalHeight, onScroll };
  }

  const height = rowHeight as number;
  const start = Math.max(0, Math.floor(scrollTop / height) - overscan);
  const end = Math.min(count, Math.ceil((scrollTop + viewHeight) / height) + overscan);
  return { start, end, topOffset: start * height, totalHeight: count * height, onScroll };
}

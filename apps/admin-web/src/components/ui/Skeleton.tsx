import type { CSSProperties } from 'react';

export interface SkeletonProps {
  width?: string | number;
  height?: string | number;
  circle?: boolean;
  className?: string;
  style?: CSSProperties;
}

export function Skeleton({ width, height, circle, className, style }: SkeletonProps) {
  const merged: CSSProperties = {
    width,
    height,
    ...(circle ? { borderRadius: '50%' } : {}),
    ...style,
  };
  return <span className={`skeleton ${className ?? ''}`.trim()} style={merged} aria-hidden="true" />;
}

export function StatsSkeleton({ count = 4 }: { count?: number }) {
  return (
    <div className="skeleton-card-grid" aria-hidden="true">
      {Array.from({ length: count }, (_, index) => (
        <div key={index} className="skeleton skeleton-stat" />
      ))}
    </div>
  );
}

export function TableSkeleton({ rows = 6, columns = 4 }: { rows?: number; columns?: number }) {
  return (
    <div className="skeleton-table" aria-hidden="true">
      {Array.from({ length: rows }, (_, rowIndex) => (
        <div
          key={rowIndex}
          className="skeleton-table__row"
          style={{ gridTemplateColumns: `repeat(${columns}, minmax(0, 1fr))` }}
        >
          {Array.from({ length: columns }, (_, columnIndex) => (
            <span
              key={columnIndex}
              className="skeleton skeleton--text"
              style={{ width: columnIndex === 0 ? '78%' : '52%', height: 12, margin: 0 }}
            />
          ))}
        </div>
      ))}
    </div>
  );
}

export function ChartSkeleton() {
  return <div className="skeleton skeleton-chart" aria-hidden="true" />;
}

export function PageSkeleton() {
  return (
    <div className="skeleton-page" aria-busy="true" aria-label="Загрузка страницы">
      <div>
        <Skeleton width="42%" height={28} />
        <Skeleton width="62%" height={14} style={{ marginTop: 12 }} />
      </div>
      <StatsSkeleton />
      <div className="skeleton skeleton-chart" />
    </div>
  );
}

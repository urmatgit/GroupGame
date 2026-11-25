import { ChevronLeft, ChevronRight } from 'lucide-react';
import { ru } from '@/i18n';
import { pageItems, pageRange } from '@/lib/table';
import { cx } from './Card';

export interface PaginationProps {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  onPageChange: (page: number) => void;
  onPageSizeChange?: (pageSize: number) => void;
  pageSizeOptions?: number[];
}

export function Pagination({
  page,
  pageSize,
  totalCount,
  totalPages,
  onPageChange,
  onPageSizeChange,
  pageSizeOptions = [10, 20, 50, 100],
}: PaginationProps) {
  const range = pageRange(page, pageSize, totalCount);
  const items = pageItems(page, totalPages);

  return (
    <div className="pagination">
      <div className="pagination__info">
        {ru.table.shown} {range.from}–{range.to} {ru.table.of} {range.total}
        {onPageSizeChange ? (
          <div className="pagination__size" style={{ marginTop: 6 }}>
            <label htmlFor="pagination-size">{ru.table.rowsPerPage}</label>
            <select
              id="pagination-size"
              className="select"
              value={pageSize}
              onChange={(event) => onPageSizeChange(Number(event.target.value))}
            >
              {pageSizeOptions.map((option) => (
                <option key={option} value={option}>
                  {option}
                </option>
              ))}
            </select>
          </div>
        ) : null}
      </div>

      <nav className="pagination__controls" aria-label={ru.common.page}>
        <button
          type="button"
          className="pagination__page"
          aria-label={ru.common.prev}
          disabled={page <= 1}
          onClick={() => onPageChange(page - 1)}
        >
          <ChevronLeft size={16} aria-hidden="true" />
        </button>
        {items.map((item, index) =>
          item === 'ellipsis' ? (
            <span key={`ellipsis-${index}`} className="pagination__ellipsis" aria-hidden="true">
              …
            </span>
          ) : (
            <button
              key={item}
              type="button"
              className={cx('pagination__page', item === page && 'pagination__page--active')}
              aria-current={item === page ? 'page' : undefined}
              aria-label={`${ru.common.page} ${item}`}
              onClick={() => onPageChange(item)}
            >
              {item}
            </button>
          ),
        )}
        <button
          type="button"
          className="pagination__page"
          aria-label={ru.common.next}
          disabled={page >= totalPages}
          onClick={() => onPageChange(page + 1)}
        >
          <ChevronRight size={16} aria-hidden="true" />
        </button>
      </nav>
    </div>
  );
}

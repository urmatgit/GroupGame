import type { ReactNode } from 'react';
import { ArrowDown, ArrowUp, ArrowUpDown } from 'lucide-react';
import { ru } from '@/i18n';
import { nextSort, sortRows, type SortState } from '@/lib/table';
import { cx } from './Card';

export interface Column<T> {
  key: string;
  header: string;
  render: (row: T) => ReactNode;
  /** Значение для клиентской сортировки; без него колонка не сортируется. */
  sortValue?: (row: T) => unknown;
  width?: string;
  align?: 'left' | 'center' | 'right';
  className?: string;
  headerClassName?: string;
}

export interface DataTableProps<T> {
  columns: Column<T>[];
  rows: T[];
  rowKey: (row: T) => string;
  sort?: SortState | null;
  onSortChange?: (sort: SortState | null) => void;
  onRowClick?: (row: T) => void;
  caption?: string;
  empty?: ReactNode;
  footer?: ReactNode;
}

export function DataTable<T>({
  columns,
  rows,
  rowKey,
  sort,
  onSortChange,
  onRowClick,
  caption,
  empty,
  footer,
}: DataTableProps<T>) {
  const sortedRows = (() => {
    if (!sort) return rows;
    const column = columns.find((item) => item.key === sort.key);
    if (!column?.sortValue) return rows;
    return sortRows(rows, column.sortValue, sort.direction);
  })();

  return (
    <div className="table-wrap">
      <table className="table">
        {caption ? <caption className="sr-only">{caption}</caption> : null}
        <thead>
          <tr>
            {columns.map((column) => {
              const active = sort?.key === column.key;
              const sortable = Boolean(column.sortValue && onSortChange);
              const ariaSort = active ? (sort?.direction === 'asc' ? 'ascending' : 'descending') : 'none';
              return (
                <th
                  key={column.key}
                  scope="col"
                  style={column.width ? { width: column.width } : undefined}
                  className={column.headerClassName}
                  aria-sort={sortable ? ariaSort : undefined}
                >
                  {sortable ? (
                    <button
                      type="button"
                      className={cx('th-sort', active && 'th-sort--active')}
                      onClick={() => onSortChange?.(nextSort(sort ?? null, column.key))}
                      title={active && sort?.direction === 'asc' ? ru.common.sortDesc : ru.common.sortAsc}
                    >
                      {column.header}
                      {active ? (
                        sort?.direction === 'asc' ? (
                          <ArrowUp size={13} className="th-sort__icon" aria-hidden="true" />
                        ) : (
                          <ArrowDown size={13} className="th-sort__icon" aria-hidden="true" />
                        )
                      ) : (
                        <ArrowUpDown size={13} className="th-sort__icon" aria-hidden="true" />
                      )}
                    </button>
                  ) : (
                    column.header
                  )}
                </th>
              );
            })}
          </tr>
        </thead>
        <tbody>
          {sortedRows.length === 0 ? (
            <tr>
              <td colSpan={columns.length}>{empty ?? <div className="table-empty">{ru.table.emptyTitle}</div>}</td>
            </tr>
          ) : (
            sortedRows.map((row) => (
              <tr
                key={rowKey(row)}
                className={cx(onRowClick && 'is-clickable')}
                onClick={onRowClick ? () => onRowClick(row) : undefined}
                tabIndex={onRowClick ? 0 : undefined}
                onKeyDown={
                  onRowClick
                    ? (event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          onRowClick(row);
                        }
                      }
                    : undefined
                }
              >
                {columns.map((column) => (
                  <td
                    key={column.key}
                    className={column.className}
                    style={
                      column.align
                        ? { textAlign: column.align }
                        : undefined
                    }
                  >
                    {column.render(row)}
                  </td>
                ))}
              </tr>
            ))
          )}
        </tbody>
        {footer ? <tfoot>{footer}</tfoot> : null}
      </table>
    </div>
  );
}

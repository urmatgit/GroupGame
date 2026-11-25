import type { ReactNode } from 'react';
import type { Tone } from '@/lib/status';
import { cx } from './Card';

export interface BadgeProps {
  children: ReactNode;
  tone?: Tone;
  dot?: boolean;
  outline?: boolean;
  className?: string;
}

export function Badge({ children, tone = 'neutral', dot = false, outline = false, className }: BadgeProps) {
  return (
    <span className={cx('badge', `badge--${tone}`, outline && 'badge--outline', className)}>
      {dot ? <span className="badge__dot" aria-hidden="true" /> : null}
      {children}
    </span>
  );
}

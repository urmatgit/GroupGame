import type { ReactNode } from 'react';
import { AlertTriangle } from 'lucide-react';
import { ru } from '@/i18n';
import { Button } from './Button';
import { Modal } from './Modal';

export interface ConfirmDialogProps {
  open: boolean;
  title: string;
  description?: string;
  confirmLabel: string;
  cancelLabel?: string;
  tone?: 'danger' | 'primary';
  loading?: boolean;
  onConfirm: () => void;
  onClose: () => void;
  children?: ReactNode;
}

export function ConfirmDialog({
  open,
  title,
  description,
  confirmLabel,
  cancelLabel = ru.common.cancel,
  tone = 'danger',
  loading = false,
  onConfirm,
  onClose,
  children,
}: ConfirmDialogProps) {
  return (
    <Modal
      open={open}
      onClose={onClose}
      title={title}
      size="sm"
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={loading}>
            {cancelLabel}
          </Button>
          <Button variant={tone === 'danger' ? 'danger' : 'primary'} loading={loading} onClick={onConfirm}>
            {confirmLabel}
          </Button>
        </>
      }
    >
      {tone === 'danger' ? (
        <div className="modal__alert">
          <AlertTriangle size={20} aria-hidden="true" style={{ flexShrink: 0 }} />
          <span>{description ?? ru.common.confirmAction}</span>
        </div>
      ) : description ? (
        <p className="muted" style={{ lineHeight: 1.6 }}>
          {description}
        </p>
      ) : null}
      {children ? <div style={{ marginTop: 16 }}>{children}</div> : null}
    </Modal>
  );
}

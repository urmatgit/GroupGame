import type {
  AccountStatus,
  ComplaintStatus,
  GameStatus,
  SubscriptionStatus,
  TemplateStatus,
} from '@/api/types';

export type Tone = 'neutral' | 'info' | 'success' | 'warning' | 'danger';

export function accountStatusTone(status: AccountStatus | string): Tone {
  switch (status) {
    case 'Active':
      return 'success';
    case 'Suspended':
      return 'warning';
    case 'Blocked':
      return 'danger';
    default:
      return 'neutral';
  }
}

export function gameStatusTone(status: GameStatus | string): Tone {
  switch (status) {
    case 'Open':
      return 'success';
    case 'Full':
      return 'info';
    case 'InProgress':
      return 'warning';
    case 'Draft':
      return 'neutral';
    case 'Completed':
      return 'info';
    case 'Cancelled':
      return 'danger';
    default:
      return 'neutral';
  }
}

export function templateStatusTone(status: TemplateStatus | string): Tone {
  switch (status) {
    case 'Active':
      return 'success';
    case 'Paused':
      return 'warning';
    case 'Archived':
      return 'neutral';
    default:
      return 'neutral';
  }
}

export function complaintStatusTone(status: ComplaintStatus | string): Tone {
  switch (status) {
    case 'New':
      return 'danger';
    case 'InReview':
      return 'warning';
    case 'Resolved':
      return 'success';
    case 'Rejected':
      return 'neutral';
    default:
      return 'neutral';
  }
}

export function subscriptionStatusTone(status: SubscriptionStatus | string): Tone {
  switch (status) {
    case 'Active':
      return 'success';
    case 'Pending':
      return 'info';
    case 'PendingApproval':
      return 'warning';
    case 'Suspended':
      return 'warning';
    case 'Cancelled':
      return 'warning';
    case 'Expired':
      return 'danger';
    default:
      return 'neutral';
  }
}

export function roleTone(role: string): Tone {
  switch (role) {
    case 'Administrator':
      return 'danger';
    case 'Moderator':
      return 'warning';
    default:
      return 'neutral';
  }
}

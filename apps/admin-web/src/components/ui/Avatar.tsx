import { initials } from '@/lib/format';

export interface AvatarProps {
  firstName?: string | null;
  lastName?: string | null;
  name?: string | null;
  size?: 'sm' | 'md' | 'lg';
  photoUrl?: string | null;
}

export function Avatar({ firstName, lastName, name, size = 'md', photoUrl }: AvatarProps) {
  const parts = (name ?? '').split(' ').filter(Boolean);
  const label =
    firstName || lastName
      ? initials(firstName, lastName)
      : initials(parts[0] ?? '', parts[1] ?? '');
  const sizeClass = size === 'sm' ? 'avatar--sm' : size === 'lg' ? 'avatar--lg' : '';

  if (photoUrl) {
    return (
      <img
        src={photoUrl}
        alt={name ?? `${firstName ?? ''} ${lastName ?? ''}`.trim()}
        className={`avatar ${sizeClass}`.trim()}
        style={{ objectFit: 'cover' }}
      />
    );
  }

  return (
    <span className={`avatar ${sizeClass}`.trim()} aria-hidden="true">
      {label}
    </span>
  );
}

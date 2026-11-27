import { initials } from '@/lib/format';
import { resolveMediaUrl } from '@/lib/media';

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

  const resolved = resolveMediaUrl(photoUrl);
  if (resolved) {
    return (
      <img
        src={resolved}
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

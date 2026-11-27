import { API_BASE_URL } from '@/api/client';

/** Абсолютный URL для загруженных файлов: API отдаёт относительный `/uploads/...`. */
export function resolveMediaUrl(value: string | null | undefined): string | null {
  if (!value) return null;
  if (/^https?:\/\//i.test(value)) return value;
  try {
    const origin = new URL(API_BASE_URL).origin;
    return `${origin}${value.startsWith('/') ? value : `/${value}`}`;
  } catch {
    return value;
  }
}

/**
 * Абсолютный URL загруженного файла. Backend отдаёт относительный `/uploads/...`;
 * в dev он проксируется Vite, в production API может быть на отдельном домене —
 * тогда берём origin из VITE_API_BASE_URL.
 */
export function resolveMediaUrl(value: string | null | undefined): string | null {
  if (!value) return null;
  if (/^https?:\/\//i.test(value)) return value;
  const apiBase = import.meta.env.VITE_API_BASE_URL as string | undefined;
  if (apiBase && /^https?:\/\//i.test(apiBase)) {
    try {
      return `${new URL(apiBase).origin}${value.startsWith('/') ? value : `/${value}`}`;
    } catch {
      return value;
    }
  }
  return value;
}

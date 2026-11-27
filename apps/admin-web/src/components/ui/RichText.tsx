import { markdownToHtml } from '@/lib/markdown';

/** Безопасный HTML из Markdown-описания: форматирование без внешних библиотек. */
export function RichText({ text, className = '' }: { text: string | null | undefined; className?: string }) {
  const html = markdownToHtml(text);
  if (!html) return null;
  return <div className={`rich-text ${className}`.trim()} dangerouslySetInnerHTML={{ __html: html }} />;
}

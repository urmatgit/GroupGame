import { useQuery } from '@tanstack/react-query';
import { useParams } from 'react-router-dom';
import { BootScreen } from '@/components/layout/BootScreen';
import { AppLayout } from '@/components/layout/AppLayout';
import { GuestLayout } from '@/components/layout/GuestLayout';
import { Card, CardBody } from '@/components/ui/Card';
import { PageHeader } from '@/components/ui/PageHeader';
import { PageSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { RichText } from '@/components/ui/RichText';
import { legalApi } from '@/api/endpoints';
import { useAuth } from '@/auth/AuthContext';
import { usePageTitle } from '@/hooks/useUi';
import { ru } from '@/i18n';

export function LegalDocumentPage() {
  const { code = '' } = useParams<{ code: string }>();
  const query = useQuery({
    queryKey: ['legal', code],
    queryFn: () => legalApi.get(code),
    enabled: Boolean(code),
    staleTime: 5 * 60_000,
    retry: false,
  });
  usePageTitle(query.data?.title ?? ru.legal.title);

  if (query.isLoading) return <PageSkeleton />;
  if (query.isError) return <ErrorState error={query.error} onRetry={() => void query.refetch()} />;
  if (!query.data) {
    return <EmptyState title={ru.legal.notFound} text="" />;
  }

  const document = query.data;
  const subtitle = ru.legal.version
    .replace('{version}', document.version)
    .replace('{date}', document.effectiveDate);

  return (
    <>
      <PageHeader title={document.title} subtitle={subtitle} />
      <Card>
        <CardBody>
          <RichText text={document.content} />
        </CardBody>
      </Card>
    </>
  );
}

/** Public legal page; authenticated users keep the app shell, guests get the public shell. */
export function LegalDocumentRoute() {
  const { status } = useAuth();
  if (status === 'loading') return <BootScreen />;
  if (status === 'authenticated') {
    return (
      <AppLayout>
        <LegalDocumentPage />
      </AppLayout>
    );
  }
  return (
    <GuestLayout>
      <LegalDocumentPage />
    </GuestLayout>
  );
}

import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';

import type { ApiError } from '@/api/errors';
import { authApi } from '@/api/endpoints';
import { useAuth } from '@/auth/AuthContext';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { TextField } from '@/components/ui/Field';
import { ru } from '@/i18n';
import { useToast } from '@/components/ui/Toast';

type Props = {
  email: string;
  emailConfirmed: boolean;
  userId: string | undefined;
};

/** Подтверждение email кодом из письма. Показывается только неподтверждённым пользователям. */
export function EmailConfirmationCard({ email, emailConfirmed, userId }: Props) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const { refreshUser } = useAuth();
  const [code, setCode] = useState('');

  const resend = useMutation({
    mutationFn: () => authApi.resendConfirmation(email),
    onSuccess: () => toast.success(ru.player.profile.emailCodeSent),
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });

  const confirm = useMutation({
    mutationFn: () => authApi.confirmEmail({ userId: userId ?? '', token: code.trim() }),
    onSuccess: async () => {
      toast.success(ru.player.profile.emailConfirmedNow);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['player', 'profile'] }),
        refreshUser?.(),
      ]);
    },
    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),
  });

  if (emailConfirmed || !userId) return null;

  return (
    <Card>
      <CardHeader title={ru.player.profile.emailConfirmTitle} />
      <CardBody>
        <p className="text-sm muted">{ru.player.profile.emailConfirmText}</p>
        <div className="row-gap">
          <TextField
            label={ru.player.profile.emailCode}
            value={code}
            onChange={(event) => setCode(event.target.value)}
            autoComplete="one-time-code"
          />
          <Button
            variant="primary"
            loading={confirm.isPending}
            disabled={!code.trim()}
            onClick={() => confirm.mutate()}
          >
            {ru.player.profile.emailConfirm}
          </Button>
          <Button
            variant="ghost"
            loading={resend.isPending}
            onClick={() => resend.mutate()}
          >
            {ru.player.profile.emailResend}
          </Button>
        </div>
      </CardBody>
    </Card>
  );
}

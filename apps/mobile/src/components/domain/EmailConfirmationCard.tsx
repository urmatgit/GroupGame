import { useState } from 'react';
import { View } from 'react-native';

import { authApi } from '@/api/endpoints';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { Notice } from '@/components/ui/States';
import { TextField } from '@/components/ui/TextField';
import { colors, spacing } from '@/design/tokens';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';

type Props = {
  email: string;
  userId: string;
  onConfirmed: () => Promise<void> | void;
};

/** Подтверждение email кодом из письма (нужно для оценок). */
export function EmailConfirmationCard({ email, userId, onConfirmed }: Props) {
  const [code, setCode] = useState('');
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const resend = async (): Promise<void> => {
    setBusy(true); setError(null); setMessage(null);
    try {
      await authApi.resendConfirmation(email);
      setMessage(strings.profile.emailCodeSent);
    } catch (cause) {
      setError(describeError(cause).message);
    } finally {
      setBusy(false);
    }
  };

  const confirm = async (): Promise<void> => {
    if (!code.trim()) return;
    setBusy(true); setError(null); setMessage(null);
    try {
      await authApi.confirmEmail({ userId, token: code.trim() });
      setMessage(strings.profile.emailConfirmedNow);
      await onConfirmed();
    } catch (cause) {
      setError(describeError(cause).message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Card style={{ gap: spacing.sm }}>
      <AppText variant="h3">{strings.profile.emailConfirmTitle}</AppText>
      <AppText variant="bodySm" color={colors.muted}>{strings.profile.emailConfirmText}</AppText>
      {message ? <Notice tone="success" message={message} /> : null}
      {error ? <Notice tone="danger" message={error} /> : null}
      <TextField
        label={strings.profile.emailCode}
        value={code}
        onChangeText={setCode}
        autoCapitalize="none"
        autoCorrect={false}
      />
      <View style={{ flexDirection: 'row', gap: spacing.sm }}>
        <Button
          label={strings.profile.emailConfirm}
          loading={busy}
          disabled={!code.trim()}
          onPress={() => void confirm()}
        />
        <Button
          label={strings.profile.emailResend}
          variant="ghost"
          loading={busy}
          onPress={() => void resend()}
        />
      </View>
    </Card>
  );
}

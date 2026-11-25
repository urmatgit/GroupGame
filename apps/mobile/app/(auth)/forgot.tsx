import { useRouter } from 'expo-router';
import { MailCheck } from 'lucide-react-native';
import { useState } from 'react';

import { AuthScaffold } from '@/components/auth/AuthScaffold';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { Notice } from '@/components/ui/States';
import { TextField } from '@/components/ui/TextField';
import { colors, spacing } from '@/design/tokens';
import { authApi } from '@/api/endpoints';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';
import { isValid, validateForgotForm, type ValidationErrors } from '@/lib/validators';

export default function ForgotPasswordScreen() {
  const router = useRouter();
  const [email, setEmail] = useState('');
  const [errors, setErrors] = useState<ValidationErrors>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [sent, setSent] = useState(false);
  const [submitting, setSubmitting] = useState(false);

  const submit = async (): Promise<void> => {
    const nextErrors = validateForgotForm({ email });
    setErrors(nextErrors);
    setServerError(null);
    if (!isValid(nextErrors)) return;
    setSubmitting(true);
    try {
      await authApi.forgotPassword(email.trim());
      setSent(true);
    } catch (error) {
      setServerError(describeError(error).message);
    } finally {
      setSubmitting(false);
    }
  };

  if (sent) {
    return (
      <AuthScaffold
        title={strings.auth.forgotSentTitle}
        subtitle={strings.auth.forgotSentText}
        onBack={() => router.replace('/login')}
        footer={
          <>
            <Button label={strings.auth.resetTitle} onPress={() => router.push('/reset')} />
            <Button
              label={strings.auth.forgotBack}
              variant="secondary"
              onPress={() => router.replace('/login')}
            />
          </>
        }
      >
        <Notice
          tone="success"
          icon={MailCheck}
          title={strings.auth.forgotSentTitle}
          message={email}
        />
        <AppText variant="bodySm" color={colors.muted} align="center" style={{ marginTop: spacing.sm }}>
          {strings.auth.forgotSentText}
        </AppText>
      </AuthScaffold>
    );
  }

  return (
    <AuthScaffold
      title={strings.auth.forgotTitle}
      subtitle={strings.auth.forgotSubtitle}
      onBack={() => router.back()}
      footer={
        <Button
          label={strings.auth.forgotBack}
          variant="ghost"
          onPress={() => router.replace('/login')}
        />
      }
    >
      {serverError ? <Notice tone="danger" message={serverError} /> : null}
      <TextField
        label={strings.auth.email}
        value={email}
        onChangeText={setEmail}
        placeholder="you@example.com"
        keyboardType="email-address"
        autoCapitalize="none"
        autoComplete="email"
        textContentType="emailAddress"
        error={errors.email}
        returnKeyType="send"
        onSubmitEditing={() => void submit()}
      />
      <Button
        label={submitting ? strings.common.loading : strings.auth.forgotSubmit}
        onPress={() => void submit()}
        loading={submitting}
      />
    </AuthScaffold>
  );
}

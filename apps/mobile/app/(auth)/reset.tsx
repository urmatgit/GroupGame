import { useLocalSearchParams, useRouter } from 'expo-router';
import { KeyRound } from 'lucide-react-native';
import { useState } from 'react';

import { AuthScaffold } from '@/components/auth/AuthScaffold';
import { Button } from '@/components/ui/Button';
import { Notice } from '@/components/ui/States';
import { TextField } from '@/components/ui/TextField';
import { authApi } from '@/api/endpoints';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';
import { isValid, validateResetPasswordForm, type ValidationErrors } from '@/lib/validators';

export default function ResetPasswordScreen() {
  const router = useRouter();
  const params = useLocalSearchParams<{ email?: string }>();
  const [email, setEmail] = useState(typeof params.email === 'string' ? params.email : '');
  const [token, setToken] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [errors, setErrors] = useState<ValidationErrors>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [success, setSuccess] = useState(false);
  const [submitting, setSubmitting] = useState(false);

  const submit = async (): Promise<void> => {
    const nextErrors = validateResetPasswordForm({
      email,
      token,
      newPassword,
      confirmPassword,
    });
    setErrors(nextErrors);
    setServerError(null);
    if (!isValid(nextErrors)) return;
    setSubmitting(true);
    try {
      await authApi.resetPassword({ email: email.trim(), token: token.trim(), newPassword });
      setSuccess(true);
    } catch (error) {
      setServerError(describeError(error).message);
    } finally {
      setSubmitting(false);
    }
  };

  if (success) {
    return (
      <AuthScaffold
        title={strings.auth.resetDoneTitle}
        subtitle={strings.auth.resetDoneText}
        onBack={() => router.replace('/login')}
        footer={<Button label={strings.auth.login} onPress={() => router.replace('/login')} />}
      >
        <Notice tone="success" icon={KeyRound} message={strings.auth.resetDoneText} />
      </AuthScaffold>
    );
  }

  return (
    <AuthScaffold
      title={strings.auth.resetTitle}
      subtitle={strings.auth.resetSubtitle}
      onBack={() => router.back()}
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
        error={errors.email}
      />
      <TextField
        label={strings.auth.resetCode}
        value={token}
        onChangeText={setToken}
        placeholder="000000"
        autoCapitalize="none"
        error={errors.token}
      />
      <TextField
        label={strings.auth.password}
        value={newPassword}
        onChangeText={setNewPassword}
        placeholder="Минимум 8 символов, буквы и цифры"
        secureTextEntry
        autoCapitalize="none"
        error={errors.newPassword}
      />
      <TextField
        label={strings.auth.confirmPassword}
        value={confirmPassword}
        onChangeText={setConfirmPassword}
        placeholder="Повторите пароль"
        secureTextEntry
        autoCapitalize="none"
        error={errors.confirmPassword}
      />
      <Button
        label={submitting ? strings.common.loading : strings.auth.resetSubmit}
        onPress={() => void submit()}
        loading={submitting}
      />
    </AuthScaffold>
  );
}

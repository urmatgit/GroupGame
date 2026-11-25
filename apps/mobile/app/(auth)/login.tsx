import { useRouter } from 'expo-router';
import { LogIn } from 'lucide-react-native';
import { useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';

import { AuthScaffold } from '@/components/auth/AuthScaffold';
import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { Notice } from '@/components/ui/States';
import { TextField } from '@/components/ui/TextField';
import { colors, radius, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';
import { isValid, validateLoginForm, type ValidationErrors } from '@/lib/validators';

const DEMO_EMAIL = 'player1@groupgame.local';
const DEMO_PASSWORD = 'Player123!';

export default function LoginScreen() {
  const router = useRouter();
  const { login } = useAuth();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [errors, setErrors] = useState<ValidationErrors>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const submit = async (): Promise<void> => {
    const nextErrors = validateLoginForm({ email, password });
    setErrors(nextErrors);
    setServerError(null);
    if (!isValid(nextErrors)) return;
    setSubmitting(true);
    try {
      await login(email, password);
      router.replace('/(tabs)');
    } catch (error) {
      setServerError(describeError(error).message);
    } finally {
      setSubmitting(false);
    }
  };

  const fillDemo = (): void => {
    setEmail(DEMO_EMAIL);
    setPassword(DEMO_PASSWORD);
    setErrors({});
  };

  return (
    <AuthScaffold
      title={strings.auth.loginTitle}
      subtitle={strings.auth.loginSubtitle}
      footer={
        <>
          <Pressable
            onPress={() => router.push('/register')}
            accessibilityRole="button"
            accessibilityLabel={strings.auth.register}
            style={styles.linkRow}
          >
            <AppText variant="bodySm" color={colors.muted}>
              {strings.auth.noAccount}
            </AppText>
            <AppText variant="bodySm" color={colors.primary} weight="600">
              {strings.auth.register}
            </AppText>
          </Pressable>
          <Pressable
            onPress={() => void fillDemo()}
            accessibilityRole="button"
            accessibilityLabel={strings.auth.fillDemo}
          >
            <Card style={styles.demoCard}>
              <AppText variant="caption" color={colors.primary}>
                {strings.auth.demoTitle}
              </AppText>
              <AppText variant="bodySm" color={colors.inkSoft}>
                {strings.auth.demoHint}
              </AppText>
              <AppText variant="caption" color={colors.primary}>
                {strings.auth.fillDemo}
              </AppText>
            </Card>
          </Pressable>
        </>
      }
    >
      {serverError ? (
        <Notice tone="danger" message={serverError} />
      ) : null}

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
        leftIcon={undefined}
        returnKeyType="next"
      />
      <TextField
        label={strings.auth.password}
        value={password}
        onChangeText={setPassword}
        placeholder="••••••••"
        secureTextEntry
        autoCapitalize="none"
        autoComplete="current-password"
        textContentType="password"
        error={errors.password}
        returnKeyType="go"
        onSubmitEditing={() => void submit()}
      />

      <Pressable
        onPress={() => router.push('/forgot')}
        accessibilityRole="button"
        accessibilityLabel={strings.auth.forgotPassword}
        style={styles.forgot}
      >
        <AppText variant="label" color={colors.primary}>
          {strings.auth.forgotPassword}
        </AppText>
      </Pressable>

      <Button
        label={submitting ? strings.auth.loggingIn : strings.auth.login}
        onPress={() => void submit()}
        loading={submitting}
        icon={LogIn}
        size="md"
        style={styles.submit}
      />
    </AuthScaffold>
  );
}

const styles = StyleSheet.create({
  linkRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    gap: spacing.xs,
    paddingVertical: spacing.sm,
  },
  demoCard: {
    gap: 2,
    padding: spacing.md,
    borderRadius: radius.md,
    backgroundColor: colors.primary50,
    borderColor: colors.primary100,
  },
  forgot: {
    alignSelf: 'flex-end',
    paddingVertical: spacing.xs,
  },
  submit: {
    marginTop: spacing.sm,
  },
});

import { useRouter } from 'expo-router';
import { Check, UserPlus } from 'lucide-react-native';
import { useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';

import { AuthScaffold } from '@/components/auth/AuthScaffold';
import { AppText } from '@/components/ui/AppText';
import { BottomSheet, SheetOption } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Notice } from '@/components/ui/States';
import { SelectField } from '@/components/ui/ListRow';
import { TextField } from '@/components/ui/TextField';
import { colors, radius, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useCities } from '@/hooks/queries';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';
import { isValid, validateRegisterForm, type ValidationErrors } from '@/lib/validators';

export default function RegisterScreen() {
  const router = useRouter();
  const { register } = useAuth();
  const { data: cities = [] } = useCities();

  const [firstName, setFirstName] = useState('');
  const [lastName, setLastName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [cityId, setCityId] = useState<string | null>(null);
  const [acceptTerms, setAcceptTerms] = useState(false);
  const [citySheet, setCitySheet] = useState(false);
  const [errors, setErrors] = useState<ValidationErrors>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const cityName = cities.find((city) => city.id === cityId)?.name ?? '';

  const submit = async (): Promise<void> => {
    const nextErrors = validateRegisterForm({
      firstName,
      lastName,
      email,
      password,
      confirmPassword,
      acceptTerms,
      cityId,
    });
    setErrors(nextErrors);
    setServerError(null);
    if (!isValid(nextErrors)) return;
    setSubmitting(true);
    try {
      await register({
        email: email.trim(),
        password,
        firstName: firstName.trim(),
        lastName: lastName.trim(),
        cityId,
        preferredLanguage: 'ru',
        acceptTerms,
      });
      router.replace('/(tabs)');
    } catch (error) {
      setServerError(describeError(error).message);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <AuthScaffold
      title={strings.auth.registerTitle}
      subtitle={strings.auth.registerSubtitle}
      onBack={() => router.back()}
      footer={
        <Pressable
          onPress={() => router.replace('/login')}
          accessibilityRole="button"
          accessibilityLabel={strings.auth.login}
          style={styles.linkRow}
        >
          <AppText variant="bodySm" color={colors.muted}>
            {strings.auth.haveAccount}
          </AppText>
          <AppText variant="bodySm" color={colors.primary} weight="600">
            {strings.auth.login}
          </AppText>
        </Pressable>
      }
    >
      {serverError ? <Notice tone="danger" message={serverError} /> : null}

      <View style={styles.nameRow}>
        <TextField
          label={strings.auth.firstName}
          value={firstName}
          onChangeText={setFirstName}
          placeholder="Иван"
          autoCapitalize="words"
          textContentType="givenName"
          error={errors.firstName}
          style={styles.nameField}
        />
        <TextField
          label={strings.auth.lastName}
          value={lastName}
          onChangeText={setLastName}
          placeholder="Петров"
          autoCapitalize="words"
          textContentType="familyName"
          error={errors.lastName}
          style={styles.nameField}
        />
      </View>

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
      />
      <TextField
        label={strings.auth.password}
        value={password}
        onChangeText={setPassword}
        placeholder="Минимум 8 символов, буквы и цифры"
        secureTextEntry
        autoCapitalize="none"
        autoComplete="new-password"
        textContentType="newPassword"
        error={errors.password}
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

      <SelectField
        label={strings.auth.city}
        value={cityName}
        placeholder={strings.common.choose}
        onPress={() => setCitySheet(true)}
      />

      <Pressable
        onPress={() => setAcceptTerms((value) => !value)}
        accessibilityRole="checkbox"
        accessibilityState={{ checked: acceptTerms }}
        accessibilityLabel={strings.auth.agreeTerms}
        style={styles.terms}
      >
        <View style={[styles.checkbox, acceptTerms ? styles.checkboxChecked : null]}>
          {acceptTerms ? <Check size={14} color={colors.white} strokeWidth={3} /> : null}
        </View>
        <AppText variant="bodySm" color={colors.inkSoft} style={styles.termsText}>
          {strings.auth.agreeTerms}
        </AppText>
      </Pressable>
      {errors.acceptTerms ? (
        <AppText variant="caption" color={colors.danger}>
          {errors.acceptTerms}
        </AppText>
      ) : null}

      <Pressable
        onPress={() =>
          router.push({ pathname: '/legal/[code]', params: { code: 'user-agreement' } })
        }
        accessibilityRole="link"
        style={styles.showTerms}
      >
        <AppText variant="bodySm" color={colors.primary}>
          {strings.auth.showTerms}
        </AppText>
      </Pressable>

      <Button
        label={submitting ? strings.auth.registering : strings.auth.register}
        onPress={() => void submit()}
        loading={submitting}
        icon={UserPlus}
        style={styles.submit}
      />

      <BottomSheet
        visible={citySheet}
        onClose={() => setCitySheet(false)}
        title={strings.auth.city}
        subtitle={strings.common.optional}
      >
        <SheetOption
          title={strings.common.notSet}
          selected={!cityId}
          onPress={() => {
            setCityId(null);
            setCitySheet(false);
          }}
        />
        {cities.map((city) => (
          <SheetOption
            key={city.id}
            title={city.name}
            subtitle={city.region ?? undefined}
            selected={city.id === cityId}
            onPress={() => {
              setCityId(city.id);
              setCitySheet(false);
            }}
          />
        ))}
      </BottomSheet>
    </AuthScaffold>
  );
}

const styles = StyleSheet.create({
  nameRow: {
    flexDirection: 'row',
    gap: spacing.md,
  },
  nameField: {
    flex: 1,
  },
  linkRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    gap: spacing.xs,
    paddingVertical: spacing.sm,
  },
  terms: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: spacing.sm,
    paddingVertical: spacing.xs,
  },
  checkbox: {
    width: 22,
    height: 22,
    borderRadius: radius.sm - 2,
    borderWidth: 1.5,
    borderColor: colors.line,
    backgroundColor: colors.surface,
    alignItems: 'center',
    justifyContent: 'center',
    marginTop: 1,
  },
  checkboxChecked: {
    backgroundColor: colors.primary,
    borderColor: colors.primary,
  },
  termsText: {
    flex: 1,
  },
  showTerms: {
    alignSelf: 'flex-start',
    paddingVertical: spacing.xs,
  },
  submit: {
    marginTop: spacing.sm,
  },
});

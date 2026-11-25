import { useRouter } from 'expo-router';
import {
  Bell,
  ChevronRight,
  Globe,
  Info,
  LifeBuoy,
  LogOut,
  ShieldCheck,
  Trash2,
} from 'lucide-react-native';
import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { AppText } from '@/components/ui/AppText';
import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card, Divider } from '@/components/ui/Card';
import { ListRow } from '@/components/ui/ListRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { ErrorState, Notice } from '@/components/ui/States';
import { colors, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useDeleteAccount } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';

type SheetMode = 'none' | 'logoutAll' | 'delete';

export default function SettingsScreen() {
  const router = useRouter();
  const { logout, logoutAll } = useAuth();
  const deleteAccount = useDeleteAccount();

  const [sheet, setSheet] = useState<SheetMode>('none');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const doLogoutAll = async (): Promise<void> => {
    setBusy(true);
    setError(null);
    try {
      await logoutAll();
      router.replace('/login');
    } catch (logoutError) {
      setError(describeError(logoutError).message);
    } finally {
      setBusy(false);
    }
  };

  const doDelete = (): void => {
    deleteAccount.mutate(undefined, {
      onSuccess: () => {
        setNotice(strings.settings.deleteAccountSuccess);
        setSheet('none');
        void logout().finally(() => router.replace('/login'));
      },
      onError: (deleteError) => setError(describeError(deleteError).message),
    });
  };

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader title={strings.settings.title} onBack={() => router.back()} />
      <ScrollView contentContainerStyle={styles.content} showsVerticalScrollIndicator={false}>
        {error ? <Notice tone="danger" message={error} /> : null}
        {notice ? <Notice tone="success" message={notice} /> : null}

        <AppText variant="label" color={colors.muted}>
          {strings.settings.sections}
        </AppText>
        <Card padded={false} style={styles.card}>
          <View style={styles.menuContent}>
            <ListRow
              icon={Bell}
              title={strings.settings.notifications}
              onPress={() => router.push('/notification-settings')}
            />
            <Divider style={styles.divider} />
            <ListRow
              icon={Globe}
              title={strings.settings.language}
              value={strings.settings.languageValue}
              subtitle={strings.settings.languageHint}
            />
          </View>
        </Card>

        <AppText variant="label" color={colors.muted}>
          {strings.settings.security}
        </AppText>
        <Card padded={false} style={styles.card}>
          <View style={styles.menuContent}>
            <ListRow
              icon={LogOut}
              title={strings.settings.logoutAll}
              onPress={() => {
                setError(null);
                setSheet('logoutAll');
              }}
              destructive
            />
            <Divider style={styles.divider} />
            <ListRow
              icon={ShieldCheck}
              title={strings.settings.privacy}
              onPress={() => router.push('/help')}
            />
          </View>
        </Card>

        <AppText variant="label" color={colors.muted}>
          {strings.settings.account}
        </AppText>
        <Card padded={false} style={styles.card}>
          <View style={styles.menuContent}>
            <ListRow
              icon={Trash2}
              title={strings.settings.deleteAccount}
              onPress={() => {
                setError(null);
                setSheet('delete');
              }}
              destructive
            />
          </View>
        </Card>

        <AppText variant="label" color={colors.muted}>
          {strings.settings.about}
        </AppText>
        <Card padded={false} style={styles.card}>
          <View style={styles.menuContent}>
            <ListRow
              icon={Info}
              title={strings.app.name}
              value={strings.app.version}
            />
            <Divider style={styles.divider} />
            <ListRow
              icon={LifeBuoy}
              title={strings.settings.help}
              onPress={() => router.push('/help')}
              right={<ChevronRight size={18} color={colors.mutedLight} strokeWidth={2} />}
            />
          </View>
        </Card>

        <Pressable
          onPress={() => router.push('/help')}
          accessibilityRole="button"
          accessibilityLabel={strings.settings.help}
          style={styles.privacyLink}
        >
          <AppText variant="bodySm" color={colors.primary}>
            {strings.settings.help}
          </AppText>
        </Pressable>
      </ScrollView>

      <BottomSheet
        visible={sheet === 'logoutAll'}
        onClose={() => setSheet('none')}
        title={strings.settings.logoutAllTitle}
        subtitle={strings.settings.logoutAllText}
        footer={
          <>
            <Button
              label={busy ? strings.common.loading : strings.settings.logoutAll}
              variant="danger"
              loading={busy}
              onPress={() => void doLogoutAll()}
            />
            <Button label={strings.common.close} variant="ghost" onPress={() => setSheet('none')} />
          </>
        }
      >
        <Notice tone="warning" message={strings.settings.logoutAllText} />
      </BottomSheet>

      <BottomSheet
        visible={sheet === 'delete'}
        onClose={() => setSheet('none')}
        title={strings.settings.deleteAccountTitle}
        subtitle={strings.settings.deleteAccountText}
        footer={
          <>
            <Button
              label={deleteAccount.isPending ? strings.common.loading : strings.settings.deleteAccountConfirm}
              variant="danger"
              loading={deleteAccount.isPending}
              onPress={doDelete}
            />
            <Button label={strings.common.close} variant="ghost" onPress={() => setSheet('none')} />
          </>
        }
      >
        <Notice tone="danger" message={strings.settings.deleteAccountText} />
      </BottomSheet>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
  },
  content: {
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.huge,
    gap: spacing.sm,
  },
  card: {
    marginBottom: spacing.sm,
  },
  menuContent: {
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.xs,
  },
  divider: {
    marginVertical: 0,
  },
  privacyLink: {
    alignSelf: 'center',
    paddingVertical: spacing.md,
  },
});

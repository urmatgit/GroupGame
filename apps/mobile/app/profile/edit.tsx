import * as ImagePicker from 'expo-image-picker';
import { useRouter } from 'expo-router';
import { Camera, Save } from 'lucide-react-native';
import { useEffect, useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { AppText } from '@/components/ui/AppText';
import { Avatar } from '@/components/ui/Avatar';
import { BottomSheet, SheetOption } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { SelectField } from '@/components/ui/ListRow';
import { ScreenHeader } from '@/components/ui/Screen';
import { FormSkeleton } from '@/components/ui/Skeleton';
import { ErrorState, Notice } from '@/components/ui/States';
import { TextField } from '@/components/ui/TextField';
import { colors, radius, spacing } from '@/design/tokens';
import { useAuth } from '@/auth/AuthContext';
import { useCities, useProfile } from '@/hooks/queries';
import { useUpdateProfile, useUploadPhoto } from '@/hooks/mutations';
import { strings } from '@/i18n';
import { describeError } from '@/lib/errors';
import { isValid, validateProfileForm, type ValidationErrors } from '@/lib/validators';

export default function EditProfileScreen() {
  const router = useRouter();
  const { user: authUser } = useAuth();
  const profileQuery = useProfile();
  const updateMutation = useUpdateProfile();
  const uploadMutation = useUploadPhoto();
  const { data: cities = [] } = useCities();

  const profile = profileQuery.data ?? authUser;

  const [firstName, setFirstName] = useState(profile?.firstName ?? '');
  const [lastName, setLastName] = useState(profile?.lastName ?? '');
  const [phoneNumber, setPhoneNumber] = useState(profile?.phoneNumber ?? '');
  const [cityId, setCityId] = useState<string | null>(profile?.cityId ?? null);
  const [citySheet, setCitySheet] = useState(false);
  const [initialized, setInitialized] = useState(false);
  const [errors, setErrors] = useState<ValidationErrors>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    if (initialized || !profile) return;
    setFirstName(profile.firstName ?? '');
    setLastName(profile.lastName ?? '');
    setPhoneNumber(profile.phoneNumber ?? '');
    setCityId(profile.cityId ?? null);
    setInitialized(true);
  }, [profile, initialized]);

  const cityName = cities.find((city) => city.id === cityId)?.name ?? '';

  const pickPhoto = async (): Promise<void> => {
    setServerError(null);
    const permission = await ImagePicker.requestMediaLibraryPermissionsAsync();
    if (!permission.granted) {
      setServerError(strings.editProfile.pickerPermission);
      return;
    }
    const result = await ImagePicker.launchImageLibraryAsync({
      mediaTypes: ['images'],
      allowsEditing: true,
      aspect: [1, 1],
      quality: 0.8,
    });
    if (result.canceled) return;
    const asset = result.assets[0];
    if (!asset) return;
    const formData = new FormData();
    formData.append(
      'file',
      {
        uri: asset.uri,
        name: asset.fileName ?? 'avatar.jpg',
        type: asset.mimeType ?? 'image/jpeg',
      } as unknown as Blob,
    );
    uploadMutation.mutate(formData, {
      onError: (error) => setServerError(describeError(error).message),
    });
  };

  const save = (): void => {
    const nextErrors = validateProfileForm({ firstName, lastName, phoneNumber, cityId });
    setErrors(nextErrors);
    setServerError(null);
    if (!isValid(nextErrors)) return;
    updateMutation.mutate(
      {
        firstName: firstName.trim(),
        lastName: lastName.trim(),
        phoneNumber: phoneNumber.trim() || null,
        cityId,
        preferredLanguage: profile?.preferredLanguage ?? 'ru',
        photoUrl: profile?.photoUrl ?? null,
      },
      {
        onSuccess: () => {
          setSaved(true);
        },
        onError: (error) => setServerError(describeError(error).message),
      },
    );
  };

  if (profileQuery.isLoading && !profile) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.editProfile.title} onBack={() => router.back()} />
        <View style={styles.skeletonWrap}>
          <FormSkeleton />
        </View>
      </SafeAreaView>
    );
  }

  if (profileQuery.isError && !profile) {
    return (
      <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
        <ScreenHeader title={strings.editProfile.title} onBack={() => router.back()} />
        <ErrorState error={profileQuery.error} onRetry={() => void profileQuery.refetch()} />
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader title={strings.editProfile.title} onBack={() => router.back()} />
      <ScrollView
        contentContainerStyle={styles.content}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
        {saved ? <Notice tone="success" message={strings.editProfile.successTitle} /> : null}
        {serverError ? <Notice tone="danger" message={serverError} /> : null}

        <Card style={styles.photoCard}>
          <Avatar
            name={profile ? `${profile.firstName} ${profile.lastName}` : ''}
            photoUrl={profile?.photoUrl}
            size={96}
          />
          <Pressable
            onPress={() => void pickPhoto()}
            accessibilityRole="button"
            accessibilityLabel={strings.editProfile.changePhoto}
            style={styles.photoButton}
          >
            <Camera size={18} color={colors.primary} strokeWidth={2.2} />
            <AppText variant="label" color={colors.primary}>
              {uploadMutation.isPending
                ? strings.common.loading
                : strings.editProfile.changePhoto}
            </AppText>
          </Pressable>
          <AppText variant="caption" color={colors.muted}>
            {strings.editProfile.photoHint}
          </AppText>
        </Card>

        <TextField
          label={strings.editProfile.firstName}
          value={firstName}
          onChangeText={setFirstName}
          error={errors.firstName}
          autoCapitalize="words"
        />
        <TextField
          label={strings.editProfile.lastName}
          value={lastName}
          onChangeText={setLastName}
          error={errors.lastName}
          autoCapitalize="words"
        />
        <TextField
          label={strings.editProfile.phone}
          value={phoneNumber}
          onChangeText={setPhoneNumber}
          placeholder={strings.editProfile.phonePlaceholder}
          keyboardType="phone-pad"
          error={errors.phoneNumber}
        />
        <SelectField
          label={strings.editProfile.city}
          value={cityName}
          placeholder={strings.common.choose}
          onPress={() => setCitySheet(true)}
        />

        <Button
          label={updateMutation.isPending ? strings.editProfile.saving : strings.editProfile.save}
          icon={Save}
          loading={updateMutation.isPending}
          onPress={save}
        />
      </ScrollView>

      <BottomSheet
        visible={citySheet}
        onClose={() => setCitySheet(false)}
        title={strings.editProfile.city}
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
            selected={city.id === cityId}
            onPress={() => {
              setCityId(city.id);
              setCitySheet(false);
            }}
          />
        ))}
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
    gap: spacing.md,
  },
  skeletonWrap: {
    padding: spacing.xl,
  },
  photoCard: {
    alignItems: 'center',
    gap: spacing.sm,
    paddingVertical: spacing.xl,
  },
  photoButton: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.xs,
    paddingHorizontal: spacing.md,
    minHeight: 40,
    borderRadius: radius.pill,
    backgroundColor: colors.primary50,
    marginTop: spacing.xs,
  },
});

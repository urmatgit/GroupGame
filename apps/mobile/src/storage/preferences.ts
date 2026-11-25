import AsyncStorage from '@react-native-async-storage/async-storage';

/**
 * Пользовательские настройки (НЕ токены) — AsyncStorage.
 * Токены хранятся только в expo-secure-store (src/api/tokenStorage.ts).
 */
const ONBOARDING_SEEN_KEY = 'groupgame.onboardingSeen';
const PREFERRED_CITY_KEY = 'groupgame.preferredCityId';
const PUSH_OPT_IN_KEY = 'groupgame.pushOptIn';

async function readString(key: string): Promise<string | null> {
  try {
    return await AsyncStorage.getItem(key);
  } catch {
    return null;
  }
}

async function writeString(key: string, value: string | null): Promise<void> {
  try {
    if (value === null) await AsyncStorage.removeItem(key);
    else await AsyncStorage.setItem(key, value);
  } catch {
    // настройки не критичны — молча игнорируем
  }
}

export async function getOnboardingSeen(): Promise<boolean> {
  return (await readString(ONBOARDING_SEEN_KEY)) === 'true';
}

export async function setOnboardingSeen(): Promise<void> {
  await writeString(ONBOARDING_SEEN_KEY, 'true');
}

export async function getPreferredCityId(): Promise<string | null> {
  return readString(PREFERRED_CITY_KEY);
}

export async function setPreferredCityId(cityId: string | null): Promise<void> {
  await writeString(PREFERRED_CITY_KEY, cityId);
}

export async function getPushOptIn(): Promise<boolean> {
  return (await readString(PUSH_OPT_IN_KEY)) === 'true';
}

export async function setPushOptIn(value: boolean): Promise<void> {
  await writeString(PUSH_OPT_IN_KEY, value ? 'true' : 'false');
}

export async function clearUserPreferences(): Promise<void> {
  await writeString(PREFERRED_CITY_KEY, null);
  await writeString(PUSH_OPT_IN_KEY, null);
}

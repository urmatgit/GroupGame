import * as SecureStore from 'expo-secure-store';
import { Platform } from 'react-native';

/**
 * Access/refresh токены хранятся ТОЛЬКО в expo-secure-store (Keychain/Keystore).
 * На web SecureStore недоступен — используется localStorage исключительно
 * для отладки в браузере (мобильные платформы этот путь не используют).
 */
const ACCESS_TOKEN_KEY = 'groupgame.accessToken';
const REFRESH_TOKEN_KEY = 'groupgame.refreshToken';

type WebStorage = {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
  removeItem(key: string): void;
};

const memoryFallback = new Map<string, string>();

function isWebPlatform(): boolean {
  return Platform.OS === 'web';
}

function getWebStorage(): WebStorage | null {
  const candidate = (globalThis as { localStorage?: WebStorage }).localStorage;
  return candidate ?? null;
}

async function getItem(key: string): Promise<string | null> {
  if (isWebPlatform()) {
    const storage = getWebStorage();
    if (storage) {
      try {
        return storage.getItem(key);
      } catch {
        return memoryFallback.get(key) ?? null;
      }
    }
    return memoryFallback.get(key) ?? null;
  }
  try {
    return await SecureStore.getItemAsync(key);
  } catch {
    return null;
  }
}

async function setItem(key: string, value: string): Promise<void> {
  if (isWebPlatform()) {
    const storage = getWebStorage();
    if (storage) {
      try {
        storage.setItem(key, value);
        return;
      } catch {
        // fallthrough to memory
      }
    }
    memoryFallback.set(key, value);
    return;
  }
  await SecureStore.setItemAsync(key, value);
}

async function removeItem(key: string): Promise<void> {
  if (isWebPlatform()) {
    const storage = getWebStorage();
    if (storage) {
      try {
        storage.removeItem(key);
      } catch {
        // ignore
      }
    }
    memoryFallback.delete(key);
    return;
  }
  try {
    await SecureStore.deleteItemAsync(key);
  } catch {
    // ignore: токена могло не быть
  }
}

export const tokenStorage = {
  getAccessToken(): Promise<string | null> {
    return getItem(ACCESS_TOKEN_KEY);
  },
  getRefreshToken(): Promise<string | null> {
    return getItem(REFRESH_TOKEN_KEY);
  },
  async saveTokens(accessToken: string, refreshToken: string): Promise<void> {
    await setItem(ACCESS_TOKEN_KEY, accessToken);
    await setItem(REFRESH_TOKEN_KEY, refreshToken);
  },
  async clearTokens(): Promise<void> {
    await removeItem(ACCESS_TOKEN_KEY);
    await removeItem(REFRESH_TOKEN_KEY);
  },
  async hasSession(): Promise<boolean> {
    const access = await getItem(ACCESS_TOKEN_KEY);
    const refresh = await getItem(REFRESH_TOKEN_KEY);
    return Boolean(access || refresh);
  },
};

import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath, URL } from 'node:url';
import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';

// Платформа работает только по HTTPS. Dev-сервер Vite использует тот же локальный сертификат,
// что и API (.local/certs, создать: powershell -File scripts\certs.ps1).
// Запросы /api проксируются на HTTPS-backend, поэтому mixed content невозможен.
const pfxPath = fileURLToPath(new URL('../../.local/certs/groupgame-dev.pfx', import.meta.url));
const passwordPath = fileURLToPath(new URL('../../.local/certs/password.txt', import.meta.url));
const isTest = Boolean(process.env.VITEST);

function readDevCertificate() {
  if (!existsSync(pfxPath) || !existsSync(passwordPath)) {
    throw new Error(
      'Не найден dev-сертификат для HTTPS. Выполните: powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\certs.ps1',
    );
  }
  return {
    pfx: readFileSync(pfxPath),
    passphrase: readFileSync(passwordPath, 'utf8').trim(),
  };
}

export default defineConfig({
  plugins: [react()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    // В тестах HTTP-сервер не нужен, а сертификат в CI может отсутствовать.
    ...(isTest ? {} : { https: readDevCertificate() }),
    port: 5173,
    strictPort: true,
    host: '127.0.0.1',
    proxy: {
      '/api': {
        target: 'https://127.0.0.1:5443',
        changeOrigin: true,
        secure: false,
      },
      '/uploads': {
        target: 'https://127.0.0.1:5443',
        changeOrigin: true,
        secure: false,
      },
    },
  },
  build: {
    outDir: 'dist',
    sourcemap: false,
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    css: false,
    restoreMocks: true,
    unstubGlobals: true,
    pool: 'threads',
  },
});
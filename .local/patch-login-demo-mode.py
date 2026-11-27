from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:60].replace("\n", " "))
            continue
        text = text.replace(old, new, 1)
        print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))


# ---------------- endpoints.ts: systemApi ----------------
patch("apps/admin-web/src/api/endpoints.ts", [(
    """export const referenceApi = {""",
    """export interface DemoAccountDto {
  role: 'player' | 'admin' | 'moderator';
  email: string;
  password: string;
}

/** Публичная информация о режиме API (Production не отдаёт демо-доступы). */
export interface SystemInfoDto {
  environment: string;
  demoAccessEnabled: boolean;
  demoAccounts: DemoAccountDto[];
}

export const systemApi = {
  info: () => request<SystemInfoDto>('/system/info'),
};

export const referenceApi = {""",
)])

# ---------------- LoginPage ----------------
patch("apps/admin-web/src/pages/LoginPage.tsx", [
    (
        """import { useState } from 'react';
import type { FormEvent } from 'react';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';""",
        """import { useState } from 'react';
import type { FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { systemApi, type DemoAccountDto } from '@/api/endpoints';""",
    ),
    (
        """const DEMO_ACCOUNTS = [
  { role: ru.auth.demoPlayer, email: 'player1@groupgame.local', password: 'Player123!' },
  { role: ru.auth.demoAdmin, email: 'admin@groupgame.local', password: 'Admin123!' },
  { role: ru.auth.demoModerator, email: 'moderator@groupgame.local', password: 'Moderator123!' },
];""",
        """function demoRoleLabel(role: DemoAccountDto['role']): string {
  switch (role) {
    case 'admin':
      return ru.auth.demoAdmin;
    case 'moderator':
      return ru.auth.demoModerator;
    default:
      return ru.auth.demoPlayer;
  }
}""",
    ),
    (
        """  const [error, setError] = useState<unknown>(null);
  const [submitting, setSubmitting] = useState(false);

  if (status === 'loading') return <BootScreen />;""",
        """  const [error, setError] = useState<unknown>(null);
  const [submitting, setSubmitting] = useState(false);

  // Режим узнаём у API: в Production демо-доступы не отдаются и блок на странице входа скрыт.
  const systemInfoQuery = useQuery({
    queryKey: ['system', 'info'],
    queryFn: systemApi.info,
    staleTime: 5 * 60_000,
    retry: false,
  });
  const demoAccounts =
    systemInfoQuery.data?.demoAccessEnabled === true ? systemInfoQuery.data.demoAccounts : [];

  if (status === 'loading') return <BootScreen />;""",
    ),
    (
        """          <div className="auth-card__demo">
            <div className="auth-card__demo-title">{ru.auth.demoTitle}</div>
            <p className="field__hint" style={{ marginTop: 4 }}>
              {MOCK_MODE ? 'Mock-режим включён: ' : ''}
              {ru.auth.demoHint}
            </p>
            <div className="auth-card__demo-rows">
              {DEMO_ACCOUNTS.map((account) => (
                <div className="auth-card__demo-row" key={account.email}>
                  <span className="auth-card__demo-role">{account.role}</span>
                  <button
                    type="button"
                    className="auth-card__demo-credentials"
                    onClick={() => fillDemo(account.email, account.password)}
                    title={ru.auth.fillDemo}
                  >
                    {account.email} / {account.password}
                  </button>
                </div>
              ))}
            </div>
          </div>""",
        """          {demoAccounts.length > 0 ? (
            <div className="auth-card__demo">
              <div className="auth-card__demo-title">{ru.auth.demoTitle}</div>
              <p className="field__hint" style={{ marginTop: 4 }}>
                {MOCK_MODE ? 'Mock-режим включён: ' : ''}
                {ru.auth.demoHint}
              </p>
              <div className="auth-card__demo-rows">
                {demoAccounts.map((account) => (
                  <div className="auth-card__demo-row" key={account.email}>
                    <span className="auth-card__demo-role">{demoRoleLabel(account.role)}</span>
                    <button
                      type="button"
                      className="auth-card__demo-credentials"
                      onClick={() => fillDemo(account.email, account.password)}
                      title={ru.auth.fillDemo}
                    >
                      {account.email} / {account.password}
                    </button>
                  </div>
                ))}
              </div>
            </div>
          ) : null}""",
    ),
])

# ---------------- mock.ts: /system/info ----------------
patch("apps/admin-web/src/api/mock.ts", [(
    """  // --- Публичные справочники (до проверки авторизации) ---""",
    """  if (path === '/system/info' && method === 'GET') {
    return {
      environment: 'Development',
      demoAccessEnabled: true,
      demoAccounts: [
        { role: 'player', email: 'player1@groupgame.local', password: 'Player123!' },
        { role: 'admin', email: 'admin@groupgame.local', password: 'Admin123!' },
        { role: 'moderator', email: 'moderator@groupgame.local', password: 'Moderator123!' },
      ],
    };
  }

  // --- Публичные справочники (до проверки авторизации) ---""",
)])
print("done")

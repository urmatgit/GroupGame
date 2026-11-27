import { useState } from 'react';
import type { FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, Navigate, useLocation, useNavigate } from 'react-router-dom';
import { systemApi, type DemoAccountDto } from '@/api/endpoints';
import { ArrowRight, Eye, EyeOff, LockKeyhole, Mail, ShieldCheck, Sparkles, Users } from 'lucide-react';
import { MOCK_MODE } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { LanguageSwitcher } from '@/components/layout/LanguageSwitcher';
import { ThemeSwitcher } from '@/components/layout/ThemeSwitcher';
import { BootScreen } from '@/components/layout/BootScreen';
import { Button } from '@/components/ui/Button';
import { Input } from '@/components/ui/Field';
import { ErrorBanner } from '@/components/ui/States';
import { ru } from '@/i18n';
import { usePageTitle } from '@/hooks/useUi';

interface LocationState {
  from?: string;
}

function demoRoleLabel(role: DemoAccountDto['role']): string {
  switch (role) {
    case 'admin':
      return ru.auth.demoAdmin;
    case 'moderator':
      return ru.auth.demoModerator;
    default:
      return ru.auth.demoPlayer;
  }
}

export function LoginPage() {
  usePageTitle(ru.auth.title);
  const { status, login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const from = (location.state as LocationState | null)?.from ?? '/';

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [emailError, setEmailError] = useState<string | null>(null);
  const [passwordError, setPasswordError] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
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

  if (status === 'loading') return <BootScreen />;
  if (status === 'authenticated') return <Navigate to={from} replace />;

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setError(null);

    let valid = true;
    const trimmedEmail = email.trim();
    if (!trimmedEmail) {
      setEmailError(ru.auth.emailRequired);
      valid = false;
    } else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmedEmail)) {
      setEmailError(ru.auth.invalidEmail);
      valid = false;
    } else {
      setEmailError(null);
    }
    if (!password) {
      setPasswordError(ru.auth.passwordRequired);
      valid = false;
    } else {
      setPasswordError(null);
    }
    if (!valid) return;

    setSubmitting(true);
    try {
      await login({ email: trimmedEmail, password });
      navigate(from, { replace: true });
    } catch (loginError) {
      setError(loginError);
    } finally {
      setSubmitting(false);
    }
  };

  const fillDemo = (demoEmail: string, demoPassword: string) => {
    setEmail(demoEmail);
    setPassword(demoPassword);
    setEmailError(null);
    setPasswordError(null);
    setError(null);
  };

  return (
    <div className="auth-page">
      <div className="auth-language">
        <ThemeSwitcher />
        <LanguageSwitcher />
      </div>
      <aside className="auth-page__aside">
        <div className="auth-page__brand">
          <span className="auth-page__brand-logo" aria-hidden="true">
            <img src="/brand/logo-192.png" alt="" />
          </span>
          {ru.app.brand}
        </div>

        <div className="auth-page__hero">
          <h1 className="auth-page__hero-title">
            {ru.app.panel}
            <br />
            спортивным сообществом
          </h1>
          <p className="auth-page__hero-text">
            Пользователи, игры, жалобы, подписки и справочники — всё в одном рабочем месте модератора и
            администратора.
          </p>
          <div className="auth-page__features">
            <div className="auth-page__feature">
              <span className="auth-page__feature-dot" aria-hidden="true">
                <Users size={14} />
              </span>
              Модерация пользователей и игр
            </div>
            <div className="auth-page__feature">
              <span className="auth-page__feature-dot" aria-hidden="true">
                <ShieldCheck size={14} />
              </span>
              Все действия фиксируются в AuditLog
            </div>
            <div className="auth-page__feature">
              <span className="auth-page__feature-dot" aria-hidden="true">
                <Sparkles size={14} />
              </span>
              Единая дизайн-система с мобильным клиентом
            </div>
          </div>
        </div>

        <p className="text-sm" style={{ color: 'rgba(255,255,255,0.6)' }}>
          {ru.app.version} · {ru.auth.footer}
        </p>
      </aside>

      <div className="auth-page__form-side">
        <div className="auth-card">
          <h2 className="auth-card__title">{ru.auth.title}</h2>
          <p className="auth-card__subtitle">{ru.auth.subtitle}</p>

          {error ? (
            <div style={{ marginTop: 20 }}>
              <ErrorBanner error={error} />
            </div>
          ) : null}

          <form className="auth-form" onSubmit={handleSubmit} noValidate>
            <div className="field">
              <label className="field__label" htmlFor="login-email">
                {ru.auth.email}
              </label>
              <div style={{ position: 'relative' }}>
                <Mail
                  size={17}
                  aria-hidden="true"
                  style={{
                    position: 'absolute',
                    left: 12,
                    top: '50%',
                    transform: 'translateY(-50%)',
                    color: 'var(--muted-light)',
                  }}
                />
                <Input
                  id="login-email"
                  type="email"
                  autoComplete="username"
                  style={{ paddingLeft: 38 }}
                  value={email}
                  invalid={Boolean(emailError)}
                  onChange={(event) => setEmail(event.target.value)}
                  placeholder={ru.auth.emailPlaceholder}
                  aria-invalid={Boolean(emailError)}
                  aria-describedby={emailError ? 'login-email-error' : undefined}
                />
              </div>
              {emailError ? (
                <span className="field__error" id="login-email-error" role="alert">
                  {emailError}
                </span>
              ) : null}
            </div>

            <div className="field">
              <label className="field__label" htmlFor="login-password">
                {ru.auth.password}
              </label>
              <div style={{ position: 'relative' }}>
                <LockKeyhole
                  size={17}
                  aria-hidden="true"
                  style={{
                    position: 'absolute',
                    left: 12,
                    top: '50%',
                    transform: 'translateY(-50%)',
                    color: 'var(--muted-light)',
                  }}
                />
                <Input
                  id="login-password"
                  type={showPassword ? 'text' : 'password'}
                  autoComplete="current-password"
                  style={{ paddingLeft: 38, paddingRight: 48 }}
                  value={password}
                  invalid={Boolean(passwordError)}
                  onChange={(event) => setPassword(event.target.value)}
                  placeholder={ru.auth.passwordPlaceholder}
                  aria-invalid={Boolean(passwordError)}
                  aria-describedby={passwordError ? 'login-password-error' : undefined}
                />
                <button
                  type="button"
                  className="auth-password__toggle"
                  onClick={() => setShowPassword((value) => !value)}
                  aria-label={showPassword ? ru.auth.hidePassword : ru.auth.showPassword}
                >
                  {showPassword ? <EyeOff size={17} aria-hidden="true" /> : <Eye size={17} aria-hidden="true" />}
                </button>
              </div>
              {passwordError ? (
                <span className="field__error" id="login-password-error" role="alert">
                  {passwordError}
                </span>
              ) : null}
            </div>

            <Button type="submit" variant="primary" size="lg" block loading={submitting}>
              {submitting ? ru.auth.submitting : ru.auth.submit}
              {!submitting ? <ArrowRight size={17} aria-hidden="true" /> : null}
            </Button>
          </form>

          {demoAccounts.length > 0 ? (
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
          ) : null}

          <p className="auth-card__footer">
            {ru.auth.loginNoAccount}{' '}
            <Link to="/register">{ru.auth.loginRegisterLink}</Link>
          </p>
          <p className="auth-card__footer">{ru.auth.footer}</p>
        </div>
      </div>
    </div>
  );
}

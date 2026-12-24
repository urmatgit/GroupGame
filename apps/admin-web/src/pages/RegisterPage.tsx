import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { ArrowRight, Eye, EyeOff, LockKeyhole, Mail, User } from 'lucide-react';
import { referenceApi } from '@/api/endpoints';
import { useAuth } from '@/auth/AuthContext';
import { LanguageSwitcher } from '@/components/layout/LanguageSwitcher';
import { ThemeSwitcher } from '@/components/layout/ThemeSwitcher';
import { BootScreen } from '@/components/layout/BootScreen';
import { Button } from '@/components/ui/Button';
import { CheckboxField, Input, SelectField } from '@/components/ui/Field';
import { ErrorBanner } from '@/components/ui/States';
import { ru } from '@/i18n';
import { usePageTitle } from '@/hooks/useUi';

const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

export function RegisterPage() {
  usePageTitle(ru.auth.registerTitle);
  const { status, register } = useAuth();
  const navigate = useNavigate();

  const citiesQuery = useQuery({ queryKey: ['reference', 'cities'], queryFn: referenceApi.cities });

  const [firstName, setFirstName] = useState('');
  const [lastName, setLastName] = useState('');
  const [email, setEmail] = useState('');
  const [cityId, setCityId] = useState('');
  const [password, setPassword] = useState('');
  const [passwordConfirm, setPasswordConfirm] = useState('');
  const [acceptTerms, setAcceptTerms] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [error, setError] = useState<unknown>(null);
  const [submitting, setSubmitting] = useState(false);

  if (status === 'loading') return <BootScreen />;
  if (status === 'authenticated') return <Navigate to="/play" replace />;

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    setError(null);
    const next: Record<string, string> = {};
    if (!firstName.trim()) next.firstName = ru.auth.registerFirstNameRequired;
    if (!lastName.trim()) next.lastName = ru.auth.registerLastNameRequired;
    if (!email.trim()) next.email = ru.auth.emailRequired;
    else if (!EMAIL_RE.test(email.trim())) next.email = ru.auth.invalidEmail;
    if (!password) next.password = ru.auth.passwordRequired;
    else if (password.length < 8 || !/[A-Za-zА-Яа-я]/.test(password) || !/\d/.test(password)) {
      next.password = ru.auth.registerPasswordHint;
    }
    if (password !== passwordConfirm) next.passwordConfirm = ru.auth.registerPasswordMismatch;
    if (!acceptTerms) next.acceptTerms = ru.auth.termsRequired;
    setErrors(next);
    if (Object.keys(next).length > 0) return;

    setSubmitting(true);
    try {
      await register({
        email: email.trim(),
        password,
        firstName: firstName.trim(),
        lastName: lastName.trim(),
        cityId: cityId || null,
        preferredLanguage: 'ru',
        acceptTerms,
      });
      navigate('/play', { replace: true });
    } catch (registerError) {
      setError(registerError);
    } finally {
      setSubmitting(false);
    }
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
            Присоединяйтесь
            <br />
            к сообществу
          </h1>
          <p className="auth-page__hero-text">
            Создайте аккаунт, находите игры, тренировки, пикники и встречи рядом с вами.
          </p>
        </div>
        <p className="text-sm" style={{ color: 'rgba(255,255,255,0.6)' }}>
          {ru.app.version} · {ru.auth.footer}
        </p>
      </aside>

      <div className="auth-page__form-side">
        <div className="auth-card">
          <h2 className="auth-card__title">{ru.auth.registerTitle}</h2>
          <p className="auth-card__subtitle">{ru.auth.registerSubtitle}</p>

          {error ? (
            <div style={{ marginTop: 20 }}>
              <ErrorBanner error={error} />
            </div>
          ) : null}

          <form className="auth-form" onSubmit={handleSubmit} noValidate>
            <div className="form-grid">
              <div className="field">
                <label className="field__label" htmlFor="register-first-name">{ru.auth.registerFirstName}</label>
                <div style={{ position: 'relative' }}>
                  <User size={17} aria-hidden="true" style={{ position: 'absolute', left: 12, top: '50%', transform: 'translateY(-50%)', color: 'var(--muted-light)' }} />
                  <Input id="register-first-name" style={{ paddingLeft: 38 }} value={firstName}
                    invalid={Boolean(errors.firstName)} onChange={(event) => setFirstName(event.target.value)} />
                </div>
                {errors.firstName ? <span className="field__error" role="alert">{errors.firstName}</span> : null}
              </div>
              <div className="field">
                <label className="field__label" htmlFor="register-last-name">{ru.auth.registerLastName}</label>
                <Input id="register-last-name" value={lastName}
                  invalid={Boolean(errors.lastName)} onChange={(event) => setLastName(event.target.value)} />
                {errors.lastName ? <span className="field__error" role="alert">{errors.lastName}</span> : null}
              </div>
            </div>

            <div className="field">
              <label className="field__label" htmlFor="register-email">{ru.auth.email}</label>
              <div style={{ position: 'relative' }}>
                <Mail size={17} aria-hidden="true" style={{ position: 'absolute', left: 12, top: '50%', transform: 'translateY(-50%)', color: 'var(--muted-light)' }} />
                <Input id="register-email" type="email" autoComplete="username" style={{ paddingLeft: 38 }} value={email}
                  invalid={Boolean(errors.email)} onChange={(event) => setEmail(event.target.value)} />
              </div>
              {errors.email ? <span className="field__error" role="alert">{errors.email}</span> : null}
            </div>

            <SelectField
              label={ru.auth.registerCity}
              value={cityId}
              onChange={(event) => setCityId(event.target.value)}
              options={[
                { value: '', label: ru.auth.registerCityOptional },
                ...(citiesQuery.data ?? []).map((city) => ({ value: city.id, label: city.name })),
              ]}
            />

            <div className="field">
              <label className="field__label" htmlFor="register-password">{ru.auth.password}</label>
              <div style={{ position: 'relative' }}>
                <LockKeyhole size={17} aria-hidden="true" style={{ position: 'absolute', left: 12, top: '50%', transform: 'translateY(-50%)', color: 'var(--muted-light)' }} />
                <Input id="register-password" type={showPassword ? 'text' : 'password'} autoComplete="new-password"
                  style={{ paddingLeft: 38, paddingRight: 48 }} value={password}
                  invalid={Boolean(errors.password)} onChange={(event) => setPassword(event.target.value)} />
                <button type="button" className="auth-password__toggle" onClick={() => setShowPassword((value) => !value)}
                  aria-label={showPassword ? ru.auth.hidePassword : ru.auth.showPassword}>
                  {showPassword ? <EyeOff size={17} aria-hidden="true" /> : <Eye size={17} aria-hidden="true" />}
                </button>
              </div>
              <span className="field__hint">{ru.auth.registerPasswordHint}</span>
              {errors.password ? <span className="field__error" role="alert">{errors.password}</span> : null}
            </div>

            <div className="field">
              <label className="field__label" htmlFor="register-password-confirm">{ru.auth.registerPasswordConfirm}</label>
              <Input id="register-password-confirm" type={showPassword ? 'text' : 'password'} autoComplete="new-password"
                value={passwordConfirm} invalid={Boolean(errors.passwordConfirm)}
                onChange={(event) => setPasswordConfirm(event.target.value)} />
              {errors.passwordConfirm ? <span className="field__error" role="alert">{errors.passwordConfirm}</span> : null}
            </div>

            <div className="field">
              <CheckboxField
                id="register-accept-terms"
                label={ru.auth.agreeTerms}
                checked={acceptTerms}
                onChange={(event) => setAcceptTerms(event.target.checked)}
              />
              <Link
                to="/legal/user-agreement"
                target="_blank"
                rel="noopener noreferrer"
                className="btn btn--ghost btn--sm"
                style={{ marginTop: 8, alignSelf: 'flex-start' }}
              >
                {ru.auth.showTerms}
              </Link>
              {errors.acceptTerms ? (
                <span className="field__error" role="alert">
                  {errors.acceptTerms}
                </span>
              ) : null}
            </div>

            <Button type="submit" variant="primary" size="lg" block loading={submitting}>
              {submitting ? ru.auth.submitting : ru.auth.registerSubmit}
              {!submitting ? <ArrowRight size={17} aria-hidden="true" /> : null}
            </Button>
          </form>

          <p className="auth-card__footer">
            {ru.auth.registerHaveAccount}{' '}
            <Link to="/login">{ru.auth.registerLoginLink}</Link>
          </p>
        </div>
      </div>
    </div>
  );
}

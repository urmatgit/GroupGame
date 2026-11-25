import {
  EMAIL_RE,
  firstError,
  isValid,
  validateEmail,
  validateLoginForm,
  validateName,
  validatePassword,
  validatePasswordConfirm,
  validatePhone,
  validateRegisterForm,
} from '@/lib/validators';

describe('field validators', () => {
  it('accepts well-formed e-mails and rejects malformed ones', () => {
    expect(validateEmail('player1@groupgame.local')).toBeNull();
    expect(validateEmail('a.b+tag@example.ru')).toBeNull();
    expect(validateEmail('')).not.toBeNull();
    expect(validateEmail('not-an-email')).not.toBeNull();
    expect(validateEmail('no@domain')).not.toBeNull();
    expect(EMAIL_RE.test('no@domain')).toBe(false);
  });

  it('requires a password with a letter and a digit, at least 8 characters', () => {
    expect(validatePassword('')).not.toBeNull();
    expect(validatePassword('short1')).not.toBeNull();
    expect(validatePassword('12345678')).not.toBeNull(); // только цифры
    expect(validatePassword('abcdefgh')).not.toBeNull(); // только буквы
    expect(validatePassword('Player123!')).toBeNull();
    expect(validatePassword('Пароль123')).toBeNull();
  });

  it('checks password confirmation', () => {
    expect(validatePasswordConfirm('Player123!', '')).not.toBeNull();
    expect(validatePasswordConfirm('Player123!', 'Player123')).not.toBeNull();
    expect(validatePasswordConfirm('Player123!', 'Player123!')).toBeNull();
  });

  it('validates names and optional phone numbers', () => {
    expect(validateName('')).not.toBeNull();
    expect(validateName('A')).not.toBeNull();
    expect(validateName('Павел')).toBeNull();
    expect(validatePhone('')).toBeNull();
    expect(validatePhone('+7 (999) 123-45-67')).toBeNull();
    expect(validatePhone('abc')).not.toBeNull();
  });
});

describe('form validators', () => {
  it('flags every invalid login field', () => {
    const errors = validateLoginForm({ email: 'bad', password: '' });

    expect(isValid(errors)).toBe(false);
    expect(Object.keys(errors).sort()).toEqual(['email', 'password']);
  });

  it('accepts a valid login form', () => {
    expect(isValid(validateLoginForm({ email: 'player1@groupgame.local', password: 'x' }))).toBe(true);
  });

  it('validates the registration form including terms acceptance', () => {
    const errors = validateRegisterForm({
      firstName: 'Павел',
      lastName: 'Игроков',
      email: 'new@groupgame.local',
      password: 'Player123!',
      confirmPassword: 'Player123!',
      acceptTerms: true,
    });
    expect(isValid(errors)).toBe(true);

    const invalid = validateRegisterForm({
      firstName: '',
      lastName: 'И',
      email: 'nope',
      password: 'weak',
      confirmPassword: 'other',
      acceptTerms: false,
    });
    expect(Object.keys(invalid).sort()).toEqual(
      ['acceptTerms', 'confirmPassword', 'email', 'firstName', 'lastName', 'password'],
    );
    expect(firstError(invalid)).toBeTruthy();
  });
});

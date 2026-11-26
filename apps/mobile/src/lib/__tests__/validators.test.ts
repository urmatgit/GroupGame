import {
  isValid,
  validateEmail,
  validateGameForm,
  validateLoginForm,
  validatePassword,
  validateProfileForm,
  validateRatingsForm,
  validateRegisterForm,
  validateReportForm,
  validateTemplateForm,
  type GameFormValues,
  type TemplateFormValues,
} from '@/lib/validators';

const gameValues: GameFormValues = {
  sportId: 'sport-1',
  name: 'Волейбол на закате',
  levelId: '',
  venueMode: 'venue',
  venueId: 'venue-1',
  customAddress: '',
  date: '2026-11-27',
  time: '19:00',
  durationMinutes: 90,
  maxPlayers: 12,
  priceAmount: '500',
  visibility: 'Public',
  cancellationDeadlineHours: 3,
  description: '',
  rules: '',
};

const templateValues: TemplateFormValues = {
  name: 'Волейбол по вторникам',
  sportId: 'sport-1',
  levelId: '',
  venueId: 'venue-1',
  recurrence: 'SelectedDays',
  daysOfWeek: [2],
  startDate: '2026-11-27',
  endMode: 'count',
  endDate: '',
  occurrences: 8,
  startTime: '19:00',
  durationMinutes: 90,
  maxPlayers: 12,
  priceAmount: '500',
};

const NOW = new Date('2026-11-25T12:00:00Z');

describe('валидаторы форм', () => {
  it('проверяет email', () => {
    expect(validateEmail('player1@groupgame.local')).toBeNull();
    expect(validateEmail('')).toBe('Обязательное поле');
    expect(validateEmail('not-an-email')).toBe('Введите корректный email');
  });

  it('проверяет надёжность пароля', () => {
    expect(validatePassword('Player123!')).toBeNull();
    expect(validatePassword('short')).toBe('Пароль должен быть не короче 8 символов');
    expect(validatePassword('onlyletters')).toBe('Пароль должен содержать буквы и цифры');
    expect(validatePassword('')).toBe('Обязательное поле');
  });

  it('валидирует форму входа', () => {
    expect(validateLoginForm({ email: '', password: '' })).toEqual({
      email: 'Обязательное поле',
      password: 'Обязательное поле',
    });
    expect(isValid(validateLoginForm({ email: 'a@b.ru', password: 'secret' }))).toBe(true);
  });

  it('валидирует регистрацию и согласие с правилами', () => {
    const errors = validateRegisterForm({
      firstName: 'И',
      lastName: '',
      email: 'bad',
      password: '123',
      confirmPassword: '123',
      acceptTerms: false,
    });
    expect(errors.firstName).toBe('Укажите имя длиннее 2 символов');
    expect(errors.lastName).toBe('Обязательное поле');
    expect(errors.email).toBe('Введите корректный email');
    expect(errors.password).toBe('Пароль должен быть не короче 8 символов');
    expect(errors.acceptTerms).toBe('Подтвердите согласие с правилами');

    const valid = {
      firstName: 'Иван',
      lastName: 'Петров',
      email: 'ivan@groupgame.local',
      password: 'Player123!',
      confirmPassword: 'Player123!',
      acceptTerms: true,
    };
    expect(isValid(validateRegisterForm(valid))).toBe(true);
    expect(
      validateRegisterForm({ ...valid, confirmPassword: 'Other123!' }).confirmPassword,
    ).toBe('Пароли не совпадают');
  });

  it('валидирует форму создания игры', () => {
    const errors = validateGameForm(
      {
        ...gameValues,
        name: 'Иг',
        venueMode: 'custom',
        customAddress: '',
        date: '2026-11-20',
        durationMinutes: 10,
        maxPlayers: 1,
        priceAmount: 'abc',
      },
      { now: NOW },
    );
    expect(errors.name).toBe('Название от 3 до 80 символов');
    expect(errors.customAddress).toBe('Укажите площадку или адрес');
    expect(errors.date).toBe('Дата и время должны быть в будущем');
    expect(errors.durationMinutes).toBe('Длительность от 30 до 480 минут');
    expect(errors.maxPlayers).toBe('Игроков от 2 до 50');
    expect(errors.priceAmount).toBe('Введите корректную цену');
    expect(isValid(validateGameForm(gameValues, { now: NOW }))).toBe(true);
  });

  it('валидирует шаблон повторяющейся игры', () => {
    expect(
      validateTemplateForm({ ...templateValues, daysOfWeek: [] }, { now: NOW }).daysOfWeek,
    ).toBe('Выберите хотя бы один день недели');
    expect(
      validateTemplateForm(
        { ...templateValues, recurrence: 'Daily', endMode: 'date', endDate: '2026-11-20' },
        { now: NOW },
      ).endDate,
    ).toBe('Дата окончания должна быть позже начала');
    expect(
      validateTemplateForm({ ...templateValues, endMode: 'count', occurrences: 0 }, { now: NOW })
        .occurrences,
    ).toBe('Количество игр от 1 до 52');
    expect(isValid(validateTemplateForm(templateValues, { now: NOW }))).toBe(true);
  });

  it('валидирует жалобу и оценки', () => {
    expect(validateReportForm({ category: '', description: 'мало' })).toEqual({
      category: 'Выберите категорию',
      description: 'Опишите ситуацию минимум в 10 символах',
    });
    expect(
      isValid(
        validateReportForm({
          category: 'NoShow',
          description: 'Участник не пришёл на игру и не предупредил.',
        }),
      ),
    ).toBe(true);
    expect(validateRatingsForm({ scores: {}, comment: '' }).scores).toBe('Поставьте оценку');
    expect(
      isValid(validateRatingsForm({ scores: { 'user-1': 5 }, comment: 'Отлично' })),
    ).toBe(true);
  });

  it('валидирует профиль и телефон', () => {
    const errors = validateProfileForm({
      firstName: 'Иван',
      lastName: 'Петров',
      phoneNumber: 'abc',
      cityId: null,
    });
    expect(errors.phoneNumber).toBe('Введите телефон в формате +7 900 000-00-00');
    expect(
      isValid(
        validateProfileForm({
          firstName: 'Иван',
          lastName: 'Петров',
          phoneNumber: '+7 900 000-00-00',
          cityId: 'city-1',
        }),
      ),
    ).toBe(true);
  });
});

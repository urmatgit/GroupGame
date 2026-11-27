from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:60].replace("\n"," ")); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

patch("apps/admin-web/src/i18n/ru.ts", [(
    "    demoTitle: 'Демо-доступы',",
    "    registerTitle: 'Регистрация',\n    registerSubtitle: 'Создайте аккаунт, чтобы записываться на игры и создавать свои события',\n    registerFirstName: 'Имя',\n    registerLastName: 'Фамилия',\n    registerFirstNameRequired: 'Укажите имя',\n    registerLastNameRequired: 'Укажите фамилию',\n    registerCity: 'Город',\n    registerCityOptional: 'Не указывать',\n    registerPasswordConfirm: 'Повторите пароль',\n    registerPasswordHint: 'Не менее 8 символов, хотя бы одна буква и цифра',\n    registerPasswordMismatch: 'Пароли не совпадают',\n    registerSubmit: 'Зарегистрироваться',\n    registerHaveAccount: 'Уже есть аккаунт?',\n    registerLoginLink: 'Войти',\n    loginNoAccount: 'Нет аккаунта?',\n    loginRegisterLink: 'Зарегистрироваться',\n    demoTitle: 'Демо-доступы',",
)])
patch("apps/admin-web/src/i18n/locales/en.ts", [(
    "'auth.demoTitle': 'Demo accounts',",
    "'auth.registerTitle': 'Sign up',\n  'auth.registerSubtitle': 'Create an account to join games and organize your own events',\n  'auth.registerFirstName': 'First name',\n  'auth.registerLastName': 'Last name',\n  'auth.registerFirstNameRequired': 'Enter your first name',\n  'auth.registerLastNameRequired': 'Enter your last name',\n  'auth.registerCity': 'City',\n  'auth.registerCityOptional': 'Not specified',\n  'auth.registerPasswordConfirm': 'Confirm password',\n  'auth.registerPasswordHint': 'At least 8 characters, one letter and one digit',\n  'auth.registerPasswordMismatch': 'Passwords do not match',\n  'auth.registerSubmit': 'Sign up',\n  'auth.registerHaveAccount': 'Already have an account?',\n  'auth.registerLoginLink': 'Sign in',\n  'auth.loginNoAccount': 'No account?',\n  'auth.loginRegisterLink': 'Sign up',\n  'auth.demoTitle': 'Demo accounts',",
)])
patch("apps/admin-web/src/i18n/locales/ky.ts", [(
    "'auth.demoTitle': 'Демо аккаунттар',",
    "'auth.registerTitle': 'Катталуу',\n  'auth.registerSubtitle': 'Оюндарга жазылуу жана өз иш-чараларыңызды түзүү үчүн аккаунт ачыңыз',\n  'auth.registerFirstName': 'Аты',\n  'auth.registerLastName': 'Фамилиясы',\n  'auth.registerFirstNameRequired': 'Атыңызды жазыңыз',\n  'auth.registerLastNameRequired': 'Фамилияңызды жазыңыз',\n  'auth.registerCity': 'Шаар',\n  'auth.registerCityOptional': 'Көрсөтпөө',\n  'auth.registerPasswordConfirm': 'Паролду кайталаңыз',\n  'auth.registerPasswordHint': 'Кеминде 8 белги, жок дегенде бир тамга жана цифра',\n  'auth.registerPasswordMismatch': 'Паролдор дал келбейт',\n  'auth.registerSubmit': 'Катталуу',\n  'auth.registerHaveAccount': 'Аккаунтуңуз барбы?',\n  'auth.registerLoginLink': 'Кирүү',\n  'auth.loginNoAccount': 'Аккаунтуңуз жокпу?',\n  'auth.loginRegisterLink': 'Катталуу',\n  'auth.demoTitle': 'Демо аккаунттар',",
)])
# login page link
patch("apps/admin-web/src/pages/LoginPage.tsx", [(
    "          <p className=\"auth-card__footer\">{ru.auth.footer}</p>",
    "          <p className=\"auth-card__footer\">\n            {ru.auth.loginNoAccount}{' '}\n            <Link to=\"/register\">{ru.auth.loginRegisterLink}</Link>\n          </p>\n          <p className=\"auth-card__footer\">{ru.auth.footer}</p>",
), (
    "import { Navigate, useLocation, useNavigate } from 'react-router-dom';",
    "import { Link, Navigate, useLocation, useNavigate } from 'react-router-dom';",
)])
# route
patch("apps/admin-web/src/App.tsx", [(
    "import { LoginPage } from '@/pages/LoginPage';",
    "import { LoginPage } from '@/pages/LoginPage';\nimport { RegisterPage } from '@/pages/RegisterPage';",
), (
    "      <Route path=\"/login\" element={<LoginPage />} />",
    "      <Route path=\"/login\" element={<LoginPage />} />\n      <Route path=\"/register\" element={<RegisterPage />} />",
)])
print("registration page wired")

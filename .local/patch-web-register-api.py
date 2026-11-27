from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:60].replace("\n"," ")); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_text(text, encoding="utf-8")

patch("apps/admin-web/src/api/types.ts", [(
    "export interface LoginRequest {\n  email: string;\n  password: string;\n}",
    "export interface LoginRequest {\n  email: string;\n  password: string;\n}\n\nexport interface RegisterRequest {\n  email: string;\n  password: string;\n  firstName: string;\n  lastName: string;\n  cityId?: string | null;\n  preferredLanguage?: string | null;\n}",
)])
patch("apps/admin-web/src/api/client.ts", [(
    "export const authApi = {\n  login(payload: LoginRequest): Promise<AuthResponse> {\n    return request<AuthResponse>('/auth/login', { method: 'POST', body: payload, auth: false });\n  },",
    "export const authApi = {\n  login(payload: LoginRequest): Promise<AuthResponse> {\n    return request<AuthResponse>('/auth/login', { method: 'POST', body: payload, auth: false });\n  },\n  register(payload: RegisterRequest): Promise<AuthResponse> {\n    return request<AuthResponse>('/auth/register', { method: 'POST', body: payload, auth: false });\n  },",
), (
    "import type { AuthResponse, LoginRequest, ProblemDetails } from './types';",
    "import type { AuthResponse, LoginRequest, ProblemDetails, RegisterRequest } from './types';",
)])
patch("apps/admin-web/src/auth/AuthContext.tsx", [(
    "import type { LoginRequest, Role, UserDto } from '@/api/types';",
    "import type { LoginRequest, RegisterRequest, Role, UserDto } from '@/api/types';",
), (
    "  login: (credentials: LoginRequest) => Promise<UserDto>;",
    "  login: (credentials: LoginRequest) => Promise<UserDto>;\n  register: (payload: RegisterRequest) => Promise<UserDto>;",
), (
    "  const logout = useCallback(async (): Promise<void> => {",
    "  const register = useCallback(async (payload: RegisterRequest): Promise<UserDto> => {\n    const tokens = await authApi.register(payload);\n    setTokens(tokens);\n    setUser(tokens.user);\n    setStatus('authenticated');\n    return tokens.user;\n  }, []);\n\n  const logout = useCallback(async (): Promise<void> => {",
), (
    "      login,\n      logout,",
    "      login,\n      register,\n      logout,",
), (
    "    [status, user, login, logout],",
    "    [status, user, login, register, logout],",
)])
print("auth registration api patched")
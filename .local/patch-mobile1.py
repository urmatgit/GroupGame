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

# mobile types
patch("apps/mobile/src/api/types.ts", [(
    "export type GameDto = {",
    "export type GameFormat = 'Game' | 'Training' | 'Leisure' | 'Meetup';\n\nexport type GameDto = {",
), (
    "  description?: string | null;\n  rules?: string | null;\n  visibility?: GameVisibility;",
    "  description?: string | null;\n  rules?: string | null;\n  format?: GameFormat;\n  coverImageUrl?: string | null;\n  visibility?: GameVisibility;",
), (
    "  rating?: number | null;\n  isOrganizer?: boolean;\n};",
    "  rating?: number | null;\n  isOrganizer?: boolean;\n  levelName?: string | null;\n  reliability?: number | null;\n};",
), (
    "export type CreateGameRequest = {\n  sportId: string;",
    "export type CreateGameRequest = {\n  sportId: string;\n  format?: GameFormat;",
)])

# mobile filters
patch("apps/mobile/src/lib/filters.ts", [(
    "import type { GameSort, GameStatus } from '@/api/types';",
    "import type { GameFormat, GameSort, GameStatus } from '@/api/types';",
), (
    "  sort: GameSort;\n  status: GameStatus | '';\n};",
    "  sort: GameSort;\n  status: GameStatus | '';\n  format: GameFormat | '';\n};",
), (
    "  sort: 'startAt',\n  status: '',\n};",
    "  sort: 'startAt',\n  status: '',\n  format: '',\n};",
), (
    "  if (filters.status) count += 1;\n  return count;",
    "  if (filters.status) count += 1;\n  if (filters.format) count += 1;\n  return count;",
), (
    "  if (filters.status) query.status = filters.status;\n  query.sort = filters.sort;",
    "  if (filters.status) query.status = filters.status;\n  if (filters.format) query.format = filters.format;\n  query.sort = filters.sort;",
), (
    "  if (filters.status) params.status = filters.status;\n  return params;",
    "  if (filters.status) params.status = filters.status;\n  if (filters.format) params.format = filters.format;\n  return params;",
)])
print("mobile types/filters patched")
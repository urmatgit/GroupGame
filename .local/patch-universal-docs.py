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

patch("docs/API.md", [
 ("| GET | `/api/games` | каталог: `page,pageSize,cityId,sportId,levelId,venueId,dateFrom,dateTo,timeFrom,timeTo,minFreePlaces,maxPrice,freeOnly,status,sort(startAt|distance|createdAt|popularity — регистронезависимо),lat,lng,radiusKm,search` |",
  "| GET | `/api/games` | каталог: `page,pageSize,cityId,sportId,levelId,venueId,dateFrom,dateTo,timeFrom,timeTo,minFreePlaces,maxPrice,freeOnly,status,format(Game|Training|Leisure|Meetup),sort(startAt|distance|createdAt|popularity — регистронезависимо),lat,lng,radiusKm,search` |"),
 ("| POST | `/api/games` | создание (нужен entitlement `CREATE_GAME`) — `CreateGameRequest` → 201 `GameDto` |",
  "| POST | `/api/games` | создание (нужен entitlement `CREATE_GAME`) — `CreateGameRequest` (включая `format` и опционально `coverImageUrl`) → 201 `GameDto` |"),
 ("| GET | `/api/games/{id}/participants` | `{main:[], waitlist:[]}` |",
  "| GET | `/api/games/{id}/participants` | `{main:[], waitlist:[]}`; участник: фото, рейтинг, `levelName`, `reliability` (0..100) |"),
 ("| POST | `/api/games/{id}/cancel` | `{reason}` → отмена, уведомления участникам |",
  "| POST | `/api/games/{id}/cancel` | `{reason}` → отмена, уведомления участникам |\n| POST | `/api/games/{id}/photo` | multipart `file` (jpeg/png/webp/gif ≤5 МБ), организатор/администратор → `{url}`; фото площадки в карточке |"),
])

# TZ registry rows
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = tz.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
rows = [
 "| CR-35 | Универсальные события, а не только спорт | Добавлен формат события `Game/Training/Leisure/Meetup` (Игра/Тренировка/Отдых/Встреча), категории «Пикник и отдых» и «Встречи и обсуждения»; в каталоге фильтр «Формат», «Каталог игр» переименован в «Каталог»; формат отображается в карточке и карточке события | ✅ |",
 "| CR-36 | Форматируемое описание и фото площадки | Описание поддерживает безопасный Markdown (заголовки, списки, жирный/курсив, ссылки) с предпросмотром; организатор загружает фото площадки (`POST /api/games/{id}/photo`), обложка видна в каталоге и карточке | ✅ |",
 "| CR-37 | Информация об участниках | В списке участников — фото из профиля, уровень по категории события и надёжность (доля посещённых среди отмеченных, 0..100); фото задаётся в профиле (веб/мобильный) | ✅ |",
]
if "CR-35" not in text:
    lines = text.split("\n")
    for i,line in enumerate(lines):
        if line.startswith("| CR-34 |"):
            for offset,row in enumerate(rows, start=1):
                lines.insert(i+offset,row)
            text = "\n".join(lines)
            print("OK TZ rows")
            break
tz.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# README features + screenshots
patch("README.md", [
 ("Каталог с фильтрами (город, спорт, уровень, даты, время, цена/бесплатно, свободные места, площадка,\nстатус, гео-радиус) и сортировкой в PostgreSQL; сервер сам считает занятость и статус набора.",
  "Каталог **«Каталог»** с фильтрами (город, категория, формат — игра/тренировка/отдых/встреча, уровень, даты, время, цена/бесплатно, свободные места, площадка, статус, гео-радиус) и сортировкой в PostgreSQL; сервер сам считает занятость и статус набора. Платформа поддерживает не только спорт: пикники, встречи и другие активности. Описание события — Markdown с предпросмотром, организатор может прикрепить фото площадки; в участниках — фото, уровень и надёжность."),
 ("### Каталог игр на карте",
  "### Универсальный каталог и события\n\n![Каталог: формат «Отдых»](docs/screenshots/55-web-catalog-leisure.png)\n\n![Пикник: описание Markdown и фото площадки](docs/screenshots/56-web-leisure-detail.png)\n\n![Участники: фото, уровень, надёжность](docs/screenshots/57-web-participants-info.png)\n\n![Мобильный каталог: форматы](docs/screenshots/58-mobile-catalog-universal.png)\n\n### Каталог игр на карте"),
])
print("docs patched")
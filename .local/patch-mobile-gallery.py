from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:70].replace("\n"," ")); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_text(text, encoding="utf-8")

# mobile types
patch("apps/mobile/src/api/types.ts", [(
    "export type GameDto = {",
    "export type GamePhotoDto = { id: string; url: string; isCover: boolean };\n\nexport type GameDto = {",
), (
    "  coverImageUrl?: string | null;",
    "  coverImageUrl?: string | null;\n  photos?: GamePhotoDto[];",
)])

# mobile detail imports/state/gallery/modal
patch("apps/mobile/app/game/[id].tsx", [
    ("  ChevronRight,\n  Clock,", "  ChevronLeft,\n  ChevronRight,\n  Clock,"),
    ("import {\n  Linking,\n  Pressable,\n  ScrollView,\n  Share,\n  StyleSheet,\n  View,\n} from 'react-native';",
     "import {\n  Image,\n  Linking,\n  Modal,\n  Pressable,\n  ScrollView,\n  Share,\n  StyleSheet,\n  View,\n} from 'react-native';"),
    ("import { formatDateTime, formatDuration, formatGameWhen, formatMoney } from '@/lib/datetime';",
     "import { formatDateTime, formatDuration, formatGameWhen, formatMoney } from '@/lib/datetime';\nimport { resolveMediaUrl } from '@/lib/media';"),
    ("  const [joinResult, setJoinResult] = useState<ParticipationDto | null>(null);",
     "  const [joinResult, setJoinResult] = useState<ParticipationDto | null>(null);\n  const [photoIndex, setPhotoIndex] = useState<number | null>(null);"),
    ("  const venueLabel = game.venueName ?? game.address ?? strings.game.venueNotSet;",
     "  const venueLabel = game.venueName ?? game.address ?? strings.game.venueNotSet;\n  const photos = game.photos ?? [];"),
    ("""          <View style={styles.badgeRow}>
            <Badge label={game.sportName ?? strings.common.allSports} tone="primary" />
            {game.levelName ? <Badge label={game.levelName} tone="neutral" /> : null}
            <Badge label={getVisibilityLabel(game.visibility)} tone="neutral" />
          </View>""",
     """          <View style={styles.badgeRow}>
            <Badge label={game.sportName ?? strings.common.allSports} tone="primary" />
            {game.levelName ? <Badge label={game.levelName} tone="neutral" /> : null}
            <Badge label={getVisibilityLabel(game.visibility)} tone="neutral" />
          </View>

          {photos.length > 0 ? (
            <ScrollView
              horizontal
              showsHorizontalScrollIndicator={false}
              contentContainerStyle={styles.gallery}
            >
              {photos.map((photo, index) => (
                <Pressable
                  key={photo.id}
                  onPress={() => setPhotoIndex(index)}
                  accessibilityRole="imagebutton"
                  accessibilityLabel={strings.game.openPhoto}
                  style={styles.galleryItem}
                >
                  <Image
                    source={{ uri: resolveMediaUrl(photo.url) ?? '' }}
                    style={styles.galleryImage}
                    resizeMode="cover"
                  />
                  {photo.isCover ? <Badge label={strings.game.coverLabel} tone="primary" /> : null}
                </Pressable>
              ))}
            </ScrollView>
          ) : null}"""),
    ("""      </BottomSheet>
    </SafeAreaView>
  );
}""",
     """      </BottomSheet>

      <Modal
        visible={photoIndex !== null}
        transparent
        animationType="fade"
        onRequestClose={() => setPhotoIndex(null)}
      >
        <View style={styles.viewer}>
          <Pressable style={StyleSheet.absoluteFill} onPress={() => setPhotoIndex(null)} />
          {photoIndex !== null && photos[photoIndex] ? (
            <Image
              source={{ uri: resolveMediaUrl(photos[photoIndex].url) ?? '' }}
              style={styles.viewerImage}
              resizeMode="contain"
            />
          ) : null}
          <Pressable
            onPress={() => setPhotoIndex(null)}
            accessibilityRole="button"
            accessibilityLabel={strings.common.close}
            style={styles.viewerClose}
          >
            <AppText variant="h3" color={colors.white}>×</AppText>
          </Pressable>
          {photos.length > 1 ? (
            <>
              <Pressable
                onPress={() =>
                  setPhotoIndex((current) =>
                    current === null ? null : (current - 1 + photos.length) % photos.length,
                  )
                }
                accessibilityRole="button"
                accessibilityLabel={strings.game.previousPhoto}
                style={[styles.viewerNav, styles.viewerNavLeft]}
              >
                <ChevronLeft size={34} color={colors.white} strokeWidth={2.4} />
              </Pressable>
              <Pressable
                onPress={() =>
                  setPhotoIndex((current) =>
                    current === null ? null : (current + 1) % photos.length,
                  )
                }
                accessibilityRole="button"
                accessibilityLabel={strings.game.nextPhoto}
                style={[styles.viewerNav, styles.viewerNavRight]}
              >
                <ChevronRight size={34} color={colors.white} strokeWidth={2.4} />
              </Pressable>
            </>
          ) : null}
          <View style={styles.viewerCounter}>
            <AppText variant="caption" color={colors.white}>
              {(photoIndex ?? 0) + 1} / {photos.length}
            </AppText>
          </View>
        </View>
      </Modal>
    </SafeAreaView>
  );
}"""),
    ("""  badgeRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.xs,
  },""",
     """  badgeRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.xs,
  },
  gallery: {
    flexDirection: 'row',
    gap: spacing.sm,
    paddingVertical: spacing.xs,
  },
  galleryItem: {
    width: 240,
    height: 150,
    borderRadius: radius.lg,
    overflow: 'hidden',
    backgroundColor: colors.surface,
    borderWidth: 1,
    borderColor: colors.line,
  },
  galleryImage: {
    width: 240,
    height: 150,
  },
  viewer: {
    flex: 1,
    backgroundColor: 'rgba(2, 6, 23, 0.94)',
    alignItems: 'center',
    justifyContent: 'center',
    padding: spacing.lg,
  },
  viewerImage: {
    width: '100%',
    height: '82%',
    borderRadius: radius.lg,
  },
  viewerClose: {
    position: 'absolute',
    top: 48,
    right: 20,
    width: 40,
    height: 40,
    borderRadius: 20,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(255,255,255,0.16)',
  },
  viewerNav: {
    position: 'absolute',
    top: '50%',
    marginTop: -32,
    width: 56,
    height: 74,
    borderRadius: radius.md,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(255,255,255,0.16)',
  },
  viewerNavLeft: { left: 12 },
  viewerNavRight: { right: 12 },
  viewerCounter: {
    position: 'absolute',
    bottom: 32,
    paddingHorizontal: 12,
    paddingVertical: 4,
    borderRadius: radius.pill,
    backgroundColor: 'rgba(255,255,255,0.16)',
  },"""),
])

# mobile i18n keys
patch("apps/mobile/src/i18n/ru.ts", [(
    "    description: 'Описание',",
    "    description: 'Описание',\n    openPhoto: 'Открыть фото на весь экран',\n    coverLabel: 'Обложка',\n    previousPhoto: 'Предыдущее фото',\n    nextPhoto: 'Следующее фото',",
)])
patch("apps/mobile/src/i18n/locales/en.ts", [(
    "'game.description': 'Description',",
    "'game.description': 'Description',\n  'game.openPhoto': 'Open photo full screen',\n  'game.coverLabel': 'Cover',\n  'game.previousPhoto': 'Previous photo',\n  'game.nextPhoto': 'Next photo',",
)])
patch("apps/mobile/src/i18n/locales/ky.ts", [(
    "'game.description': 'Сүрөттөмө',",
    "'game.description': 'Сүрөттөмө',\n  'game.openPhoto': 'Сүрөттү толук экранда ачуу',\n  'game.coverLabel': 'Обложка',\n  'game.previousPhoto': 'Мурунку сүрөт',\n  'game.nextPhoto': 'Кийинки сүрөт',",
)])
print("mobile gallery patched")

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

patch("apps/mobile/src/lib/filters.ts", [(
    "    status: status === 'Open' || status === 'Full' ? status : '',\n  };",
    "    status: status === 'Open' || status === 'Full' ? status : '',\n    format: (['Game','Training','Leisure','Meetup'] as string[]).includes(paramValue(params, 'format') ?? '')\n      ? (paramValue(params, 'format') as GameFormat)\n      : '',\n  };",
)])

# feed chips + isFiltered
patch("apps/mobile/app/(tabs)/index.tsx", [(
    "      filters.query,\n  );",
    "      filters.query ||\n      filters.format,\n  );",
), (
    """      <FlatList
        horizontal
        data={[
          {
            key: 'free',""",
    """      <FlatList
        horizontal
        data={[
          { key: 'format-all', label: strings.filters.allFormats, format: '' },
          { key: 'format-game', label: strings.formats.Game, format: 'Game' },
          { key: 'format-training', label: strings.formats.Training, format: 'Training' },
          { key: 'format-leisure', label: strings.formats.Leisure, format: 'Leisure' },
          { key: 'format-meetup', label: strings.formats.Meetup, format: 'Meetup' },
        ]}
        keyExtractor={(item) => item.key}
        showsHorizontalScrollIndicator={false}
        contentContainerStyle={styles.chipsRow}
        renderItem={({ item }) => (
          <Chip
            label={item.label}
            selected={filters.format === item.format}
            onPress={() => updateFilters({ format: item.format as typeof filters.format })}
          />
        )}
      />

      <FlatList
        horizontal
        data={[
          {
            key: 'free',""",
)])

# GameCard: format label + cover
patch("apps/mobile/src/components/domain/GameCard.tsx", [(
    "import { Pressable, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';",
    "import { Image, Pressable, StyleSheet, View, type StyleProp, type ViewStyle } from 'react-native';",
), (
    "  const venueLabel = game.venueName ?? game.address ?? game.cityName ?? strings.game.venueNotSet;",
    "  const venueLabel = game.venueName ?? game.address ?? game.cityName ?? strings.game.venueNotSet;\n  const formatLabel = strings.formats[(game.format ?? 'Game') as keyof typeof strings.formats] ?? strings.formats.Game;",
), (
    """      <LinearGradient
        colors={[visual.gradient[0], visual.gradient[1]]}""",
    """      {game.coverImageUrl ? (
        <Image source={{ uri: game.coverImageUrl }} style={styles.cover} resizeMode="cover" />
      ) : null}
      <LinearGradient
        colors={[visual.gradient[0], visual.gradient[1]]}""",
), (
    """            <AppText variant="caption" color={colors.white} numberOfLines={1}>
              {game.sportName ?? strings.common.allSports}
              {game.levelName ? ` · ${game.levelName}` : ''}
            </AppText>""",
    """            <AppText variant="caption" color={colors.white} numberOfLines={1}>
              {formatLabel}
              {' · '}
              {game.sportName ?? strings.common.allSports}
              {game.levelName ? ` · ${game.levelName}` : ''}
            </AppText>""",
), (
    """const styles = StyleSheet.create({
  card: {""",
    """const styles = StyleSheet.create({
  cover: {
    width: '100%',
    height: 120,
  },
  card: {""",
)])

# ParticipantRow: level + reliability
patch("apps/mobile/src/components/domain/ParticipantRow.tsx", [(
    """          {joinedLabel ? (
            <AppText variant="caption" color={colors.mutedLight} numberOfLines={1}>
              {strings.participants.joinedAt(joinedLabel)}
            </AppText>
          ) : null}""",
    """          {joinedLabel ? (
            <AppText variant="caption" color={colors.mutedLight} numberOfLines={1}>
              {strings.participants.joinedAt(joinedLabel)}
            </AppText>
          ) : null}
          {participant.levelName ? (
            <AppText variant="caption" color={colors.mutedLight} numberOfLines={1}>
              {strings.participants.level}: {participant.levelName}
            </AppText>
          ) : null}
          {typeof participant.reliability === 'number' ? (
            <AppText variant="caption" color={colors.mutedLight} numberOfLines={1}>
              {strings.participants.reliability}: {participant.reliability}%
            </AppText>
          ) : null}""",
)])
print("mobile ui patched")
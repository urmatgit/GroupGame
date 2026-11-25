import { useRouter } from 'expo-router';
import {
  BookOpen,
  Check,
  ChevronDown,
  ChevronUp,
  Clock,
  Flag,
  ListOrdered,
  Search,
  ShieldCheck,
  Star,
  Users,
  type LucideIcon,
} from 'lucide-react-native';
import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { AppText } from '@/components/ui/AppText';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { ScreenHeader } from '@/components/ui/Screen';
import { SearchBar } from '@/components/ui/SearchBar';
import { EmptyState } from '@/components/ui/States';
import { colors, radius, spacing } from '@/design/tokens';
import { strings } from '@/i18n';

const ICONS: Record<string, LucideIcon> = {
  users: Users,
  list: ListOrdered,
  clock: Clock,
  check: Check,
  star: Star,
  flag: Flag,
  shield: ShieldCheck,
};

export default function HelpScreen() {
  const router = useRouter();
  const [search, setSearch] = useState('');
  const [openIndex, setOpenIndex] = useState<number | null>(0);

  const query = search.trim().toLowerCase();
  const sections = strings.help.sections.filter(
    (section) =>
      query.length === 0 ||
      section.title.toLowerCase().includes(query) ||
      section.paragraphs.some((paragraph) => paragraph.toLowerCase().includes(query)),
  );

  return (
    <SafeAreaView style={styles.screen} edges={['top', 'left', 'right']}>
      <ScreenHeader
        title={strings.help.title}
        subtitle={strings.help.subtitle}
        onBack={() => router.back()}
      />
      <ScrollView
        contentContainerStyle={styles.content}
        showsVerticalScrollIndicator={false}
        keyboardShouldPersistTaps="handled"
      >
        <SearchBar
          editable
          value={search}
          onChangeText={setSearch}
          placeholder={strings.help.searchPlaceholder}
        />

        {sections.length === 0 ? (
          <EmptyState icon={Search} title={strings.help.emptySearch} />
        ) : (
          sections.map((section) => {
            const index = strings.help.sections.indexOf(section);
            const open = openIndex === index;
            const Icon = ICONS[section.icon] ?? BookOpen;
            return (
              <Card key={section.title} style={styles.card} padded={false}>
                <Pressable
                  onPress={() => setOpenIndex(open ? null : index)}
                  accessibilityRole="button"
                  accessibilityState={{ expanded: open }}
                  accessibilityLabel={section.title}
                  style={styles.header}
                >
                  <View style={styles.iconWrap}>
                    <Icon size={20} color={colors.primary} strokeWidth={2.1} />
                  </View>
                  <AppText variant="bodyStrong" style={styles.title}>
                    {section.title}
                  </AppText>
                  {open ? (
                    <ChevronUp size={18} color={colors.muted} strokeWidth={2} />
                  ) : (
                    <ChevronDown size={18} color={colors.muted} strokeWidth={2} />
                  )}
                </Pressable>
                {open ? (
                  <View style={styles.paragraphs}>
                    {section.paragraphs.map((paragraph) => (
                      <AppText key={paragraph} variant="bodySm" color={colors.inkSoft}>
                        {paragraph}
                      </AppText>
                    ))}
                  </View>
                ) : null}
              </Card>
            );
          })
        )}

        <Card style={styles.contactCard}>
          <AppText variant="h3">{strings.help.contactTitle}</AppText>
          <AppText variant="bodySm" color={colors.muted}>
            {strings.help.contactText}
          </AppText>
          <Button
            label={strings.help.contactAction}
            variant="secondary"
            onPress={() => router.push('/complaint')}
          />
        </Card>
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: colors.bg,
  },
  content: {
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.huge,
    gap: spacing.sm,
  },
  card: {
    overflow: 'hidden',
  },
  header: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: spacing.md,
    padding: spacing.md,
    minHeight: 56,
  },
  iconWrap: {
    width: 36,
    height: 36,
    borderRadius: radius.md,
    backgroundColor: colors.primary50,
    alignItems: 'center',
    justifyContent: 'center',
  },
  title: {
    flex: 1,
  },
  paragraphs: {
    paddingHorizontal: spacing.md,
    paddingBottom: spacing.md,
    gap: spacing.sm,
  },
  contactCard: {
    gap: spacing.sm,
    marginTop: spacing.sm,
  },
});

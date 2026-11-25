import type { GameParticipantDto, RatingDto, SubmitRatingsRequest } from '@/api/types';
import { strings } from '@/i18n';
import { formatRating } from '@/lib/datetime';

export function clampScore(score: number): number {
  if (!Number.isFinite(score)) return 0;
  return Math.min(5, Math.max(0, Math.round(score)));
}

export function starsFromScore(score: number | null | undefined): number {
  return clampScore(Number(score ?? 0));
}

export function isValidScore(score: number): boolean {
  return Number.isInteger(score) && score >= 1 && score <= 5;
}

export function formatScore(score: number | null | undefined): string {
  return formatRating(score);
}

export function getScoreLabel(score: number): string {
  const index = clampScore(score) - 1;
  return strings.reviews.scores[index] ?? '';
}

export function averageScore(scores: number[]): number {
  const valid = scores.filter(isValidScore);
  if (valid.length === 0) return 0;
  const sum = valid.reduce((acc, score) => acc + score, 0);
  return sum / valid.length;
}

/** Массив из 5 элементов: количество оценок 1..5. */
export function ratingDistribution(scores: number[]): number[] {
  const buckets = [0, 0, 0, 0, 0];
  for (const score of scores) {
    if (isValidScore(score)) {
      const index = score - 1;
      buckets[index] = (buckets[index] ?? 0) + 1;
    }
  }
  return buckets;
}

export function canRateParticipant(
  participant: GameParticipantDto,
  myUserId: string | null | undefined,
): boolean {
  return !!participant.userId && participant.userId !== myUserId;
}

export function countRated(scores: Record<string, number>): number {
  return Object.values(scores).filter(isValidScore).length;
}

export function buildRatingsRequest(
  scores: Record<string, number>,
  comment: string,
): SubmitRatingsRequest {
  const trimmed = comment.trim();
  return {
    ratings: Object.entries(scores)
      .filter(([, score]) => isValidScore(score))
      .map(([toUserId, score]) => ({
        toUserId,
        score,
        comment: trimmed.length > 0 ? trimmed : null,
      })),
  };
}

export function describeRating(rating: RatingDto): string {
  const parts: string[] = [];
  if (rating.fromUserName) parts.push(strings.reviews.ratedBy(rating.fromUserName));
  if (typeof rating.score === 'number') parts.push(formatScore(rating.score));
  return parts.join(' · ');
}

export function sumRatings(scores: number[]): { average: number; count: number } {
  const valid = scores.filter(isValidScore);
  return { average: averageScore(valid), count: valid.length };
}

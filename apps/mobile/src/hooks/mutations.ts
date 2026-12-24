import { useMutation, useQueryClient, type QueryClient } from '@tanstack/react-query';

import {
  authApi,
  complaintsApi,
  gamesApi,
  notificationsApi,
  subscriptionsApi,
  templatesApi,
  usersApi,
} from '@/api/endpoints';
import { queryKeys } from '@/api/queryKeys';
import type {
  CreateComplaintRequest,
  CreateGameRequest,
  CreateTemplateRequest,
  LeaveGameRequest,
  ParticipationDto,
  NotificationPreferences,
  RemoveParticipantRequest,
  SubmitRatingsRequest,
  UpdateGameRequest,
  UpdateProfileRequest,
  UpdateUserSportsRequest,
  UserDto,
} from '@/api/types';
import { useAuth } from '@/auth/AuthContext';

function invalidateGame(queryClient: QueryClient, gameId?: string): void {
  void queryClient.invalidateQueries({ queryKey: ['games'] });
  void queryClient.invalidateQueries({ queryKey: queryKeys.myGames('organizer', 'upcoming') });
  if (gameId) {
    void queryClient.invalidateQueries({ queryKey: queryKeys.games.detail(gameId) });
    void queryClient.invalidateQueries({ queryKey: queryKeys.games.participants(gameId) });
  }
}

export function useUpdateProfile() {
  const queryClient = useQueryClient();
  const { updateUser } = useAuth();
  return useMutation<UserDto, Error, UpdateProfileRequest>({
    mutationFn: (payload) => usersApi.updateMe(payload),
    onSuccess: (user) => {
      updateUser(user);
      void queryClient.invalidateQueries({ queryKey: queryKeys.users.me });
    },
  });
}

export function useUpdateSports() {
  const queryClient = useQueryClient();
  const { updateUser } = useAuth();
  return useMutation<UserDto, Error, UpdateUserSportsRequest>({
    mutationFn: (payload) => usersApi.updateSports(payload),
    onSuccess: (user) => {
      updateUser(user);
      void queryClient.invalidateQueries({ queryKey: queryKeys.users.me });
    },
  });
}

export function useUploadPhoto() {
  const queryClient = useQueryClient();
  const { updateUser } = useAuth();
  return useMutation<UserDto, Error, FormData>({
    mutationFn: (formData) => usersApi.uploadPhoto(formData),
    onSuccess: (user) => {
      updateUser(user);
      void queryClient.invalidateQueries({ queryKey: queryKeys.users.me });
    },
  });
}

export function useDeleteAccount() {
  return useMutation<void, Error, void>({
    mutationFn: () => usersApi.deleteMe(),
  });
}

export function useRevokeSession() {
  const queryClient = useQueryClient();
  return useMutation<void, Error, string>({
    mutationFn: (sessionId) => authApi.revokeSession(sessionId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.users.sessions });
    },
  });
}

export function useCreateGame() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: CreateGameRequest) => gamesApi.create(payload),
    onSuccess: () => {
      invalidateGame(queryClient);
      void queryClient.invalidateQueries({ queryKey: queryKeys.subscription.me });
    },
  });
}

export function useUpdateGame(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: UpdateGameRequest) => gamesApi.update(gameId ?? '', payload),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useUploadGamePhoto(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (formData: FormData) => gamesApi.uploadPhoto(gameId ?? '', formData),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useCancelGame(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (reason: string) => gamesApi.cancel(gameId ?? '', { reason }),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useCreateGameTeam(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (name: string) => gamesApi.createTeam(gameId ?? '', name),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useJoinGameTeam(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (teamId: string) => gamesApi.joinTeam(gameId ?? '', teamId),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useAddGameTeamMembers(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ teamId, userIds }: { teamId: string; userIds: string[] }) =>
      gamesApi.addTeamMembers(gameId ?? '', teamId, userIds),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useJoinGame(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation<ParticipationDto, Error, number>({
    mutationFn: (guests: number) => gamesApi.join(gameId ?? '', guests),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useLeaveGame(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: LeaveGameRequest = {}) => gamesApi.leave(gameId ?? '', payload),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useRemoveParticipant(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { userId: string; reason?: string }) =>
      gamesApi.removeParticipant(gameId ?? '', input.userId, {
        reason: input.reason,
      } satisfies RemoveParticipantRequest),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function usePromoteParticipant(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (userId: string) => gamesApi.promoteParticipant(gameId ?? '', userId),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useSubmitAttendance(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: import('@/api/types').SubmitAttendanceRequest) =>
      gamesApi.submitAttendance(gameId ?? '', payload),
    onSuccess: () => invalidateGame(queryClient, gameId),
  });
}

export function useSubmitRatings(gameId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: SubmitRatingsRequest) => gamesApi.submitRatings(gameId ?? '', payload),
    onSuccess: () => {
      invalidateGame(queryClient, gameId);
      void queryClient.invalidateQueries({ queryKey: queryKeys.games.ratings(gameId ?? '') });
    },
  });
}

export function useCreateComplaint() {
  return useMutation({
    mutationFn: (payload: CreateComplaintRequest) => complaintsApi.create(payload),
  });
}

export function useCreateTemplate() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: CreateTemplateRequest) => templatesApi.create(payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.templates.all });
      void queryClient.invalidateQueries({ queryKey: queryKeys.subscription.me });
    },
  });
}

export function usePauseTemplate(templateId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (paused: boolean) => templatesApi.pause(templateId ?? '', paused),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.templates.all });
      void queryClient.invalidateQueries({ queryKey: queryKeys.templates.detail(templateId ?? '') });
    },
  });
}

export function useDeleteTemplate(templateId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => templatesApi.remove(templateId ?? ''),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.templates.all });
    },
  });
}

export function useCheckout() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (variables: { planCode: string; acceptOrganizerAgreement: boolean }) =>
      subscriptionsApi.checkout(variables.planCode, variables.acceptOrganizerAgreement),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.subscription.me });
      void queryClient.invalidateQueries({ queryKey: queryKeys.subscription.plans });
    },
  });
}

/** Демо-платёж: Pending -> PendingApproval (права выдаст администратор). */
export function useSimulatePayment() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (subscriptionId: string) => subscriptionsApi.simulatePayment(subscriptionId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.subscription.me });
      void queryClient.invalidateQueries({ queryKey: queryKeys.subscription.plans });
    },
  });
}

export function useCancelSubscription() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => subscriptionsApi.cancel(),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.subscription.me });
    },
  });
}

export function useMarkNotificationRead() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (notificationId: string) => notificationsApi.markRead(notificationId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['notifications'] });
    },
  });
}

export function useReadAllNotifications() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => notificationsApi.readAll(),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['notifications'] });
    },
  });
}

export function useUpdateNotificationPreferences() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: NotificationPreferences) => notificationsApi.updatePreferences(payload),
    onSuccess: (preferences) => {
      queryClient.setQueryData(queryKeys.notifications.preferences, preferences);
      void queryClient.invalidateQueries({ queryKey: queryKeys.notifications.preferences });
    },
  });
}

export function useDeleteNotificationPreferencesCache() {
  const queryClient = useQueryClient();
  return () => queryClient.removeQueries({ queryKey: queryKeys.notifications.preferences });
}

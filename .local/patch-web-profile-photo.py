from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:60]); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_text(text, encoding="utf-8")

patch("apps/admin-web/src/api/endpoints.ts", [(
    "  uploadGamePhoto: async (gameId: string, file: File): Promise<string> => {\n    const result = await uploadFile<{ url: string }>(`/games/${gameId}/photo`, file);\n    return result.url;\n  },",
    "  uploadGamePhoto: async (gameId: string, file: File): Promise<string> => {\n    const result = await uploadFile<{ url: string }>(`/games/${gameId}/photo`, file);\n    return result.url;\n  },\n  uploadMyPhoto: async (file: File): Promise<string> => {\n    const result = await uploadFile<{ url: string }>('/users/me/photo', file);\n    return result.url;\n  },",
)])

patch("apps/admin-web/src/pages/player/ProfilePage.tsx", [(
    "  const saveProfile = useMutation({",
    "  const uploadPhoto = useMutation({\n"
    "    mutationFn: (file: File) => playerApi.uploadMyPhoto(file),\n"
    "    onSuccess: async () => {\n"
    "      toast.success(ru.toast.saved);\n"
    "      await Promise.all([\n"
    "        queryClient.invalidateQueries({ queryKey: ['player', 'profile'] }),\n"
    "        queryClient.invalidateQueries({ queryKey: ['auth'] }),\n"
    "      ]);\n"
    "    },\n"
    "    onError: (error) => toast.error(ru.toast.error, (error as ApiError).message ?? ru.errors.unknown),\n"
    "  });\n\n"
    "  const saveProfile = useMutation({",
), (
    """              <div className="profile-identity">
                <Avatar firstName={profile.firstName} lastName={profile.lastName} photoUrl={profile.photoUrl} size="lg" />
                <div>""",
    """              <div className="profile-identity">
                <div className="profile-identity__avatar">
                  <Avatar firstName={profile.firstName} lastName={profile.lastName} photoUrl={profile.photoUrl} size="lg" />
                  <label className="photo-upload photo-upload--small">
                    {uploadPhoto.isPending ? ru.player.game.uploadingPhoto : ru.player.profile.changePhoto}
                    <input
                      type="file"
                      accept="image/jpeg,image/png,image/webp,image/gif"
                      onChange={(event) => {
                        const file = event.target.files?.[0];
                        if (file) uploadPhoto.mutate(file);
                        event.target.value = '';
                      }}
                      disabled={uploadPhoto.isPending}
                    />
                  </label>
                </div>
                <div>""",
)])
print("profile photo patched")
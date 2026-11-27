from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\apps\admin-web\src\pages\player\PlayerGamePage.tsx")
text = p.read_text(encoding="utf-8")
old = """          <input
            type="file"
            accept="image/jpeg,image/png,image/webp,image/gif"
            onChange={(event) => {
              const file = event.target.files?.[0];
              if (file) uploadPhotoMutation.mutate(file);
              event.target.value = '';
            }}
            disabled={uploadPhotoMutation.isPending}
          />"""
new = """          <input
            type="file"
            multiple
            accept="image/jpeg,image/png,image/webp,image/gif"
            onChange={(event) => {
              const files = Array.from(event.target.files ?? []);
              if (files.length) uploadPhotoMutation.mutate(files);
              event.target.value = '';
            }}
            disabled={uploadPhotoMutation.isPending}
          />"""
if old in text:
    text = text.replace(old,new,1)
    p.write_text(text, encoding="utf-8")
    print("OK upload input")
else:
    print("WARN")
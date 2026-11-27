from PIL import Image
import os
src = Image.open(r'C:\Git\My\GroupGame\.local\brand\logo-source.png').convert('RGB')
print('corner pixel:', src.getpixel((0,0)))
root = r'C:\Git\My\GroupGame'

web_dir = os.path.join(root, 'apps', 'admin-web', 'public', 'brand')
mobile_assets = os.path.join(root, 'apps', 'mobile', 'assets')
os.makedirs(web_dir, exist_ok=True)
os.makedirs(mobile_assets, exist_ok=True)

def save(img, path, size):
    out = img.resize((size, size), Image.LANCZOS)
    out.save(path, 'PNG', optimize=True)
    print(path, size, os.path.getsize(path))

# web
save(src, os.path.join(web_dir, 'logo-512.png'), 512)
save(src, os.path.join(web_dir, 'logo-192.png'), 192)
save(src, os.path.join(web_dir, 'logo-64.png'), 64)
save(src, os.path.join(web_dir, 'favicon-32.png'), 32)
save(src, os.path.join(web_dir, 'apple-touch-icon.png'), 180)

# mobile
save(src, os.path.join(mobile_assets, 'icon.png'), 1024)
save(src, os.path.join(mobile_assets, 'splash-icon.png'), 512)
save(src, os.path.join(mobile_assets, 'logo.png'), 512)
save(src, os.path.join(mobile_assets, 'favicon.png'), 48)

# adaptive icon: transparent canvas, logo centered at ~66% (safe zone)
canvas = Image.new('RGBA', (1024, 1024), (0, 0, 0, 0))
inner = 676
logo = src.resize((inner, inner), Image.LANCZOS).convert('RGBA')
offset = (1024 - inner) // 2
canvas.paste(logo, (offset, offset), logo)
canvas.save(os.path.join(mobile_assets, 'adaptive-icon.png'), 'PNG', optimize=True)
print(os.path.join(mobile_assets, 'adaptive-icon.png'), os.path.getsize(os.path.join(mobile_assets, 'adaptive-icon.png')))
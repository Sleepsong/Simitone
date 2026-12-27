"""Make the app's launcher icon from Simitone's own icon (Simitone.Windows/Icon.ico, its 256 x 256 picture): nothing
is drawn here, the picture is only resized. Writes, under Resources/:
  mipmap-<density>/icon.png             the icon as it is, at 48 dp (Android 7, and launchers that don't use the next)
  mipmap-<density>/icon_foreground.png  the same picture in the middle of a 108 dp layer, for Android 8's adaptive
                                        icons: the launcher cuts its own shape out of the layer, and only what's
                                        within 33 dp of the middle is sure to show, so the picture is 68 dp across,
                                        which keeps the note and the plumbob inside that
  mipmap-anydpi-v26/icon.xml            the adaptive icon: that layer over the colour below
  values/icon_background.xml            the colour round it: the picture's own tile, at the middle of its edge
usage: make_icon.py [Icon.ico [Resources]]    (needs Pillow)"""
import os
import sys
from PIL import Image

here = os.path.dirname(os.path.abspath(__file__))
src = sys.argv[1] if len(sys.argv) > 1 else os.path.join(here, '..', '..', 'Simitone.Windows', 'Icon.ico')
out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(here, '..', 'Resources')

ico = Image.open(src)
ico.size = max(ico.ico.sizes())
ico.load()
icon = ico.convert('RGBA')
assert icon.size == (256, 256), icon.size

DENSITIES = {'mdpi': 1.0, 'hdpi': 1.5, 'xhdpi': 2.0, 'xxhdpi': 3.0, 'xxxhdpi': 4.0}
LAYER_DP, PICTURE_DP, SAFE_RADIUS_DP = 108, 68, 33


def resized(image, side):
    # (premultiplied, so the transparent corners don't leave a fringe of their own colour)
    pre = image.convert('RGBa').resize((side, side), Image.LANCZOS)
    return pre.convert('RGBA')


# the picture's coloured part (the note, the sharp and the plumbob) must stay inside what every launcher shows
reach = 0.0
pixels = icon.load()
for y in range(256):
    for x in range(256):
        r, g, b, a = pixels[x, y]
        if a > 200 and max(r, g, b) - min(r, g, b) > 64:
            reach = max(reach, ((x - 127.5) ** 2 + (y - 127.5) ** 2) ** 0.5)
assert reach * PICTURE_DP / 256 <= SAFE_RADIUS_DP, reach

for name, scale in DENSITIES.items():
    folder = os.path.join(out, 'mipmap-' + name)
    os.makedirs(folder, exist_ok=True)
    resized(icon, round(48 * scale)).save(os.path.join(folder, 'icon.png'), optimize=True)
    layer = Image.new('RGBA', (round(LAYER_DP * scale),) * 2, (0, 0, 0, 0))
    picture = resized(icon, round(PICTURE_DP * scale))
    at = (layer.width - picture.width) // 2
    layer.paste(picture, (at, at))
    layer.save(os.path.join(folder, 'icon_foreground.png'), optimize=True)

r, g, b, a = pixels[2, 128]
assert a == 255, a
os.makedirs(os.path.join(out, 'values'), exist_ok=True)
with open(os.path.join(out, 'values', 'icon_background.xml'), 'w', newline='\n') as f:
    f.write('<?xml version="1.0" encoding="utf-8"?>\n<resources>\n'
            '  <color name="icon_background">#%02X%02X%02X</color>\n</resources>\n' % (r, g, b))
os.makedirs(os.path.join(out, 'mipmap-anydpi-v26'), exist_ok=True)
with open(os.path.join(out, 'mipmap-anydpi-v26', 'icon.xml'), 'w', newline='\n') as f:
    f.write('<?xml version="1.0" encoding="utf-8"?>\n'
            '<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">\n'
            '  <background android:drawable="@color/icon_background" />\n'
            '  <foreground android:drawable="@mipmap/icon_foreground" />\n'
            '</adaptive-icon>\n')
print('icon: reach %.1f of 256, %.1f dp of %d' % (reach, reach * PICTURE_DP / 256, SAFE_RADIUS_DP))

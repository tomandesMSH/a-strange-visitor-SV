"""Turns the rendered door frames into pixel art with one shared palette.

python tools/pixelate_door.py <render folder> <output folder> [height] [colors]
"""
import os, sys
from PIL import Image, ImageEnhance

source, target = sys.argv[1], sys.argv[2]
height = int(sys.argv[3]) if len(sys.argv) > 3 else 180
colors = int(sys.argv[4]) if len(sys.argv) > 4 else 40
os.makedirs(target, exist_ok=True)

# every second frame: pixel art looks wrong when it moves too smoothly
names = sorted(p for p in os.listdir(source) if p.endswith(".jpg"))
names = names[1::2]
frames = []
for name in names:
    image = Image.open(os.path.join(source, name)).convert("RGB")
    image = image.resize((height * 16 // 9, height), Image.BOX)
    image = ImageEnhance.Brightness(image).enhance(1.25)
    image = ImageEnhance.Contrast(image).enhance(1.15)
    frames.append(ImageEnhance.Color(image).enhance(1.45))

# one palette for the whole animation, so colors don't flicker between frames
sheet = Image.new("RGB", (frames[0].width, height * len(frames)))
for i, frame in enumerate(frames):
    sheet.paste(frame, (0, i * height))
palette = sheet.quantize(colors, method=Image.MEDIANCUT, kmeans=2)
for i, frame in enumerate(frames):
    frame.quantize(palette=palette, dither=Image.Dither.NONE).save(os.path.join(target, f"{i:02d}.png"), optimize=True)

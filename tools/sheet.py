# contact sheet of rendered window states: sheet.py <out.png> <pictures...>
import sys
from PIL import Image
ims = [Image.open(x).convert("RGB").resize((1040, 680), Image.LANCZOS) for x in sys.argv[2:]]
s = Image.new("RGB", (2100, 700 * ((len(ims) + 1) // 2)), (40, 40, 44))
for k, i in enumerate(ims): s.paste(i, ((k % 2) * 1060, (k // 2) * 700))
s.save(sys.argv[1])

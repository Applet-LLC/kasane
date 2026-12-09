"""setup/Assets/banner.bmp を app.ico から作る。493x58 24bpp、背景は白、アイコンは右上 44x44。
使い方: python tools/icon/make-installer-banner.py（リポジトリのルートで実行）"""
from PIL import Image

ico = Image.open("kasane/Resources/app.ico")
sizes = ico.info.get("sizes") or {ico.size}
ico.size = max(sizes)  # 最大サイズを読み、縮小して画質を保つ
icon = ico.convert("RGBA").resize((44, 44), Image.LANCZOS)

banner = Image.new("RGB", (493, 58), (255, 255, 255))
banner.paste(icon, (493 - 44 - 7, 7), icon)
banner.save("setup/Assets/banner.bmp", "BMP")

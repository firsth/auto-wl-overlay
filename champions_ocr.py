"""
FC Champions ekranindaki "Performans" panelini okur:
    Galibiyetler  Yenilgiler   Kalan
         1            0          14
Ingilizce arayuz icin Wins / Losses / Remaining da desteklenir.
"""
import numpy as np
from PIL import Image, ImageOps

LEFT_KEYS = ("galib", "wins", "win")
MID_KEYS = ("yenil", "loss")
RIGHT_KEYS = ("kalan", "remaining", "left")
MAX_MATCHES = 15

_engine = None


def engine():
    global _engine
    if _engine is None:
        from rapidocr import RapidOCR
        _engine = RapidOCR(params={"Global.log_level": "error"})
    return _engine


def _box(b):
    xs = [p[0] for p in b]
    ys = [p[1] for p in b]
    return min(xs), min(ys), max(xs), max(ys)


def find_anchor(img):
    """Tam ekran OCR. Etiket satirinin goreli konumunu dondurur (x0,y0,x1,y1 0-1 arasi) ya da None."""
    out = engine()(img)
    if out is None or not getattr(out, "txts", None):
        return None
    W, H = img.size
    items = [(t.lower(), _box(b)) for b, t in zip(out.boxes, out.txts)]
    for txt, (x0, y0, x1, y1) in items:
        if not any(k in txt for k in LEFT_KEYS) or "süre" in txt or "sure" in txt:
            continue
        h = y1 - y0
        cy = (y0 + y1) / 2
        right = x1
        for t2, (a0, b0, a1, b1) in items:
            if abs((b0 + b1) / 2 - cy) < h and a0 > x0 and any(k in t2 for k in RIGHT_KEYS + MID_KEYS):
                right = max(right, a1)
        if right == x1 and not any(k in txt for k in RIGHT_KEYS):
            continue  # sag tarafta Kalan / Yenilgiler bulunamadi
        return (x0 / W, y0 / H, right / W, y1 / H)
    return None


def labels_present(img, anchor):
    """Hizli kontrol: kayitli konumda etiket yazisi duruyor mu?"""
    W, H = img.size
    x0, y0, x1, y1 = anchor
    h = (y1 - y0) * H
    crop = img.crop((int(x0 * W - h * 0.5), int(y0 * H - h * 0.3), int(x1 * W + h * 0.5), int(y1 * H + h * 0.3)))
    out = engine()(crop, use_det=False, use_cls=False)
    txt = "".join(getattr(out, "txts", None) or ()).lower()
    return any(k in txt for k in LEFT_KEYS) and any(k in txt for k in RIGHT_KEYS + MID_KEYS)


def _digit_mask(arr):
    a = arr.astype(np.int16)
    r, g, b = a[:, :, 0], a[:, :, 1], a[:, :, 2]
    blue = (b > 140) & (b - r > 50)
    if blue.sum() > 20:
        return blue
    # mavi degilse: parlak (beyaz) rakamlar
    lum = (r * 3 + g * 6 + b) / 10
    return lum > 185


def _prep(m, H):
    img = Image.fromarray((255 - m.astype(np.uint8) * 255).astype(np.uint8))
    img = ImageOps.expand(img, border=max(2, H // 2), fill=255)
    return img.resize((max(16, int(img.width * 48 / img.height)), 48), Image.LANCZOS).convert("RGB")


def read_numbers(img, anchor):
    """Etiketlerin altindaki sayilari oku. (wins, losses, remaining|None) ya da None."""
    W, H = img.size
    x0, y0, x1, y1 = anchor
    h = (y1 - y0) * H
    crop = img.crop((int(x0 * W - h), int(y1 * H), int(x1 * W + h), int(y1 * H + h * 1.9)))
    mask = _digit_mask(np.array(crop.convert("RGB")))
    rows = np.where(mask.any(1))[0]
    if len(rows) < 4:
        return None
    mask = mask[rows[0]:rows[-1] + 1]
    gh = mask.shape[0]
    cols = np.where(mask.any(0))[0]
    groups, start, prev = [], cols[0], cols[0]
    for x in cols[1:]:
        if x - prev > 0.6 * gh:
            groups.append((start, prev))
            start = x
        prev = x
    groups.append((start, prev))
    if len(groups) not in (2, 3) or len(groups) > 3:
        return None
    nums = []
    for g0, g1 in groups:
        out = engine()(_prep(mask[:, g0:g1 + 1], gh), use_det=False, use_cls=False)
        t = "".join(getattr(out, "txts", None) or ()).strip()
        t = t.replace("O", "0").replace("o", "0").replace("l", "1").replace("I", "1").replace("|", "1")
        if not t.isdigit():
            return None
        nums.append(int(t))
    w, l = nums[0], nums[1]
    k = nums[2] if len(nums) == 3 else None
    if w + l > MAX_MATCHES:
        return None
    if k is not None and w + l + k != MAX_MATCHES:
        return None
    return w, l, k

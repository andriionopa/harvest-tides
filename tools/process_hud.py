import os
import cv2
import numpy as np
from PIL import Image

SRC = "/Users/Apple/dev/game_phone/client/uikit"
OUT = "/Users/Apple/dev/game_phone/client/Assets/Resources/UI/HUD"
os.makedirs(OUT, exist_ok=True)


def remove_bg(bgr, tol=30, extra_seeds=None, erode=1):
    h, w = bgr.shape[:2]
    mask = np.zeros((h + 2, w + 2), np.uint8)
    xs = [0, w // 4, w // 2, 3 * w // 4, w - 1]
    seeds = [(x, 0) for x in xs] + [(x, h - 1) for x in xs]
    if extra_seeds:
        seeds += extra_seeds
    flags = 4 | (255 << 8) | cv2.FLOODFILL_MASK_ONLY | cv2.FLOODFILL_FIXED_RANGE
    for sx, sy in seeds:
        if mask[sy + 1, sx + 1] == 0:
            cv2.floodFill(bgr.copy(), mask, (sx, sy), 0, (tol, tol, tol), (tol, tol, tol), flags)
    bgmask = mask[1:h + 1, 1:w + 1].astype(bool)
    rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
    alpha = np.where(bgmask, 0, 255).astype(np.uint8)
    if erode > 0:
        alpha = cv2.erode(alpha, np.ones((3, 3), np.uint8), iterations=erode)
    return np.dstack([rgb, alpha])


def autocrop(rgba):
    ys, xs = np.where(rgba[..., 3] > 0)
    if len(ys) == 0:
        return rgba
    return rgba[ys.min():ys.max() + 1, xs.min():xs.max() + 1]


def split_rows(rgba, count):
    rows = rgba[..., 3].max(axis=1) > 0
    bands, start = [], None
    for i, filled in enumerate(rows):
        if filled and start is None:
            start = i
        elif not filled and start is not None:
            bands.append((start, i))
            start = None
    if start is not None:
        bands.append((start, len(rows)))
    bands.sort(key=lambda b: b[1] - b[0], reverse=True)
    bands = sorted(bands[:count])
    return [rgba[y0:y1] for y0, y1 in bands]


def despeckle(rgba, min_frac=0.004):
    solid = (rgba[..., 3] > 0).astype(np.uint8)
    count, labels, stats, _ = cv2.connectedComponentsWithStats(solid, 8)
    min_area = min_frac * solid.shape[0] * solid.shape[1]
    keep = np.zeros_like(solid, bool)
    for i in range(1, count):
        if stats[i, cv2.CC_STAT_AREA] >= min_area:
            keep |= labels == i
    out = rgba.copy()
    out[~keep, 3] = 0
    return out


def save(rgba, name):
    Image.fromarray(autocrop(despeckle(rgba)), "RGBA").save(os.path.join(OUT, name))
    print("wrote", name)


def load(name):
    return cv2.imread(os.path.join(SRC, name), cv2.IMREAD_COLOR)


def largest_component(rgba):
    solid = (rgba[..., 3] > 0).astype(np.uint8)
    count, labels, stats, _ = cv2.connectedComponentsWithStats(solid, 8)
    if count <= 1:
        return rgba
    best = 1 + int(np.argmax([stats[i, cv2.CC_STAT_AREA] for i in range(1, count)]))
    out = rgba.copy()
    out[labels != best, 3] = 0
    return out


def compose(empty, icon, cx, cy, scale_to=None):
    gp = Image.fromarray(icon, "RGBA")
    if scale_to:
        sc = scale_to / max(icon.shape[:2])
        gp = gp.resize((int(gp.width * sc), int(gp.height * sc)))
    base = Image.fromarray(empty.copy(), "RGBA")
    base.alpha_composite(gp, (int(cx - gp.width / 2), int(cy - gp.height / 2)))
    return np.array(base)


def build_pills(shift=20):
    bar = remove_bg(load("monetsbar_mainhud.jpeg"), 45, None, 3)
    gray = cv2.cvtColor(bar[..., :3], cv2.COLOR_RGB2GRAY)
    circ = cv2.HoughCircles(gray[:, :280], cv2.HOUGH_GRADIENT, 1, 400,
                            param1=120, param2=40, minRadius=80, maxRadius=140)
    if circ is None:
        save(bar, "coinbar.png")
        save(bar, "gembar.png")
        return
    cx, cy, r = circ[0][0]
    yy, xx = np.mgrid[0:bar.shape[0], 0:bar.shape[1]]
    d2 = (xx - cx) ** 2 + (yy - cy) ** 2

    coin_icon = bar.copy()
    coin_icon[d2 > (r + 2) ** 2, 3] = 0
    coin_icon = autocrop(coin_icon)

    empty = bar.copy()
    empty[(d2 <= (r + 6) ** 2) | ((xx < cx) & (d2 > (r + 3) ** 2)), 3] = 0

    gem = remove_bg(load("gembar_main.jpeg"), 60, [(512, 136)], 0)
    gem = autocrop(largest_component(autocrop(gem[:, :300])))
    rgb = gem[..., :3].astype(int)
    grayish = ((np.abs(rgb[..., 0] - rgb[..., 1]) < 28)
               & (np.abs(rgb[..., 1] - rgb[..., 2]) < 28)
               & (np.abs(rgb[..., 0] - rgb[..., 2]) < 28))
    gem[grayish & (rgb.max(2) < 228) & (gem[..., 3] > 0), 3] = 0
    gem = autocrop(largest_component(gem))

    icon_cx = cx + shift
    save(compose(empty, coin_icon, icon_cx, cy), "coinbar.png")
    save(compose(empty, gem, icon_cx + 60, cy, 2 * r * 1.02), "gembar.png")


def process(name_in, name_out, tol=30, center_seed=False, erode=1):
    bgr = load(name_in)
    h, w = bgr.shape[:2]
    extra = [(w // 2, h // 2)] if center_seed else None
    save(remove_bg(bgr, tol, extra, erode), name_out)


process("avatarka_main.png", "avatar.png", tol=35)
process("leafbar_main.png", "leafbar.png", tol=40)
build_pills()
process("levelbar_without_progress.jpeg", "levelbar.png", tol=60)
process("levelbar_with_somethings_progress.jpeg", "levelbar_fill.png", tol=60)
process("notif_for_buttons_left_or_other.png", "notif.png", tol=35)

left = remove_bg(load("buttons_left.png"), tol=35)
names = ["btn_tasks.png", "btn_mail.png", "btn_achievements.png", "btn_rating.png"]
for rgba, nm in zip(split_rows(left, 4), names):
    save(rgba, nm)

settings = load("main_buttons_setting.png")
sw = settings.shape[1]
save(remove_bg(settings[:, :sw // 2], tol=35), "btn_settings.png")
save(remove_bg(settings[:, sw // 2:], tol=35), "btn_menu.png")

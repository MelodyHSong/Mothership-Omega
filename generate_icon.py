# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆
# ☆ Author: ☆ MelodyHSong ☆
# ☆ Language: Python
# ☆ File Name: generate_icon.py
# ☆ Description: Synthesizes warm cosmic Ω >_ multi-resolution .ico & .png icons
#                for Møthership Ω (Windows shortcuts, Explorer menu, & WT profile).
# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆

import math
import os
import sys

if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

try:
    from PIL import Image, ImageDraw, ImageFilter
except ImportError:
    print("[!] Pillow is not installed. Please install it with: pip install pillow")
    sys.exit(1)

# Warm Cosmic Minimalist Palette
BG_BADGE = (20, 18, 27, 255)         # #14121B Deep obsidian-plum
BG_INNER = (30, 26, 43, 255)         # #1E1A2B Soft canopy surface
RIM_GOLD = (243, 210, 133, 255)      # #F3D285 Warm celestial gold
RIM_INNER = (68, 59, 92, 255)        # #443B5C Muted plum rim
ACCENT_PEACH = (245, 184, 149, 255)  # #F5B895 Soft apricot (>)
ACCENT_MINT = (152, 226, 198, 255)   # #98E2C6 Pastel mint (_)
ACCENT_LAV = (196, 181, 253, 255)    # #C4B5FD Soft lavender sparkle
GLOW_GOLD = (243, 210, 133, 42)      # Subtle warm aura


def draw_sparkle(draw, cx, cy, r_outer, r_inner, points=4, fill=RIM_GOLD):
    """Draw a soft 4-point celestial sparkle."""
    poly = []
    step = math.pi / points
    start = -math.pi / 2
    for i in range(2 * points):
        r = r_outer if i % 2 == 0 else r_inner
        ang = start + i * step
        poly.append((cx + r * math.cos(ang), cy + r * math.sin(ang)))
    draw.polygon(poly, fill=fill)


def draw_omega(draw, cx, cy, radius, stroke, color):
    """Draw a clean geometric Ω (canopy dome + smooth legs + flat baseline feet)."""
    bbox = [cx - radius, cy - radius, cx + radius, cy + radius]
    # Top horseshoe arc from 138 deg (bottom-left) clockwise through top to 42 deg (bottom-right)
    draw.arc(bbox, start=138, end=42, fill=color, width=stroke)

    ang_l = math.radians(138)
    ang_r = math.radians(42)
    r_mid = radius - stroke / 2.0

    lx = cx + r_mid * math.cos(ang_l)
    ly = cy + r_mid * math.sin(ang_l)
    rx = cx + r_mid * math.cos(ang_r)
    ry = cy + r_mid * math.sin(ang_r)

    foot_y = cy + radius - stroke * 0.45
    foot_len = radius * 0.46
    half_s = stroke / 2.0

    # Smooth joints connecting arc ends down to baseline
    draw.ellipse([lx - half_s, ly - half_s, lx + half_s, ly + half_s], fill=color)
    draw.ellipse([rx - half_s, ry - half_s, rx + half_s, ry + half_s], fill=color)
    draw.line([(lx, ly), (lx, foot_y)], fill=color, width=stroke)
    draw.line([(rx, ry), (rx, foot_y)], fill=color, width=stroke)

    # Clean rounded flat horizontal feet
    draw.rounded_rectangle(
        [lx - foot_len, foot_y - half_s, lx + half_s, foot_y + half_s],
        radius=max(1, int(stroke * 0.25)),
        fill=color,
    )
    draw.rounded_rectangle(
        [rx - half_s, foot_y - half_s, rx + foot_len, foot_y + half_s],
        radius=max(1, int(stroke * 0.25)),
        fill=color,
    )

    return foot_y


def render_icon_frame(target_size):
    """Render icon at 4x supersampling and downsample cleanly with LANCZOS."""
    scale = 4
    w = target_size * scale
    s = w / 256.0

    img = Image.new("RGBA", (w, w), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    # Outer rounded badge
    pad = max(2, int(8 * s))
    badge_radius = max(6, int(52 * s))
    draw.rounded_rectangle(
        [pad, pad, w - pad, w - pad],
        radius=badge_radius,
        fill=BG_BADGE,
        outline=RIM_GOLD,
        width=max(2, int(8 * s)),
    )

    # Inner canopy surface
    inner_pad = max(4, int(24 * s))
    draw.rounded_rectangle(
        [inner_pad, inner_pad, w - inner_pad, w - inner_pad],
        radius=max(4, int(36 * s)),
        fill=BG_INNER,
        outline=RIM_INNER,
        width=max(2, int(3 * s)),
    )

    # Soft feathered ambient glow behind Ω
    glow_layer = Image.new("RGBA", (w, w), (0, 0, 0, 0))
    gdraw = ImageDraw.Draw(glow_layer)
    gx, gy, gr = int(96 * s), int(128 * s), int(56 * s)
    gdraw.ellipse([gx - gr, gy - gr, gx + gr, gy + gr], fill=(243, 210, 133, 62))
    glow_layer = glow_layer.filter(ImageFilter.GaussianBlur(radius=max(2, int(22 * s))))
    img = Image.alpha_composite(img, glow_layer)
    draw = ImageDraw.Draw(img)

    # Compact layout for tiny 16px icons: bold centered Ω only
    if target_size <= 20:
        draw_omega(draw, cx=128 * s, cy=128 * s, radius=62 * s, stroke=max(4, int(20 * s)), color=RIM_GOLD)
    else:
        # Full emblem: Ω >_
        stroke = max(4, int(14 * s))
        omega_cx = 88 * s
        omega_cy = 128 * s
        omega_r = 46 * s
        foot_y = draw_omega(draw, cx=omega_cx, cy=omega_cy, radius=omega_r, stroke=stroke, color=RIM_GOLD)

        # Chevron ">" (warm peach with soft rounded tips)
        ch_x0 = 154 * s
        ch_x1 = 182 * s
        ch_mid_y = 132 * s
        ch_half_h = 26 * s
        ch_stroke = max(3, int(12 * s))
        ch_r = ch_stroke / 2.0
        pts = [(ch_x0, ch_mid_y - ch_half_h), (ch_x1, ch_mid_y), (ch_x0, ch_mid_y + ch_half_h)]
        draw.line(pts, fill=ACCENT_PEACH, width=ch_stroke, joint="curve")
        for px, py in pts:
            draw.ellipse([px - ch_r, py - ch_r, px + ch_r, py + ch_r], fill=ACCENT_PEACH)

        # Baseline underscore "_" (pastel mint, pill-rounded, aligned with Ω feet)
        u_x0 = 186 * s
        u_x1 = 216 * s
        draw.rounded_rectangle(
            [u_x0, foot_y - ch_r, u_x1, foot_y + ch_r],
            radius=max(1, int(ch_r * 0.65)),
            fill=ACCENT_MINT,
        )

        # Cozy celestial sparkle in upper-right corner
        if target_size >= 48:
            draw_sparkle(draw, cx=198 * s, cy=66 * s, r_outer=16 * s, r_inner=5.5 * s, points=4, fill=RIM_GOLD)
            draw_sparkle(draw, cx=172 * s, cy=54 * s, r_outer=7.5 * s, r_inner=2.5 * s, points=4, fill=ACCENT_LAV)

    return img.resize((target_size, target_size), Image.Resampling.LANCZOS)


def create_mothership_icons(assets_dir):
    os.makedirs(assets_dir, exist_ok=True)
    ico_path = os.path.join(assets_dir, "app_icon.ico")
    png_path = os.path.join(assets_dir, "app_icon.png")

    sizes = [256, 48, 32, 16]
    frames = [render_icon_frame(sz) for sz in sizes]

    # Save crisp 256x256 PNG for Windows Terminal profile icon
    frames[0].save(png_path, format="PNG")

    # Save multi-resolution ICO for Windows shortcuts & Explorer context menu
    frames[0].save(
        ico_path,
        format="ICO",
        sizes=[(im.width, im.height) for im in frames],
        append_images=frames[1:],
    )

    print(f"[✓] Generated PNG icon: {png_path}")
    print(f"[✓] Generated ICO icon: {ico_path}")


def main():
    base_dir = os.path.dirname(os.path.abspath(__file__))
    create_mothership_icons(os.path.join(base_dir, "assets"))


if __name__ == "__main__":
    main()

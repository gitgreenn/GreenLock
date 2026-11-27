import math
from PIL import Image, ImageDraw, ImageFilter

def draw_app_icon(size=512):
    """Draws the Emerald Cyber Shield with a glowing padlock."""
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    cx, cy = size / 2, size / 2
    pad = size * 0.08
    top = pad
    bottom = size - pad
    left = pad
    right = size - pad

    # 1. Outer Shield Points
    # Top curved line, side drops, curving down to a pointed bottom
    shield_pts = [
        (cx, top),
        (right, top + size * 0.08),
        (right, top + size * 0.48),
        (cx, bottom),
        (left, top + size * 0.48),
        (left, top + size * 0.08)
    ]

    # Draw Outer Glow (Emerald green blur)
    glow_img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    glow_draw = ImageDraw.Draw(glow_img)
    glow_draw.polygon(shield_pts, fill=(16, 185, 129, 90))
    glow_img = glow_img.filter(ImageFilter.GaussianBlur(size * 0.04))
    img.alpha_composite(glow_img)

    # 2. Main Shield Body (Dark Obsidian Gradient)
    draw.polygon(shield_pts, fill=(24, 28, 26, 255), outline=(16, 185, 129, 255), width=max(2, int(size * 0.025)))

    # Inner subtle rim
    inner_pad = size * 0.04
    inner_pts = [
        (cx, top + inner_pad),
        (right - inner_pad, top + size * 0.08 + inner_pad * 0.8),
        (right - inner_pad, top + size * 0.46),
        (cx, bottom - inner_pad * 1.4),
        (left + inner_pad, top + size * 0.46),
        (left + inner_pad, top + size * 0.08 + inner_pad * 0.8)
    ]
    draw.polygon(inner_pts, outline=(34, 197, 94, 90), width=max(1, int(size * 0.01)))

    # 3. Draw Centered Padlock
    # Shackle (curved arch)
    shackle_w = size * 0.28
    shackle_h = size * 0.28
    shackle_top = cy - size * 0.24
    shackle_left = cx - shackle_w / 2
    shackle_right = cx + shackle_w / 2
    shackle_stroke = int(size * 0.055)

    # Shackle arc
    draw.arc(
        [shackle_left, shackle_top, shackle_right, shackle_top + shackle_h],
        start=180, end=0,
        fill=(0, 230, 118, 255),
        width=shackle_stroke
    )
    # Shackle vertical legs
    draw.rectangle(
        [shackle_left, shackle_top + shackle_h / 2, shackle_left + shackle_stroke, cy - size * 0.05],
        fill=(0, 230, 118, 255)
    )
    draw.rectangle(
        [shackle_right - shackle_stroke, shackle_top + shackle_h / 2, shackle_right, cy - size * 0.05],
        fill=(0, 230, 118, 255)
    )

    # Padlock Body (Rounded Rectangle)
    body_w = size * 0.40
    body_h = size * 0.30
    body_left = cx - body_w / 2
    body_top = cy - size * 0.08
    body_right = cx + body_w / 2
    body_bottom = body_top + body_h
    body_radius = int(size * 0.05)

    draw.rounded_rectangle(
        [body_left, body_top, body_right, body_bottom],
        radius=body_radius,
        fill=(16, 185, 129, 255),
        outline=(0, 255, 140, 255),
        width=max(2, int(size * 0.015))
    )

    # Keyhole (Circle + Trapezoid/Rectangle)
    kh_center_y = body_top + body_h * 0.42
    kh_r = size * 0.035
    draw.ellipse(
        [cx - kh_r, kh_center_y - kh_r, cx + kh_r, kh_center_y + kh_r],
        fill=(15, 23, 42, 255)
    )
    kh_rect_w = size * 0.025
    kh_rect_h = size * 0.06
    draw.rectangle(
        [cx - kh_rect_w / 2, kh_center_y, cx + kh_rect_w / 2, kh_center_y + kh_rect_h],
        fill=(15, 23, 42, 255)
    )

    return img

def draw_file_icon(size=512):
    """Draws a Dark Document sheet with Folded Corner and Emerald Padlock Badge."""
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    cx, cy = size / 2, size / 2
    pad_x = size * 0.18
    pad_y = size * 0.10
    doc_left = pad_x
    doc_right = size - pad_x
    doc_top = pad_y
    doc_bottom = size - pad_y
    fold_size = size * 0.20

    # 1. Document Page Points (with folded top-right corner)
    doc_pts = [
        (doc_left, doc_top),
        (doc_right - fold_size, doc_top),
        (doc_right, doc_top + fold_size),
        (doc_right, doc_bottom),
        (doc_left, doc_bottom)
    ]

    # Document subtle shadow
    shadow_img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    shadow_draw = ImageDraw.Draw(shadow_img)
    shadow_draw.polygon(doc_pts, fill=(0, 0, 0, 120))
    shadow_img = shadow_img.filter(ImageFilter.GaussianBlur(size * 0.03))
    img.alpha_composite(shadow_img)

    # 2. Document Body
    draw.polygon(doc_pts, fill=(28, 32, 30, 255), outline=(16, 185, 129, 180), width=max(2, int(size * 0.02)))

    # Folded Corner Triangle
    fold_pts = [
        (doc_right - fold_size, doc_top),
        (doc_right - fold_size, doc_top + fold_size),
        (doc_right, doc_top + fold_size)
    ]
    draw.polygon(fold_pts, fill=(40, 48, 44, 255), outline=(16, 185, 129, 220), width=max(2, int(size * 0.015)))

    # Decorative Document text lines
    line_x1 = doc_left + size * 0.08
    line_x2 = doc_right - size * 0.08
    line_h = max(2, int(size * 0.015))
    line_y_start = doc_top + size * 0.24
    line_spacing = size * 0.055

    for i in range(3):
        y = line_y_start + i * line_spacing
        w = line_x2 - (size * 0.12 if i == 2 else 0)
        draw.rounded_rectangle([line_x1, y, w, y + line_h], radius=line_h // 2, fill=(60, 75, 68, 160))

    # 3. Center Emerald Padlock Badge
    badge_cy = cy + size * 0.12
    badge_r = size * 0.17
    # Badge circular glow / border
    draw.ellipse(
        [cx - badge_r, badge_cy - badge_r, cx + badge_r, badge_cy + badge_r],
        fill=(18, 24, 20, 255),
        outline=(16, 185, 129, 255),
        width=max(2, int(size * 0.025))
    )

    # Padlock on Badge
    shackle_w = size * 0.14
    shackle_h = size * 0.14
    shackle_top = badge_cy - size * 0.12
    shackle_stroke = max(2, int(size * 0.03))

    draw.arc(
        [cx - shackle_w / 2, shackle_top, cx + shackle_w / 2, shackle_top + shackle_h],
        start=180, end=0,
        fill=(0, 230, 118, 255),
        width=shackle_stroke
    )

    body_w = size * 0.20
    body_h = size * 0.15
    body_left = cx - body_w / 2
    body_top = badge_cy - size * 0.04
    draw.rounded_rectangle(
        [body_left, body_top, body_left + body_w, body_top + body_h],
        radius=int(size * 0.025),
        fill=(16, 185, 129, 255),
        outline=(0, 255, 140, 255),
        width=max(1, int(size * 0.01))
    )

    # Small Keyhole
    kh_r = size * 0.018
    kh_y = body_top + body_h * 0.45
    draw.ellipse([cx - kh_r, kh_y - kh_r, cx + kh_r, kh_y + kh_r], fill=(15, 23, 42, 255))
    draw.rectangle([cx - kh_r * 0.6, kh_y, cx + kh_r * 0.6, kh_y + kh_r * 1.6], fill=(15, 23, 42, 255))

    return img

def save_ico(high_res_img, out_path):
    sizes = [(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)]
    # Save as ICO with all standard Windows resolutions
    high_res_img.save(out_path, format="ICO", sizes=sizes)
    print(f"Saved: {out_path} with {len(sizes)} resolutions.")

if __name__ == "__main__":
    app_img = draw_app_icon(512)
    save_ico(app_img, r"c:\Users\SABUJ\Downloads\Greenlock\GL\app.ico")
    app_img.save(r"c:\Users\SABUJ\Downloads\Greenlock\GL\app.png", format="PNG")

    file_img = draw_file_icon(512)
    save_ico(file_img, r"c:\Users\SABUJ\Downloads\Greenlock\GL\file.ico")
    file_img.save(r"c:\Users\SABUJ\Downloads\Greenlock\GL\file.png", format="PNG")

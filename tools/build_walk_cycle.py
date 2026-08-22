from __future__ import annotations

import argparse
from collections import deque
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter


def clean_components(image: Image.Image) -> Image.Image:
    """Remove sheet fragments touching the canvas and tiny isolated alpha specks."""
    image = image.convert("RGBA")
    alpha = image.getchannel("A")
    width, height = image.size
    pixels = alpha.load()
    # The original crop contains independent shoe fragments from the row above.
    # They touch the canvas edge and are removed below without cutting the pet's
    # own blue head loop, which starts only a few pixels lower.
    for y in range(min(10, height)):
        for x in range(width):
            pixels[x, y] = 0
    visited = bytearray(width * height)
    keep = bytearray(width * height)

    for y in range(height):
        for x in range(width):
            start = y * width + x
            if visited[start] or pixels[x, y] <= 12:
                continue
            queue = deque([(x, y)])
            visited[start] = 1
            component: list[tuple[int, int]] = []
            touches_edge = False
            while queue:
                cx, cy = queue.popleft()
                component.append((cx, cy))
                touches_edge |= cx == 0 or cy == 0 or cx == width - 1 or cy == height - 1
                for nx, ny in ((cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1)):
                    if 0 <= nx < width and 0 <= ny < height:
                        offset = ny * width + nx
                        if not visited[offset] and pixels[nx, ny] > 12:
                            visited[offset] = 1
                            queue.append((nx, ny))
            if not touches_edge and len(component) >= 18:
                for cx, cy in component:
                    keep[cy * width + cx] = 1

    cleaned_alpha = Image.new("L", image.size)
    cleaned_pixels = cleaned_alpha.load()
    for y in range(height):
        for x in range(width):
            if keep[y * width + x]:
                cleaned_pixels[x, y] = pixels[x, y]
    image.putalpha(cleaned_alpha)
    return image


def align_to(reference: Image.Image, candidate: Image.Image) -> Image.Image:
    reference_box = reference.getchannel("A").getbbox()
    candidate_box = candidate.getchannel("A").getbbox()
    if not reference_box or not candidate_box:
        return candidate
    reference_center = (reference_box[0] + reference_box[2]) / 2
    candidate_center = (candidate_box[0] + candidate_box[2]) / 2
    dx = round(reference_center - candidate_center)
    dy = reference_box[3] - candidate_box[3]
    aligned = Image.new("RGBA", candidate.size)
    aligned.alpha_composite(candidate, (dx, dy))
    return aligned


def replace_lower_body(reference: Image.Image, opposite_pose: Image.Image) -> Image.Image:
    """Keep the face/hair stable while borrowing the genuinely opposite leg contact."""
    mask = Image.new("L", reference.size)
    draw = ImageDraw.Draw(mask)
    draw.rounded_rectangle((126, 311, 254, 370), radius=12, fill=255)
    mask = mask.filter(ImageFilter.GaussianBlur(1))
    return Image.composite(opposite_pose, reference, mask)


def restore_head_loop(image: Image.Image, clean_reference: Image.Image) -> Image.Image:
    """Restore the pet's own ornament after removing the overlapping upper-row feet."""
    mask = Image.new("L", image.size)
    draw = ImageDraw.Draw(mask)
    draw.rounded_rectangle((130, 0, 232, 58), radius=16, fill=255)
    mask = mask.filter(ImageFilter.GaussianBlur(1))
    return Image.composite(clean_reference.convert("RGBA"), image, mask)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--frames", type=Path, required=True)
    parser.add_argument("--sources", type=Path, required=True)
    args = parser.parse_args()
    args.frames.mkdir(parents=True, exist_ok=True)
    args.sources.mkdir(parents=True, exist_ok=True)
    head_loop_reference = Image.open(args.frames / "idle-neutral.png").convert("RGBA")

    contact_a = clean_components(Image.open(args.frames / "walk-left.png"))
    passing_source = clean_components(Image.open(args.frames / "walk-pass.png"))
    passing_source = align_to(contact_a, passing_source)
    passing = clean_components(replace_lower_body(contact_a, passing_source))
    contact_a.save(args.sources / "contact-a-clean.png")
    passing.save(args.sources / "passing-clean.png")

    # Use only clean key drawings. Repeated drawings control timing without
    # cross-fading the skirt, legs or shoes into a blurry double exposure.
    cycle = [
        contact_a,
        passing,
        passing,
        contact_a,
        contact_a,
        passing,
        passing,
        contact_a,
    ]
    for index, frame in enumerate(cycle):
        restored = restore_head_loop(clean_components(frame), head_loop_reference)
        restored.save(args.sources / f"walk-{index:02d}-source.png")


if __name__ == "__main__":
    main()

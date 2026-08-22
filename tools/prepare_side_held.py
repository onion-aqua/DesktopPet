"""Extract and register an ImageGen held-side sprite without stretching it."""

from __future__ import annotations

import argparse
from collections import deque
from pathlib import Path

from PIL import Image


def is_background(pixel: tuple[int, int, int, int]) -> bool:
    red, green, blue, _ = pixel
    return min(red, green, blue) >= 225 and max(red, green, blue) - min(red, green, blue) <= 20


def remove_connected_background(image: Image.Image, extra_seeds: list[tuple[int, int]]) -> Image.Image:
    image = image.convert("RGBA")
    width, height = image.size
    pixels = image.load()
    visited = bytearray(width * height)
    queue: deque[tuple[int, int]] = deque()

    for x in range(width):
        queue.extend(((x, 0), (x, height - 1)))
    for y in range(height):
        queue.extend(((0, y), (width - 1, y)))
    queue.extend(extra_seeds)

    while queue:
        x, y = queue.popleft()
        if not (0 <= x < width and 0 <= y < height):
            continue
        offset = y * width + x
        if visited[offset] or not is_background(pixels[x, y]):
            continue
        visited[offset] = 1
        red, green, blue, _ = pixels[x, y]
        pixels[x, y] = (red, green, blue, 0)
        queue.extend(((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)))
    return image


def register(image: Image.Image, width: int, height: int, margin: int) -> Image.Image:
    bounds = image.getchannel("A").getbbox()
    if bounds is None:
        raise ValueError("No foreground remained after background extraction")
    cropped = image.crop(bounds)
    scale = min((width - margin * 2) / cropped.width, (height - margin * 2) / cropped.height)
    resized = cropped.resize((round(cropped.width * scale), round(cropped.height * scale)), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    x = (width - resized.width) // 2
    canvas.alpha_composite(resized, (x, margin))
    return canvas


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    parser.add_argument("--width", type=int, default=338)
    parser.add_argument("--height", type=int, default=445)
    parser.add_argument("--margin", type=int, default=7)
    parser.add_argument("--hole-seed", action="append", default=[])
    args = parser.parse_args()
    seeds = [tuple(map(int, value.split(",", 1))) for value in args.hole_seed]
    result = register(remove_connected_background(Image.open(args.source), seeds), args.width, args.height, args.margin)
    args.destination.parent.mkdir(parents=True, exist_ok=True)
    result.save(args.destination)
    print(f"Saved {args.destination} ({result.size[0]}x{result.size[1]}, alpha={result.getchannel('A').getextrema()})")


if __name__ == "__main__":
    main()

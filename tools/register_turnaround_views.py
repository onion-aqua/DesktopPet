"""Pad cropped turnaround views onto the rig canvas without stretching them."""

from __future__ import annotations

import argparse
from pathlib import Path

from PIL import Image


def register(source: Path, destination: Path, width: int, height: int) -> None:
    image = Image.open(source).convert("RGBA")
    if image.height != height:
        ratio = height / image.height
        image = image.resize((round(image.width * ratio), height), Image.Resampling.LANCZOS)
    if image.width > width:
        ratio = width / image.width
        image = image.resize((width, round(image.height * ratio)), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    canvas.alpha_composite(image, ((width - image.width) // 2, height - image.height))
    canvas.save(destination)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("source_dir", type=Path)
    parser.add_argument("--width", type=int, default=338)
    parser.add_argument("--height", type=int, default=445)
    args = parser.parse_args()
    register(args.source_dir / "side.png", args.source_dir / "side-registered.png", args.width, args.height)
    register(args.source_dir / "back.png", args.source_dir / "back-registered.png", args.width, args.height)
    print("Registered side and back views without horizontal stretching")


if __name__ == "__main__":
    main()

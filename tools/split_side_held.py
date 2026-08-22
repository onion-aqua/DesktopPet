"""Split the authored held-side sprite into rigid base and dangling leg parts."""

from __future__ import annotations

import argparse
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw


FAR_LEG = [(91, 329), (136, 329), (153, 354), (147, 376), (157, 393), (158, 440), (124, 444), (108, 413), (119, 386), (99, 365)]
NEAR_LEG = [(131, 329), (171, 329), (176, 359), (168, 379), (191, 391), (194, 432), (163, 444), (146, 413), (154, 389), (138, 367)]


def masked_part(source: Image.Image, mask: Image.Image) -> Image.Image:
    part = source.copy()
    part.putalpha(ImageChops.multiply(source.getchannel("A"), mask))
    return part


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    source = Image.open(args.source).convert("RGBA")
    far_mask = Image.new("L", source.size)
    near_mask = Image.new("L", source.size)
    ImageDraw.Draw(far_mask).polygon(FAR_LEG, fill=255)
    ImageDraw.Draw(near_mask).polygon(NEAR_LEG, fill=255)
    # The near leg owns the crossing pixels, so the two moving pieces never
    # double-render when their angles diverge.
    far_mask = ImageChops.subtract(far_mask, near_mask)
    union = ImageChops.lighter(far_mask, near_mask)
    base = source.copy()
    base.putalpha(ImageChops.multiply(source.getchannel("A"), ImageChops.invert(union)))
    args.destination.mkdir(parents=True, exist_ok=True)
    base.save(args.destination / "base.png")
    masked_part(source, far_mask).save(args.destination / "leg-far.png")
    masked_part(source, near_mask).save(args.destination / "leg-near.png")
    reconstruction = Image.alpha_composite(Image.alpha_composite(masked_part(source, far_mask), masked_part(source, near_mask)), base)
    difference = ImageChops.difference(source, reconstruction).getbbox()
    if difference is not None:
        raise ValueError(f"Side-held split did not reconstruct exactly: {difference}")
    print(f"Saved side-held rigid parts to {args.destination}")


if __name__ == "__main__":
    main()

"""Split costume, whale ears and side tail into spring-driven rigid parts."""

from __future__ import annotations

import argparse
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw

from build_jointed_walk_legs import restore_source_canvas


def masked(source: Image.Image, shape: Image.Image) -> Image.Image:
    result = source.copy()
    result.putalpha(ImageChops.multiply(source.getchannel("A"), shape))
    return result


def build_front(topwear_path: Path, output: Path) -> None:
    source = Image.open(topwear_path).convert("RGBA")
    left_ear = Image.new("L", source.size)
    right_ear = Image.new("L", source.size)
    skirt = Image.new("L", source.size)
    ImageDraw.Draw(left_ear).polygon([(0, 122), (91, 122), (91, 202), (0, 202)], fill=255)
    ImageDraw.Draw(right_ear).polygon([(247, 122), (338, 122), (338, 202), (247, 202)], fill=255)
    ImageDraw.Draw(skirt).rectangle((0, 282, 338, 445), fill=255)
    moving = ImageChops.lighter(ImageChops.lighter(left_ear, right_ear), skirt)
    base = source.copy()
    base.putalpha(ImageChops.multiply(source.getchannel("A"), ImageChops.invert(moving)))
    output.mkdir(parents=True, exist_ok=True)
    base.save(output / "costume-base.png")
    masked(source, left_ear).save(output / "whale-ear-left.png")
    masked(source, right_ear).save(output / "whale-ear-right.png")
    masked(source, skirt).save(output / "skirt-front.png")
    reconstruction = Image.alpha_composite(Image.alpha_composite(Image.alpha_composite(base, masked(source, left_ear)), masked(source, right_ear)), masked(source, skirt))
    if ImageChops.difference(source, reconstruction).getbbox() is not None:
        raise ValueError("Front secondary split did not reconstruct exactly")


def build_side(side_base_path: Path, topwear_path: Path, tail_path: Path, output: Path) -> None:
    source = Image.open(side_base_path).convert("RGBA")
    topwear = restore_source_canvas(Image.open(topwear_path).convert("RGBA"))
    tail = restore_source_canvas(Image.open(tail_path).convert("RGBA"))
    skirt_shape = Image.new("L", topwear.size)
    ImageDraw.Draw(skirt_shape).rectangle((0, 279, 338, 445), fill=255)
    skirt_mask = ImageChops.multiply(topwear.getchannel("A"), skirt_shape)
    tail_mask = tail.getchannel("A")
    side_tail = masked(source, tail_mask)
    without_tail = source.copy()
    without_tail.putalpha(ImageChops.multiply(source.getchannel("A"), ImageChops.invert(tail_mask)))
    side_skirt = masked(without_tail, skirt_mask)
    base = without_tail.copy()
    base.putalpha(ImageChops.multiply(without_tail.getchannel("A"), ImageChops.invert(skirt_mask)))
    base.save(output / "side-character-base.png")
    side_skirt.save(output / "side-skirt.png")
    side_tail.save(output / "side-tail.png")


def build_back(back_base_path: Path, topwear_path: Path, tail_path: Path, output: Path) -> None:
    source = Image.open(back_base_path).convert("RGBA")
    topwear = restore_source_canvas(Image.open(topwear_path).convert("RGBA"))
    tail = restore_source_canvas(Image.open(tail_path).convert("RGBA"))
    skirt_shape = Image.new("L", topwear.size)
    ImageDraw.Draw(skirt_shape).rectangle((0, 277, 338, 445), fill=255)
    tail_mask = tail.getchannel("A")
    skirt_mask = ImageChops.multiply(topwear.getchannel("A"), skirt_shape)
    back_tail = masked(source, tail_mask)
    without_tail = source.copy()
    without_tail.putalpha(ImageChops.multiply(source.getchannel("A"), ImageChops.invert(tail_mask)))
    back_skirt = masked(without_tail, skirt_mask)
    base = without_tail.copy()
    base.putalpha(ImageChops.multiply(without_tail.getchannel("A"), ImageChops.invert(skirt_mask)))
    base.save(output / "back-character-base.png")
    back_skirt.save(output / "back-skirt.png")
    back_tail.save(output / "back-tail.png")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--front-topwear", type=Path, required=True)
    parser.add_argument("--side-base", type=Path, required=True)
    parser.add_argument("--side-topwear", type=Path, required=True)
    parser.add_argument("--side-tail", type=Path, required=True)
    parser.add_argument("--back-base", type=Path, required=True)
    parser.add_argument("--back-topwear", type=Path, required=True)
    parser.add_argument("--back-tail", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    build_front(args.front_topwear, args.output)
    build_side(args.side_base, args.side_topwear, args.side_tail, args.output)
    build_back(args.back_base, args.back_topwear, args.back_tail, args.output)
    print(f"Saved secondary physics parts to {args.output}")


if __name__ == "__main__":
    main()

"""Build seam-safe side/back walk layers from the existing semantic cutouts.

The semantic masks intentionally remain as authoring sources. Runtime layers split
each moving part into a fixed attachment/waist layer and a distal moving layer,
with a small overlap so rotations cannot reveal the transparent desktop.
"""

from __future__ import annotations

import argparse
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter


def masked(source: Image.Image, mask: Image.Image) -> Image.Image:
    result = source.copy()
    result.putalpha(ImageChops.multiply(source.getchannel("A"), mask))
    return clean_matte(result)


def clean_matte(image: Image.Image) -> Image.Image:
    """Remove weak white-matte pixels without eroding the painted outline."""
    image = image.convert("RGBA")
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            red, green, blue, alpha = pixels[x, y]
            if alpha < 10:
                pixels[x, y] = (0, 0, 0, 0)
                continue
            if alpha < 250:
                amount = alpha / 255.0
                red = round(max(0, min(255, (red - 255 * (1 - amount)) / amount)))
                green = round(max(0, min(255, (green - 255 * (1 - amount)) / amount)))
                blue = round(max(0, min(255, (blue - 255 * (1 - amount)) / amount)))
                pixels[x, y] = (red, green, blue, alpha)
    return image


def side_tail_masks(size: tuple[int, int]) -> tuple[Image.Image, Image.Image]:
    root = Image.new("L", size, 0)
    tip = Image.new("L", size, 0)
    ImageDraw.Draw(root).rectangle((0, 0, 238, size[1]), fill=255)
    ImageDraw.Draw(tip).rectangle((204, 0, size[0], size[1]), fill=255)
    return root, tip


def back_tail_masks(size: tuple[int, int]) -> tuple[Image.Image, Image.Image]:
    root = Image.new("L", size, 255)
    tip = Image.new("L", size, 0)
    tip_polygon = [(258, 282), (276, 257), (337, 250), (337, 340), (292, 344), (266, 330)]
    ImageDraw.Draw(tip).polygon(tip_polygon, fill=255)
    # Keep a 14 px attachment overlap, but remove the distal fluke from the root.
    ImageDraw.Draw(root).polygon([(291, 267), (304, 250), (337, 250), (337, 340), (306, 344), (294, 330)], fill=0)
    return root, tip


def side_skirt_masks(size: tuple[int, int]) -> tuple[Image.Image, Image.Image]:
    anchor = Image.new("L", size, 255)
    flap = Image.new("L", size, 0)
    ImageDraw.Draw(flap).rectangle((0, 303, size[0], size[1]), fill=255)
    ImageDraw.Draw(anchor).rectangle((0, 321, size[0], size[1]), fill=0)
    # Hand, sleeve and rear ribbon belong to the fixed upper costume layer.
    protected = [(122, 296, 176, 350), (178, 272, 220, 340)]
    for bounds in protected:
        ImageDraw.Draw(flap).rounded_rectangle(bounds, radius=9, fill=0)
        ImageDraw.Draw(anchor).rounded_rectangle(bounds, radius=9, fill=255)
    return anchor, flap


def back_skirt_masks(size: tuple[int, int]) -> tuple[Image.Image, Image.Image]:
    anchor = Image.new("L", size, 255)
    flap = Image.new("L", size, 0)
    ImageDraw.Draw(flap).rectangle((0, 299, size[0], size[1]), fill=255)
    ImageDraw.Draw(anchor).rectangle((0, 317, size[0], size[1]), fill=0)
    # Keep both hands/sleeves and the tail-side overlap out of the moving hem.
    protected = [(0, 280, 78, 348), (218, 278, 290, 354)]
    for bounds in protected:
        ImageDraw.Draw(flap).rounded_rectangle(bounds, radius=10, fill=0)
        ImageDraw.Draw(anchor).rounded_rectangle(bounds, radius=10, fill=255)
    return anchor, flap


def split(source_path: Path, output: Path, prefix: str, masks: tuple[Image.Image, Image.Image], suffixes: tuple[str, str]) -> None:
    source = Image.open(source_path).convert("RGBA")
    for mask, suffix in zip(masks, suffixes):
        masked(source, mask).save(output / f"{prefix}-{suffix}.png")


def clean_base(base_path: Path, moving_paths: tuple[Path, ...], destination: Path) -> None:
    """Remove antialiased ghosts left by the original semantic subtraction."""
    base = Image.open(base_path).convert("RGBA")
    removal = Image.new("L", base.size, 0)
    for path in moving_paths:
        alpha = Image.open(path).convert("RGBA").getchannel("A")
        solid = alpha.point(lambda value: 255 if value >= 10 else 0).filter(ImageFilter.MaxFilter(5))
        removal = ImageChops.lighter(removal, solid)
    base.putalpha(ImageChops.multiply(base.getchannel("A"), ImageChops.invert(removal)))
    clean_matte(base).save(destination)


def build_seam_underlay(source_path: Path, part_paths: tuple[Path, ...], destination: Path, top: int, bottom: int) -> None:
    """Restore only pixels absent from the neutral reconstruction plus a seam overlap."""
    source = Image.open(source_path).convert("RGBA")
    composite = Image.new("RGBA", source.size, (0, 0, 0, 0))
    for path in part_paths:
        composite = Image.alpha_composite(composite, Image.open(path).convert("RGBA"))
    missing = ImageChops.subtract(source.getchannel("A"), composite.getchannel("A"))
    seam = missing.point(lambda value: 255 if value >= 10 else 0).filter(ImageFilter.MaxFilter(25))
    vertical_band = Image.new("L", source.size, 0)
    ImageDraw.Draw(vertical_band).rectangle((0, top, source.width, bottom), fill=255)
    seam = ImageChops.multiply(seam, vertical_band)
    masked(source, seam).save(destination)


def build_registered_cover(source_path: Path, destination: Path, bounds: tuple[int, int, int, int]) -> None:
    """Paint a registered body-interior strip above moving layers to hide sampler seams."""
    source = Image.open(source_path).convert("RGBA")
    cover = Image.new("L", source.size, 0)
    ImageDraw.Draw(cover).rectangle(bounds, fill=255)
    masked(source, cover).save(destination)


def split_ear(base_path: Path, destination_base: Path, parts: tuple[tuple[Path, list[tuple[int, int]], list[tuple[int, int]]], ...]) -> None:
    """Detach ear tips while retaining an overlapping attachment patch in the base."""
    base = Image.open(base_path).convert("RGBA")
    removal = Image.new("L", base.size, 0)
    for destination, full_polygon, moving_core_polygon in parts:
        full_mask = Image.new("L", base.size, 0)
        core_mask = Image.new("L", base.size, 0)
        ImageDraw.Draw(full_mask).polygon(full_polygon, fill=255)
        ImageDraw.Draw(core_mask).polygon(moving_core_polygon, fill=255)
        masked(base, full_mask).save(destination)
        removal = ImageChops.lighter(removal, core_mask)
    base.putalpha(ImageChops.multiply(base.getchannel("A"), ImageChops.invert(removal)))
    clean_matte(base).save(destination_base)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--physics-directory", type=Path, required=True)
    args = parser.parse_args()
    directory = args.physics_directory
    size = Image.open(directory / "side-tail.png").size
    split(directory / "side-tail.png", directory, "side-tail", side_tail_masks(size), ("root", "tip"))
    split(directory / "side-skirt.png", directory, "side-skirt", side_skirt_masks(size), ("anchor", "flap"))
    split(directory / "back-tail.png", directory, "back-tail", back_tail_masks(size), ("root", "tip"))
    split(directory / "back-skirt.png", directory, "back-skirt", back_skirt_masks(size), ("anchor", "flap"))
    clean_base(
        directory / "side-character-base-soft.png",
        (directory / "side-tail.png", directory / "side-skirt.png"),
        directory / "side-character-base-layered.png",
    )
    clean_base(
        directory / "back-character-base.png",
        (directory / "back-tail.png", directory / "back-skirt.png"),
        directory / "back-character-base-layered.png",
    )
    split_ear(
        directory / "side-character-base-layered.png",
        directory / "side-character-base-eared.png",
        ((
            directory / "side-ear.png",
            [(174, 151), (194, 149), (242, 170), (232, 184), (198, 190), (171, 176)],
            [(181, 154), (196, 153), (242, 170), (232, 181), (200, 187), (180, 175)],
        ),),
    )
    split_ear(
        directory / "back-character-base-layered.png",
        directory / "back-character-base-eared.png",
        (
            (
                directory / "back-ear-left.png",
                [(14, 142), (83, 139), (107, 153), (99, 181), (72, 192), (33, 184), (14, 174)],
                [(14, 142), (88, 142), (99, 153), (94, 181), (72, 192), (33, 184), (14, 174)],
            ),
            (
                directory / "back-ear-right.png",
                [(231, 153), (254, 139), (323, 142), (323, 174), (304, 184), (266, 192), (239, 181)],
                [(239, 153), (250, 142), (323, 142), (323, 174), (304, 184), (266, 192), (244, 181)],
            ),
        ),
    )
    rig_directory = directory.parent.parent
    walk_legs = directory.parent / "WalkLegs"
    build_seam_underlay(
        rig_directory / "Source" / "side-registered.png",
        (
            walk_legs / "side-leg-far.png",
            walk_legs / "side-leg-near.png",
            directory / "side-tail-root.png",
            directory / "side-tail-tip.png",
            directory / "side-skirt-anchor.png",
            directory / "side-skirt-flap.png",
            directory / "side-character-base-layered.png",
            directory / "side-hair-soft.png",
        ),
        directory / "side-seam-underlay.png",
        238,
        390,
    )
    build_registered_cover(
        rig_directory / "Source" / "side-registered.png",
        directory / "side-junction-cover.png",
        (55, 258, 226, 374),
    )
    build_seam_underlay(
        rig_directory / "Source" / "back-registered.png",
        (
            walk_legs / "front-leg-left.png",
            walk_legs / "front-leg-right.png",
            directory / "back-skirt-anchor.png",
            directory / "back-skirt-flap.png",
            directory / "back-tail-root.png",
            directory / "back-tail-tip.png",
            directory / "back-character-base-layered.png",
        ),
        directory / "back-seam-underlay.png",
        242,
        390,
    )
    print(f"Saved seam-safe walk layers to {directory}")


if __name__ == "__main__":
    main()

"""Build front and side jointed leg assets from See-through shoes plus generated hidden legs."""

from __future__ import annotations

import argparse
from collections import deque
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

from prepare_side_held import remove_connected_background


def restore_source_canvas(image: Image.Image, width: int = 338, height: int = 445) -> Image.Image:
    source_width = image.height * width / height
    left = round((image.width - source_width) / 2)
    image = image.crop((left, 0, round(left + source_width), image.height))
    return image.resize((width, height), Image.Resampling.LANCZOS)


def component_masks(alpha: Image.Image, minimum_area: int = 40) -> list[Image.Image]:
    width, height = alpha.size
    pixels = alpha.load()
    visited = bytearray(width * height)
    components: list[tuple[int, list[tuple[int, int]]]] = []
    for y in range(height):
        for x in range(width):
            offset = y * width + x
            if visited[offset] or pixels[x, y] <= 12:
                continue
            visited[offset] = 1
            queue = deque([(x, y)])
            points: list[tuple[int, int]] = []
            while queue:
                cx, cy = queue.popleft()
                points.append((cx, cy))
                for nx, ny in ((cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1)):
                    if 0 <= nx < width and 0 <= ny < height:
                        index = ny * width + nx
                        if not visited[index] and pixels[nx, ny] > 12:
                            visited[index] = 1
                            queue.append((nx, ny))
            if len(points) >= minimum_area:
                components.append((len(points), points))
    masks: list[Image.Image] = []
    for _, points in sorted(components, reverse=True):
        mask = Image.new("L", alpha.size)
        target = mask.load()
        for x, y in points:
            target[x, y] = pixels[x, y]
        masks.append(mask)
    return masks


def part_from_mask(source: Image.Image, mask: Image.Image) -> Image.Image:
    result = source.copy()
    result.putalpha(mask)
    return result


def generated_skin_parts(path: Path, keep_ratio: float) -> list[Image.Image]:
    source = remove_connected_background(Image.open(path), [])
    masks = component_masks(source.getchannel("A"), minimum_area=500)
    parts: list[Image.Image] = []
    for mask in sorted(masks[:2], key=lambda value: value.getbbox()[0]):
        box = mask.getbbox()
        if box is None:
            continue
        bottom = box[1] + round((box[3] - box[1]) * keep_ratio)
        crop_box = (box[0], box[1], box[2], bottom)
        parts.append(part_from_mask(source, mask).crop(crop_box))
    if len(parts) != 2:
        raise ValueError(f"Expected two generated legs in {path}, found {len(parts)}")
    return parts


def place(canvas: Image.Image, part: Image.Image, center_x: float, top: int, width: int, height: int) -> None:
    resized = part.resize((width, height), Image.Resampling.LANCZOS)
    canvas.alpha_composite(resized, (round(center_x - width / 2), top))


def build_front(generated: Path, see_through_footwear: Path, output: Path) -> None:
    footwear = restore_source_canvas(Image.open(see_through_footwear).convert("RGBA"))
    shoe_masks = component_masks(footwear.getchannel("A"), minimum_area=150)
    shoes = sorted((part_from_mask(footwear, mask) for mask in shoe_masks[:2]), key=lambda image: image.getchannel("A").getbbox()[0])
    skins = generated_skin_parts(generated, .70)
    centers = [128, 177]
    output.mkdir(parents=True, exist_ok=True)
    for index, (skin, shoe, center) in enumerate(zip(skins, shoes, centers)):
        leg = Image.new("RGBA", (338, 445))
        place(leg, skin, center, 326, 25, 62)
        leg.alpha_composite(shoe)
        leg.save(output / ("front-leg-left.png" if index == 0 else "front-leg-right.png"))


def build_side(generated: Path, see_through_footwear: Path, registered_side: Path, output: Path) -> None:
    footwear = restore_source_canvas(Image.open(see_through_footwear).convert("RGBA"))
    shoe_box = footwear.getchannel("A").getbbox()
    if shoe_box is None:
        raise ValueError("See-through did not provide side footwear")
    shoe = footwear.crop(shoe_box)
    skins = generated_skin_parts(generated, .67)
    output.mkdir(parents=True, exist_ok=True)
    specs = (("side-leg-far.png", 123, .90, 0), ("side-leg-near.png", 139, 1.0, 1))
    for name, center, scale, skin_index in specs:
        leg = Image.new("RGBA", (338, 445))
        place(leg, skins[skin_index], center, 323, 24, 65)
        scaled_shoe = shoe.resize((round(shoe.width * scale), round(shoe.height * scale)), Image.Resampling.LANCZOS)
        leg.alpha_composite(scaled_shoe, (round(center - scaled_shoe.width / 2), 381))
        leg.save(output / name)

    base = Image.open(registered_side).convert("RGBA")
    footwear_erase = footwear.getchannel("A").filter(ImageFilter.MaxFilter(15))
    base.putalpha(ImageChops.multiply(base.getchannel("A"), ImageChops.invert(footwear_erase)))
    base.save(output / "side-base.png")


def build_back(registered_back: Path, output: Path) -> None:
    base = Image.open(registered_back).convert("RGBA")
    erase = Image.new("L", base.size)
    draw = ImageDraw.Draw(erase)
    draw.rounded_rectangle((105, 394, 153, 432), radius=8, fill=255)
    draw.rounded_rectangle((154, 394, 202, 432), radius=8, fill=255)
    base.putalpha(ImageChops.multiply(base.getchannel("A"), ImageChops.invert(erase)))
    base.save(output / "back-base.png")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--front-generated", type=Path, required=True)
    parser.add_argument("--side-generated", type=Path, required=True)
    parser.add_argument("--front-footwear", type=Path, required=True)
    parser.add_argument("--side-footwear", type=Path, required=True)
    parser.add_argument("--registered-side", type=Path, required=True)
    parser.add_argument("--registered-back", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    build_front(args.front_generated, args.front_footwear, args.output)
    build_side(args.side_generated, args.side_footwear, args.registered_side, args.output)
    build_back(args.registered_back, args.output)
    print(f"Saved jointed walk legs to {args.output}")


if __name__ == "__main__":
    main()

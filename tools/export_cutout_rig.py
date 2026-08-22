"""Export a See-through PSD into registered PNG parts for the WPF cutout runtime."""

from __future__ import annotations

import argparse
import json
import re
from pathlib import Path

from PIL import Image
from psd_tools import PSDImage


HEAD_PARTS = {
    "back hair", "ears-r", "ears-l", "face", "nose", "mouth",
    "eyebrow-r", "eyebrow-l", "eyewhite-r", "eyewhite-l",
    "irides-r", "irides-l", "eyelash-r", "eyelash-l", "front hair",
}


def safe_name(value: str) -> str:
    return re.sub(r"[^a-z0-9-]+", "-", value.lower()).strip("-")


def layer_canvas(layer, size: tuple[int, int]) -> Image.Image:
    image = Image.new("RGBA", size, (0, 0, 0, 0))
    pixels = layer.topil()
    if pixels is not None:
        image.alpha_composite(pixels.convert("RGBA"), (layer.left, layer.top))
    return image


def restore_source_canvas(image: Image.Image, width: int, height: int) -> Image.Image:
    source_aspect_width = image.height * width / height
    left = round((image.width - source_aspect_width) / 2)
    right = round(left + source_aspect_width)
    cropped = image.crop((left, 0, right, image.height))
    result = cropped.resize((width, height), Image.Resampling.LANCZOS)
    rgba = bytearray(result.tobytes())
    for offset in range(0, len(rgba), 4):
        if rgba[offset + 3] == 0:
            rgba[offset] = rgba[offset + 1] = rgba[offset + 2] = 0
    return Image.frombytes("RGBA", result.size, bytes(rgba))


def half(image: Image.Image, keep_left: bool) -> Image.Image:
    result = image.copy()
    alpha = result.getchannel("A")
    mask = Image.new("L", result.size, 0)
    boundary = result.width // 2
    if keep_left:
        mask.paste(255, (0, 0, boundary, result.height))
    else:
        mask.paste(255, (boundary, 0, result.width, result.height))
    result.putalpha(Image.composite(alpha, Image.new("L", result.size, 0), mask))
    return result


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("psd", type=Path)
    parser.add_argument("rig_json", type=Path)
    parser.add_argument("--width", type=int, default=338)
    parser.add_argument("--height", type=int, default=445)
    args = parser.parse_args()

    rig = json.loads(args.rig_json.read_text(encoding="utf-8"))
    parts_dir = args.rig_json.parent / "Parts"
    parts_dir.mkdir(parents=True, exist_ok=True)
    psd = PSDImage.open(args.psd)
    declarations: list[dict] = []

    for z_index, layer in enumerate(psd):
        if not layer.is_visible() or layer.kind != "pixel":
            continue
        name = safe_name(layer.name)
        image = restore_source_canvas(layer_canvas(layer, psd.size), args.width, args.height)
        if image.getchannel("A").getbbox() is None:
            continue

        if layer.name == "footwear":
            for suffix, keep_left, joint in (("screen-left", True, "foot-left"), ("screen-right", False, "foot-right")):
                split = half(image, keep_left)
                filename = f"footwear-{suffix}.png"
                split.save(parts_dir / filename)
                declarations.append({"name": filename[:-4], "texture": f"Parts/{filename}", "joint": joint, "zIndex": z_index * 10})
            continue

        joint = "root"
        if layer.name == "handwear-r":
            joint = "arm-left"
        elif layer.name == "handwear-l":
            joint = "arm-right"
        elif layer.name == "tail":
            joint = "tail"
        elif layer.name in HEAD_PARTS:
            joint = "head"

        filename = f"{name}.png"
        image.save(parts_dir / filename)
        declaration = {"name": name, "texture": f"Parts/{filename}", "joint": joint, "zIndex": z_index * 10}
        if layer.name in {"handwear-r", "handwear-l"}:
            declaration["activeZIndex"] = 300
        declarations.append(declaration)

    rig["views"]["front"]["parts"] = declarations
    args.rig_json.write_text(json.dumps(rig, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Exported {len(declarations)} registered parts to {parts_dir}")


if __name__ == "__main__":
    main()

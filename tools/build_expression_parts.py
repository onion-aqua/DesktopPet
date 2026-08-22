"""Add deterministic blink and mouth variants to an exported cutout rig."""

from __future__ import annotations

import argparse
import json
from pathlib import Path

from PIL import Image, ImageDraw


def new_canvas(width: int, height: int, scale: int = 4):
    image = Image.new("RGBA", (width * scale, height * scale), (0, 0, 0, 0))
    return image, ImageDraw.Draw(image), scale


def downsample(image: Image.Image, width: int, height: int) -> Image.Image:
    return image.resize((width, height), Image.Resampling.LANCZOS)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("rig_json", type=Path)
    args = parser.parse_args()
    rig = json.loads(args.rig_json.read_text(encoding="utf-8"))
    width, height = int(rig["canvasWidth"]), int(rig["canvasHeight"])
    parts_dir = args.rig_json.parent / "Parts"

    eyes, draw, s = new_canvas(width, height)
    ink = (48, 39, 72, 255)
    for box in ((96, 153, 136, 177), (173, 153, 213, 177)):
        scaled = tuple(value * s for value in box)
        draw.arc(scaled, 18, 162, fill=ink, width=3 * s)
    downsample(eyes, width, height).save(parts_dir / "eyes-blink.png")

    typing, draw, s = new_canvas(width, height)
    draw.ellipse((162 * s, 194 * s, 176 * s, 203 * s), fill=(76, 35, 50, 255))
    draw.ellipse((165 * s, 198 * s, 173 * s, 202 * s), fill=(238, 130, 142, 255))
    downsample(typing, width, height).save(parts_dir / "mouth-typing.png")

    surprised, draw, s = new_canvas(width, height)
    draw.ellipse((163 * s, 191 * s, 175 * s, 207 * s), fill=(65, 33, 48, 255))
    draw.ellipse((166 * s, 195 * s, 172 * s, 202 * s), fill=(225, 117, 133, 255))
    downsample(surprised, width, height).save(parts_dir / "mouth-surprised.png")

    front = rig["views"]["front"]["parts"]
    for part in front:
        if part["name"].startswith(("eyewhite-", "irides-", "eyelash-")):
            part["slot"] = "eyes"
        if part["name"] == "mouth":
            part["slot"] = "mouth"
    front.extend([
        {"name": "eyes-blink", "texture": "Parts/eyes-blink.png", "joint": "head", "zIndex": 400, "slot": "eyes", "expression": "blink"},
        {"name": "mouth-typing", "texture": "Parts/mouth-typing.png", "joint": "head", "zIndex": 401, "slot": "mouth", "expression": "typing"},
        {"name": "mouth-surprised", "texture": "Parts/mouth-surprised.png", "joint": "head", "zIndex": 401, "slot": "mouth", "expression": "surprised"},
    ])
    args.rig_json.write_text(json.dumps(rig, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("Added blink, typing, and surprised expression parts")


if __name__ == "__main__":
    main()

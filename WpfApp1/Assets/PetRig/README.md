# Cutout pet rig

This folder contains an open, runtime-only alternative to Live2D Cubism. The desktop app loads `pet.rig.json` and a set of full-canvas transparent PNG layers. It does not load Cubism, Unity, Python, or any model-generation dependency at runtime.

## Coordinate and layer rules

- Every PNG uses the same canvas size and registration as the source view.
- A part keeps its original pixels. Animation applies only hierarchical rotation, translation, and small whole-part scale around a named joint.
- Hidden regions must be painted before animation. Do not stretch a flattened character to reveal pixels that do not exist.
- Parts are drawn by `zIndex`; lower values are behind higher values.
- A part may set `expression` to `neutral`, `typing`, or `surprised`. Only the active expression variant is shown.

## Recommended front-view layers

1. rear hair and tail
2. body/dress with the regions behind both arms completed
3. left and right feet
4. head/face base
5. eyes and mouth variants
6. left and right arm assemblies
7. front hair and accessories

The See-through project can be used during authoring to produce a semantic PSD. Its Python environment and model weights are intentionally not part of this WPF application. Generated layers should be reviewed, exported as registered transparent PNG files, then declared in `pet.rig.json`.

## Movement and view convention

- Downward and downward-diagonal travel uses the front view.
- Upward and upward-diagonal travel uses the back view.
- Clearly horizontal travel uses the side view and mirrors it to face left or right.
- View selection uses a small hysteresis band, so direction noise does not cause rapid front/side/back flicker.
- Diagonal motion is expressed through body lean, head counter-lean, alternating foot lift, arm counter-swing, tail lag, and rear-hair follow-through instead of stretching the flattened artwork.
- Front, side, and back source views share a registered `338 x 445` canvas, preserving the original proportions when switching views.
- Dragging switches to the authored `side-held` pose. Its fixed rear-neck point, separated dangling legs, downward hair/tail silhouette, mirrored inertia facing, and runtime pendulum motion create the held-from-the-scruff action without warping the standing side view.
- Walking uses full hip-to-shoe rigid leg parts in all movement views: front/back use `foot-left` and `foot-right`; horizontal travel uses the separately layered `side-leg-far` and `side-leg-near` joints.
- See-through supplies the original footwear masks and the side-view base with its static shoe removed. Because its `legwear` output is empty for the skirt-occluded source, ImageGen-authored hidden-leg extensions are combined with the untouched See-through footwear pixels. The source sheets are archived under `WpfApp1/authoring/generated/` and the deterministic builder is `tools/build_jointed_walk_legs.py`.
- Secondary motion is split into independently damped whale-ear, view-specific ear tips, front skirt/tail, rear-hair, and seam-safe side/back costume joints. During walking, all visible ears receive a subtle synchronized vertical bob plus a smaller spring rotation; side/back ear roots retain a painted overlap so the motion cannot open a transparent attachment seam. Side/back walking also keeps the tail root and skirt waistband fixed while overlapping distal tail and hem layers move around their painted attachment points. A body-interior seam underlay restores missing pixels, and the side view adds a registered junction cover between moving costume parts and the fixed torso so bilinear sampling cannot expose a light-background hairline. Window velocity and acceleration are sampled in logical WPF coordinates, then converted to bounded inertia inputs so starts, stops, direction changes, climbing and dragging produce physical follow-through.
- `tools/build_secondary_physics_parts.py` uses See-through only for semantic masks on side/back views; the moving skirt and tail pixels are cut from the registered original artwork so the neutral pose reconstructs without model-redrawn seams.

## Adding a part

```json
{
  "name": "left-arm",
  "texture": "Parts/left-arm.png",
  "joint": "arm-left",
  "zIndex": 40
}
```

Joint pivots are in source-canvas pixels. Keep motion limits conservative; large rotations expose regions that were never painted and should instead use a separately authored part variant.

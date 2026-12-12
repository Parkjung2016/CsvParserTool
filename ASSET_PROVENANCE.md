# Asset Provenance and AI Disclosure

Last reviewed: 2026-07-21

## Theme artwork

`assets/themes/grassland.png` and `assets/themes/ocean.png` were generated from
text prompts using OpenAI image-generation tools. No third-party image file was
intentionally copied or embedded in the prompts or final assets.

## Mascot artwork

The four files under `assets/mascot/` were generated using OpenAI
image-generation tools. The generated images were locally processed to remove
their flat background, crop transparent margins, and produce application-ready
PNG files.

The three `assets/videos/export-loop-mascot-*.mp4` clips reuse those mascot PNGs in
locally animated scenes. The backgrounds, props, and audio were created
procedurally for the clips.

The three `assets/videos/export-loop-mascot-3d-*.mp4` clips feature a 3D
interpretation of the PJDev mascot. The model, joint motion, props, and camera
were created with `scripts/Render-ExportMascot.py` and rendered in Blender. Audio
was synthesized for the clips.

The website mascot WebP images in `docs/` are transparent renders of the same
3D model. The two wave sheets contain frames of the arm and head animation.

## Application icon

`assets/pjdev-icon-source.png`, `assets/pjdev-icon-source-square.png`, and
`Properties/AppIcon.ico` are resized or reformatted derivatives of
`assets/mascot/mascot-hello.png`. They replace earlier icon artwork whose
provenance could not be verified.

## Important note

AI-generated output may not be unique and the copyright status of AI-generated
material can vary by jurisdiction. The project identifies AI-generated assets
transparently and licenses any rights held by the project author under
`ASSET_LICENSE.md`.


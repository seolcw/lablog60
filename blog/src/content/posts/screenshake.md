---
title: Trauma-based screen shake
hook: Stop shaking the camera by a random amount. Keep one number called trauma, square it, and feed it smooth noise.
date: 2026-12-11
episode: 2
field: camera
level: 2
tags: [camera, juice, noise]
draft: true
demo:
  scenario: screenshake
  variants:
    - { id: before, label: "Random" }
    - { id: after, label: "Trauma" }
  initial: after
  poster: /posters/screenshake.png
  manualHint: "Z or J drops a small bomb. Space, X or K drops a big one."
numbers:
  - { label: "Trauma added", value: "0.5 small bomb, 0.9 big bomb (capped at 1)" }
  - { label: "Trauma decay", value: "0.8 per second" }
  - { label: "Shake amount", value: "trauma squared" }
  - { label: "Max camera offset", value: "12 px per axis on a 72 x 128 screen (upper bound)" }
  - { label: "Noise speed", value: "14 units per second" }
  - { label: "Random version", value: "4 px for 18 frames, every time" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/ScreenShake/ScreenShakeScenario.cs
    from: 170
    to: 221
    notes:
      - lines: [187, 196]
        text: "The whole technique. Trauma drains at a constant rate, the shake amount is trauma squared, and each axis reads its own track of smooth noise."
      - lines: [199, 203]
        text: "Perlin noise sampled along time. Neighbouring frames get neighbouring values, so the camera travels along a curve. The two seeds keep x and y from moving in step. Unity's Perlin noise rarely gets near 0 or 1, so the value is stretched and clamped to use more of the -1..1 range."
      - lines: [205, 212]
        text: "The version to avoid. A fresh random offset every frame has no relation to the previous frame, and the size never changes."
      - lines: [214, 217]
        text: "Gameplay code only says how hard the hit was. Adding instead of setting is what lets several small hits build up to a big one."
interview:
  - q: "Why square the trauma instead of using it directly?"
    a: "With a linear mapping, half the trauma gives half the shake, so a light hit already moves the camera a lot and there is little room left for a heavy one. Squaring pushes small values down (0.3 becomes 0.09) and leaves large values almost untouched (0.9 becomes 0.81). The result is a wide gap between a light hit and a heavy hit. The tail also fades out softly: the closer trauma gets to zero, the slower its square shrinks, so the shake eases to a stop instead of cutting off. Cubing widens the gap further."
  - q: "Why Perlin noise instead of a random number each frame?"
    a: "Independent random values jump anywhere in the range from one frame to the next, so the camera teleports and the image strobes. Noise is continuous, so the camera moves along a path, which reads as a physical shake. Noise is also a function of time rather than of the frame count. A new random value per frame changes character when the frame rate changes, while noise sampled by time looks the same at any frame rate and follows slow motion or a pause for free."
  - q: "Where should the shake be applied so it does not break gameplay?"
    a: "On top of the camera's final transform, as an offset that is recalculated every frame and never accumulated. The camera's real position, the follow target and anything that reads the camera for gameplay (aiming, on-screen checks that wake up enemies, screen-to-world for input) should use the unshaken transform. HUD elements normally stay outside the shake. It also needs a user setting for intensity, because screen shake is a common accessibility complaint."
sources:
  - title: "Math for Game Programmers: Juicing Your Cameras With Math"
    by: Squirrel Eiserloh
    year: 2016
    url: https://www.youtube.com/watch?v=tu-Qe66AvtY
    note: "GDC 2016. Introduces trauma, shake as trauma squared or cubed, and noise instead of random values."
---

## What it is

The usual first attempt at screen shake is a timer and a random offset: for the next 0.3 seconds, move the camera by a random amount every frame. It works, but every impact looks the same and the motion is harsh.

The trauma model replaces the timer with a single number between 0 and 1.

- An impact **adds** trauma. A small hit adds a little, a big hit adds a lot.
- Trauma **drains** at a constant rate.
- The camera offset is **trauma squared**, times a maximum offset, times a smooth noise value.

Gameplay code never touches the camera. It only reports how hard something hit.

## Try it

Switch the demo between **Random** and **Trauma** and compare the same bombs.

Three readouts sit above the character and do not shake with the world:

- The **white bar** is trauma (Trauma mode only).
- The **orange bar** is the shake amount. In Trauma mode it is always shorter than the white bar, because it is the square.
- The **line** is the camera's horizontal offset over the last second. Random mode draws a jagged burst. Trauma mode draws a curve that fades out.

Press **Play it yourself** and drop three small bombs quickly. Trauma stacks, so the third one shakes far harder than the first.

## How it works

1. **Add, do not set.** `trauma = min(1, trauma + amount)`. Because impacts add up, a burst of small hits can reach the same intensity as one big hit, and the cap keeps it from running away.
2. **Square it.** A small bomb adds 0.5 trauma, which is 0.25 shake: at most 3 pixels per axis here. A big bomb adds 0.9, which is 0.81 shake: at most about 10 pixels per axis. Those are upper bounds, reached only when the noise hits its extremes, and the offset is rounded to whole pixels. The input differs by less than 2x and the output by more than 3x.
3. **Use noise, not random.** Each axis samples Perlin noise along time, with its own seed. The camera moves along a continuous path. The noise speed controls how violent the shake feels, independent of its size.
4. **Recompute the offset every frame.** The offset is never accumulated into the camera position, so the camera returns exactly to where it was when trauma reaches zero.

## Tuning notes

These are the values this demo uses on a 72 x 128 pixel screen. Scale the maximum offset with your resolution.

- Raise the exponent to 3 if light hits still feel too strong.
- A faster decay suits frequent hits (automatic weapons). A slower decay suits rare, heavy events.
- Lower noise speed feels like a rumble. Higher noise speed feels like a rattle.

## Common mistakes

- **Setting trauma instead of adding.** A small hit right after a big one cuts the big shake short.
- **Accumulating the offset.** Adding the shake to the camera position each frame makes the camera drift.
- **Shaking the HUD.** Text becomes hard to read. Keep the interface outside the shake.
- **No intensity option.** Some players get motion sick. Give them a slider that scales the maximum offset down to zero.

## What this demo leaves out

- **Rotation.** The talk recommends shaking the camera angle as well as the position in 2D, and rotation only in 3D, where moving the camera can push it through walls. This lab renders pixel-perfect at a low resolution, so the camera only moves by whole pixels and does not rotate.
- **Direction.** The shake here has no direction. An impact from the left could bias the first few frames to the right.
- **Per-source distance.** Every bomb adds the same trauma wherever it lands. A real game would scale it by distance from the camera.
- **A one-variable comparison.** The Random mode differs from the Trauma mode in three ways at once: random values instead of noise, a fixed size, and a fixed length. What makes every hit look the same is the fixed size and length. What makes it jitter is the random values.

---
title: Bigger on the Inside
hook: A shed two meters deep holds a library thirty-two meters long. The door is a screen, and a second camera stands somewhere else.
date: 2026-12-21
episode: 12
field: rendering
level: 3
tags: [portals, render-to-texture, oblique-clipping, cameras]
draft: false
youtubeId: LGFvcSE70-Q
demo:
  scenario: portal
  variants:
    - { id: before, label: "Poster" }
    - { id: after, label: "Portal" }
    - { id: noclip, label: "No clip" }
  initial: before
  poster: /posters/portal.png
  overlayLabel: Maps
  manualHint: "Left and right arrows (or A and D) walk along the path. Watch the library slide behind the door."
numbers:
  - { label: "Shed, inside depth", value: "2 m" }
  - { label: "Library behind the door", value: "14 m wide, 32 m deep, 13 m high" }
  - { label: "Distance between the two doors", value: "26 m" }
  - { label: "Door", value: "1.1 m × 2.0 m" }
  - { label: "Pictures rendered per frame", value: "2 (the portal camera, then yours)" }
  - { label: "Ordinary near plane", value: "0.3 m in front of the lens" }
  - { label: "Library wall in front of the exit door", value: "0.16 m thick, about 6.6 m in front of the portal camera" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Portal/PortalPair.cs
    from: 32
    to: 72
    notes:
      - lines: [47, 54]
        text: "Rule 1. Both doors face the same way here, so the portal camera is your camera moved by the gap between the doors. If the exit door were turned, you would also turn the camera by the same angle around that door."
      - lines: [65, 71]
        text: "Rule 2. The exit door's plane, written as a plane in the portal camera's own space. The normal points into the room, so the camera is on the negative side, which is what the oblique matrix expects."
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Portal/PortalScenario.cs
    from: 147
    to: 173
    notes:
      - lines: [152, 155]
        text: "The only difference between the poster and the portal: whose camera the picture is made for. The poster uses one fixed spot and is filmed only on the first frame. The portal uses your camera, every frame."
      - lines: [159, 160]
        text: "`CalculateObliqueMatrix` moves the near plane of the projection onto the given plane. The \"No clip\" button skips this line."
      - lines: [162, 163]
        text: "The door's shader needs your camera's matrix, so that it can look up each pixel of the door at the same spot of the picture."
interview:
  - q: "How do you render a portal (or a mirror) in real time?"
    a: "Render the scene a second time from a virtual camera, into a texture, and show that texture on the portal surface using screen-space coordinates of the main camera. The virtual camera is the main camera transformed by the relation between the two portals: its pose relative to the exit equals the main camera's pose relative to the entry. For a mirror it is the main camera reflected through the mirror plane."
  - q: "Why do you need an oblique near plane, and what does it cost?"
    a: "The virtual camera stands behind the exit portal, so walls and objects between it and the portal would be drawn over the view. Clipping at the portal plane removes them. Lengyel's method puts that plane into the projection matrix as the near plane, so no extra clip plane or shader change is needed. The cost is depth precision: the far plane gets tilted too, and depth no longer spreads evenly, which matters little for one portal view."
  - q: "What gets expensive with portals, and how would you keep it under control?"
    a: "Each visible portal is another full render, and a portal that sees another portal multiplies that. Typical limits: render only portals inside the view, shrink the render target, cap the recursion depth and draw a fallback at the last level, cull the virtual camera's frustum to the portal's screen rectangle, or use stencil masking so only the portal's pixels are shaded."
sources:
  - title: "Oblique View Frustum Depth Projection and Clipping"
    by: Eric Lengyel, Journal of Game Development 1(2)
    year: 2005
    url: https://www.terathon.com/lengyel/Lengyel-Oblique.pdf
    note: "Where the near-plane trick comes from: move the projection's near plane onto the portal or mirror plane, at no extra cost. I read the introduction and the method, not the full depth-precision analysis."
  - title: "Portals | Part 3 - Matrix Clipping"
    by: Daniel Ilett
    year: 2019
    url: https://danielilett.com/2019-12-18-tut4-3-matrix-matching/
    note: "A Unity tutorial that shows the same wall bug and fixes it with Camera.CalculateObliqueMatrix. The shed, the library, the code and the numbers here are my own."
---

## What it is

The library is not in the shed. It stands 26 m away, in its own building. The door of the shed is a screen, and the picture on it comes from a second camera in the library.

That is the whole idea of a **portal**: render the other place once more, from the right spot, and paste the result exactly where the door is on your screen. The same trick makes mirrors and security monitors.

## Try it

**Poster** films the library once, from the middle of the path. Walk left and right: the inside of the door doesn't move with you. It is a flat picture, and from the side it looks wrong.

**Portal** moves the second camera every frame. It stands where you stand, measured from the library's door instead of the shed's. The maps at the bottom show both cameras: they always sit on the same spot of their own map.

**No clip** keeps the moving camera but forgets one thing. The library's front wall stands between that camera and its door, and the camera films the bricks.

Choose "Play it yourself" and walk along the path with the arrow keys.

## The two rules

1. **Copy your camera.** Same distance, same angle, measured from the other door. Here both doors face the same way, so it is one addition: your position plus the gap between the doors.
2. **Cut at the door.** A camera only skips what lies closer than its near plane, 0.3 m here. Tilt the near plane onto the exit door itself, and everything in front of the door is gone. Eric Lengyel showed how to do this with the projection matrix alone.

The door then looks up its pixels in the picture at the same place they have on your screen. That is why the edges of the room line up with the door frame from any angle.

## Common mistakes

- **Mapping the picture onto the door like a normal texture.** It stretches to the door's shape and loses the perspective. Use the screen position.
- **Clipping with an ordinary near plane set to the door's distance.** It is still square to the camera's view. From an angle, part of the door gets cut and part of the wall stays.
- **Forgetting that the portal camera needs the same field of view and aspect as yours.** Otherwise the room is the wrong size behind the door.

## What this demo leaves out

You can't walk through the door here. The mascot does: when it crosses the door's plane, it is moved by the same gap and keeps walking. Moving the camera through needs more care, because for a moment it is half on each side.

The two doors face the same way, so there is no rotation. A turned exit door needs the full transform between the two doors.

There is no portal inside the portal, so one extra picture per frame is enough.

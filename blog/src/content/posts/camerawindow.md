---
title: The Camera Window (Dead Zone)
hook: A camera glued to the player moves the whole screen on every step. A box in the middle of the view lets it wait.
date: 2026-12-14
episode: 6
field: camera
level: 1
tags: [camera, platformer, side-scroller]
draft: false
youtubeId: SLTK-zgJPgc
demo:
  scenario: camerawindow
  variants:
    - { id: before, label: "Locked" }
    - { id: after, label: "Window" }
    - { id: tiny, label: "Tiny" }
    - { id: huge, label: "Huge" }
  initial: after
  poster: /posters/camerawindow.png
  manualHint: "Arrow keys or A/D to run, Space or X to jump."
numbers:
  - { label: "Window size", value: "2.2 x 2.3 units (about 35% of the view's width)" }
  - { label: "Runner", value: "3 units/s, jump 0.96 units high, 0.51 s in the air" }
  - { label: "Camera travel, locked", value: "3,744 px over the scripted run" }
  - { label: "Camera travel, window", value: "1,544 px over the same run (41%)" }
  - { label: "Tiny window (0.7 x 0.7)", value: "2,191 px, the shake is back" }
  - { label: "Huge window (5.2 wide)", value: "1,285 px, but the runner sits at the screen's edge" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/CameraWindow/CameraWindow.cs
    from: 12
    to: 46
    notes:
      - lines: [34, 36]
        text: "The horizontal rule. `dx` is how far the target is from the middle of the view. Past the right edge, the camera moves so the target sits exactly on that edge. Same on the left."
      - lines: [38, 40]
        text: "The vertical rule is the same two checks. A hop lower than `HalfH` never moves the camera."
      - lines: [13, 14]
        text: "The whole state is a point and a half size. With a half size of zero every difference is past the edge, so the same code is a position-locked camera. The demo's Locked mode is a window of size zero."
      - lines: [42, 44]
        text: "Bookkeeping for the overlay: which edge was pushed this tick, and how far the camera has travelled in total."
interview:
  - q: "What is wrong with locking the camera to the player's position?"
    a: "Every small movement of the player becomes a movement of the whole screen. Fidgeting left and right or hopping in place scrolls the entire background, which is tiring to watch, and the character itself never moves on screen, so its motion is hard to read. A camera window splits movement in two: small moves happen on screen inside the box, and only moves that push the box are followed by the camera. In my demo the same input moved the locked camera 3,744 px and the windowed camera 1,544 px. Position locking is still a fair choice when the character is small and always on the move."
  - q: "What is the downside of a camera window, and how do you deal with it?"
    a: "When the player runs in one direction, the character ends up pinned against the leading edge of the window, so there is less view ahead than behind. The wider the window, the worse it gets. Common answers are to shift the window or its anchor against the direction of travel so the player sees more of what is coming, to smooth the camera so it does not start abruptly when the edge is hit, and to follow vertically only on landing so jumps do not move the view. The size is tuned per game: the smallest moves the player makes most often, like a position adjustment or a basic jump, should fit inside."
  - q: "Where in the frame should the camera follow run?"
    a: "After the target's position for that tick is final. If the camera updates first it follows the previous position, and the character pokes out of the window by one tick of movement. In Unity, a character moved by physics changes position in FixedUpdate, so a camera moved in Update will jitter. Follow in the same step, or follow the interpolated position in LateUpdate. In this demo both run in a fixed 60 Hz tick: move the runner, then call Follow, and drawing only reads the result."
sources:
  - title: "Scroll Back: The Theory and Practice of Cameras in Side-Scrollers"
    by: Itay Keren
    year: 2015
    url: https://www.gamedeveloper.com/design/scroll-back-the-theory-and-practice-of-cameras-in-side-scrollers
    note: "A survey of 2D camera techniques with a shared vocabulary, adapted from his GDC 2015 Independent Games Summit talk. Position-locking and camera-window are among the first techniques it names. It also covers what the window alone gets wrong and the techniques that fix it."
---

## What it is

The simplest camera copies the player's position every tick. The player is always in the exact middle of the view. Itay Keren's survey calls this position-locking.

It has a cost. Every move the player makes is a move of the whole screen. A small step to line up a jump scrolls the background. A hop in place bounces it. The character itself never moves on screen.

A camera window fixes that with one box. The camera keeps still while the player is inside the box. When the player pushes one of its edges, the camera moves just far enough to keep the player on that edge.

## Try it

Switch between **Locked** and **Window**, then try **Tiny** and **Huge**. The scripted runner fidgets left and right, hops three times, then runs right and climbs two steps.

The yellow box is the window, and the small white square on the runner is the point the camera follows. An edge turns red on the ticks it is being pushed. The dotted trail shows where the camera has been looking, and the counter adds up how far it has moved.

Take over with the keyboard and stay inside the box: the counter does not change.

## How it works

The rule is two checks per axis. Measure how far the target is from the middle of the view. If that is more than half the window's width, move the camera by the part that sticks out. The vertical axis does the same with the height.

There is no separate code for the locked camera. A window of size zero is always being pushed, so the camera lands on the target every tick.

The follow runs after the runner has moved for that tick. That order matters: following first would leave the runner one tick outside the box.

## Tuning notes

- The window should fit the small moves the player makes most often. Here a hop is 0.96 units and half the window's height is 1.15, so hops never move the camera.
- Too small and it behaves like a locked camera again. At 0.7 x 0.7 the camera travelled 2,191 px on the same run.
- Too wide and the camera moves least (1,285 px at 5.2 wide), but the runner ends up at the screen's edge with almost no view ahead.
- Size it as a share of the screen, then convert to world units. A zoom change otherwise changes how big the window feels.

## Common mistakes

- **Stopping at the window.** Running in one direction pins the character to the leading edge, so the player sees less of what is ahead than of what is behind. Games usually add a way to look ahead.
- **A hard start.** The camera goes from still to the runner's full speed on the tick the edge is hit. With a fast character that reads as a jolt. Smoothing fixes it.
- **Following before moving.** The camera then trails by one tick and the character leaves the box briefly.

## What this demo leaves out

This is the window alone. There is no look-ahead, no smoothing, no landing-only vertical follow and no stop at the level's ends. A runner that stops against an edge stays against it. Keren's article covers each of these in turn, with examples.

---
title: Coyote Time and Jump Buffering
hook: You pressed jump four frames too late, or four frames too early. A fair platformer jumps anyway.
date: 2026-12-12
episode: 4
field: feel
level: 1
tags: [platformer, input, timing]
draft: false
youtubeId: erTXmEaJ-ns
demo:
  scenario: coyote
  variants:
    - { id: before, label: "Strict" }
    - { id: after, label: "Forgiving" }
  initial: after
  poster: /posters/coyote.png
  manualHint: "Arrow keys or A/D to run, Space or X to jump."
numbers:
  - { label: "Coyote time", value: "6 frames (0.1 s at 60 fps)" }
  - { label: "Jump buffer", value: "6 frames (0.1 s)" }
  - { label: "Scripted presses", value: "4 frames late at the ledge, 4 frames early before landing" }
  - { label: "Run speed", value: "3.2 units/s, so 6 frames is 0.32 units of extra ledge" }
  - { label: "Gravity / jump velocity", value: "30 / 7.6 (30 frames in the air)" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Coyote/JumpForgiveness.cs
    from: 63
    to: 104
    notes:
      - lines: [74, 77]
        text: "Two counters. `airTicks` restarts every tick the feet are on the ground, `pressAge` restarts on the tick the button goes down. Everything else is reading them."
      - lines: [86, 93]
        text: "The whole technique. Neither check asks 'right now?'. Both ask 'within the last few ticks?'. With both windows at zero this is exactly the strict jump, so there is no separate on/off path."
      - lines: [82, 82]
        text: "The check runs a second time after movement, only on a landing tick. That is what makes a remembered press fire on the very tick the feet touch down, not one tick later."
      - lines: [88, 88]
        text: "`jumped` stops coyote time from handing out a second jump right after a real one. It is cleared on landing."
      - lines: [103, 103]
        text: "A jump uses up the remembered press, so one button press can never fire twice."
interview:
  - q: "After adding coyote time, the player can jump twice in the air. Why?"
    a: "If the rule is only 'left the ground less than N frames ago', it is also true right after a normal jump, so a second press inside the window jumps again in mid-air. The window must apply only when the character walked off a ledge. Set a flag when a jump starts (or push the counter past the window) and clear it on landing. If the game has a real double jump, a press inside the coyote window should count as the ground jump and not use up the air jump."
  - q: "Would you measure the buffer in seconds or in frames?"
    a: "It depends on how the game steps. With a fixed-step simulation I count ticks: the window is the same on every machine, and replays or rollback re-simulation reproduce it exactly. With a variable frame rate I would use seconds, because six rendered frames last 0.2 s at 30 fps and 0.04 s at 144 fps. A timer in seconds keeps its real length, but its edge is only as fine as the frame time and the result is not reproducible. The mistake is mixing the two. In Unity, read input in Update but decide in the fixed step, and carry the 'pressed' edge over to the next fixed tick so it is not lost. That carry is already a small buffer."
  - q: "How do you pick the size of the windows?"
    a: "The goal is the largest value the player does not notice. Too short and the game still feels unfair, too long and the character visibly jumps off thin air or performs a press from a while ago. I convert the window to distance: frames times run speed, in pixels on screen. Here six frames at 3.2 units per second is about a third of the character's width. A faster character covers more ground in the same frames, so it may need fewer. I keep the values tunable and test with presses that are deliberately late and early."
sources:
  - title: "Celeste & Forgiveness"
    by: Maddy Thorson
    year: 2020
    url: https://www.maddymakesgames.com/articles/celeste_and_forgiveness/index.html
    note: "A list of small rules in Celeste that widen timing and position windows in the player's favor. Coyote time and jump buffering are the first two. Originally a thread from March 2020."
---

## What it is

A strict jump needs two things to be true on the same tick: the feet are on the ground, and the button was just pressed. At 60 ticks per second that is a 16 millisecond target, twice per jump.

Players miss it all the time without knowing. They run off a ledge and press a few frames after the feet left it. Or they press just before landing, while still in the air. Both presses are ignored, and from the player's side the game ate the input.

Two small rules fix this:

- **Coyote time.** For a few frames after walking off a ledge, a jump still works.
- **Jump buffering.** A press made a few frames before landing is remembered and fires on the landing tick.

## Try it

Switch the demo between **Strict** and **Forgiving**. The scripted runner makes the same two mistakes every time: the first press comes four frames after the ledge, the second comes four frames before landing on the middle pillar. With the strict jump the first mistake is already fatal.

The strip at the top draws one cell per tick. On the **GROUND** row, yellow cells are ticks where the feet have left the ledge but a jump is still accepted, and the red cell is the tick the jump started. On the **JUMP** row, the white cell is the press and the yellow cells after it are the ticks it is being remembered.

The yellow glow past the end of each ledge is the coyote window drawn as distance: six ticks at running speed.

## How it works

Keep two counters. `airTicks` restarts on every tick the feet touch the ground and counts up otherwise. `pressAge` restarts when the button goes down. The jump condition compares both to a window size:

1. **Can jump:** `airTicks` is at most the coyote window.
2. **Wants to jump:** `pressAge` is at most the buffer window.

If both hold, jump. The check runs once before movement and once more on a tick where the character lands, so a remembered press fires on the landing tick itself. Setting both windows to zero gives back the strict jump, so there is only one code path to test.

Two details keep it honest. A jump sets a flag that disables coyote time until the next landing, otherwise the window would give a free second jump in the air. And a jump clears the remembered press, otherwise the same press would fire again.

## Tuning notes

These are this demo's values, not constants. Six frames for each window was comfortable here. With two frames, the four-frame-late press still fails. A twelve-frame window is shown in the video with a press that is eleven frames late (the `late=11` parameter): the runner drops visibly below the ledge before jumping, and it reads as a jump off thin air.

Think in distance as well as time. The window multiplied by run speed is how far past the ledge a jump still works. A faster character needs fewer frames for the same distance.

## Common mistakes

- **Coyote time after a jump.** It turns into an unintended double jump.
- **Not clearing the buffered press.** One press, two jumps.
- **Counting rendered frames.** On a variable frame rate the window shrinks as the frame rate goes up. Count fixed simulation ticks, or use seconds.
- **Windows that are too long.** The forgiveness becomes visible, and old presses fire when the player no longer wants them.

## What this demo leaves out

Thorson describes the buffer as pressing *and holding* jump before landing. This demo remembers the press alone and does not look at whether the button is still held. There is no variable jump height, so the question of how tall a buffered jump should be when the button is already released does not come up. A coyote jump here starts from wherever the character has fallen to, without restoring the lost height.

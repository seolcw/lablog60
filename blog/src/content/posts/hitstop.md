---
title: Hitstop
hook: Freeze the game for six frames at the moment of impact and the same attack suddenly hurts.
date: 2026-12-10
episode: 1
field: feel
level: 1
tags: [combat, timing, juice]
draft: false
youtubeId: QfL7fZPusfU
demo:
  scenario: hitstophd
  variants:
    - { id: before, label: "Off" }
    - { id: after, label: "6 frames" }
  initial: after
  poster: /posters/hitstop-hd.png
  manualHint: "Arrow keys or A/D to walk, Z or J to attack."
numbers:
  - { label: "Freeze length", value: "6 frames (0.1 s at 60 fps)" }
  - { label: "Attack startup / active / recovery", value: "5 / 3 / 12 frames" }
  - { label: "Victim shake", value: "A small offset that flips sign every frame" }
  - { label: "White flash", value: "5 frames (the freeze holds it longer)" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/HitStop/HitStopScenario.cs
    from: 124
    to: 208
    notes:
      - lines: [128, 134]
        text: "The whole technique. While the counter is above zero, the tick returns early, so the player, the dummy and the sparks all skip their update. Only the counter and the victim's shake advance."
      - lines: [143, 144]
        text: "The shake is a visual offset, not a position change. The simulation state stays untouched, so nothing drifts when the freeze ends."
      - lines: [200, 208]
        text: "The freeze starts in the same tick as the hit. The dummy gets its knockback velocity and the sparks spawn, and both advance one tick before everything stops. That first step of the impact is the pose the freeze holds, and it is what the eye reads as weight."
interview:
  - q: "Why not just set Time.timeScale to 0 for a few frames?"
    a: "It works for a prototype, but it stops everything that reads scaled time: UI tweens, camera shake, particles, and every other character on screen. You usually want only the attacker and the victim to freeze while the camera shake, the UI and the rest of the scene keep going. A per-entity freeze counter (or a per-entity time scale) gives you that control. It also keeps the freeze length in frames rather than in real time, which matters for a fixed-step simulation."
  - q: "The player presses a button during the freeze. What should happen?"
    a: "The input must not be lost. Keep sampling input during the freeze and buffer it, then act on it in the first tick after the freeze. If you drop it, the game feels unresponsive exactly at the moment the player is most engaged. Fighting games go further and treat hitstop as the window where cancel inputs are read."
  - q: "How does hitstop change in a game with many enemies or online play?"
    a: "A global freeze stutters the whole screen when hits land often, so the freeze should be per entity: the attacker and each victim carry their own counter. Online, the freeze has to be part of the deterministic simulation state, counted in ticks, so that every client and every rollback re-simulation freezes for the same ticks. A purely visual freeze would not desync anything, but then what the player sees and what the simulation decides no longer line up, and a freeze timed in real time on each client would end on different ticks."
sources:
  - title: "Stop for Big Moments! (Masahiro Sakurai on Creating Games)"
    by: Masahiro Sakurai
    year: 2022
    note: "Why stopping at the moment of impact sells the hit."
  - title: "Eight Hit Stop Techniques (Masahiro Sakurai on Creating Games)"
    by: Masahiro Sakurai
    year: 2022
    note: "Follow-up with refinements, including shaking the character that was hit."
  - title: "The art of screenshake (INDIGO Classes 2013)"
    by: Jan Willem Nijman (Vlambeer)
    year: 2013
    url: https://www.youtube.com/watch?v=AJdEqssNZ-U
    note: "Adds a short pause on hit ('sleep') as one of many small steps that make a shooter feel good."
---

## What it is

Hitstop (also called hit pause or hit freeze) stops the game for a few frames at the moment an attack connects. Nothing else changes: the damage, the knockback and the animation are the same. The only difference is that the impact pose stays on screen long enough to be seen.

At 60 frames per second a punch is in contact with its target for about three frames. Without a pause, the frame where the fist touches the target is gone in 16 milliseconds. With a six-frame freeze that frame is held for a tenth of a second, and the player reads it as resistance: the fist met something heavy.

## Try it

Switch the demo between **Off** and **6 frames**. Watch the training dummy at the moment of contact. It flashes white either way. With the freeze on, it also shakes in place before it swings away. With the freeze off, it starts swinging immediately and the hit looks like it passed through.

The strip under the characters draws one cell per simulation tick. The white cell is the tick where the hit landed, and the yellow cells are frozen ticks. With the freeze on you can count six of them.

## How it works

The simulation runs at a fixed 60 ticks per second. When a hit lands, a counter is set to the freeze length. While the counter is above zero, the tick function returns before updating anything. Three details make it read well:

1. **Only the victim shakes.** A tiny offset that flips every frame shows who took the hit. If the attacker shook as well, the direction of the force would be unclear.
2. **Effects spawn before the freeze, and move after it.** Sparks appear at the contact point in the same tick as the hit, take one step, then hang in the air until the freeze ends. That is this demo's choice; many games let particles keep playing over the freeze.
3. **The length is counted in frames.** Six frames is six ticks on every machine, which keeps recordings and replays identical.

## Tuning notes

These are the values this demo uses, not universal constants. As a starting point, scale the freeze with the weight of the attack: two or three frames for a light jab, six to eight for a normal hit, twelve or more for a finisher. Past a certain length the game stops feeling heavy and starts feeling stuck, and the limit is lower the more often hits land.

## Common mistakes

- **Freezing with a global time scale.** It also freezes the camera shake, the UI and every other character on screen.
- **Dropping input during the freeze.** Buffer it and apply it on the first tick afterwards.
- **Same length for every attack.** The contrast between light and heavy attacks is where the sense of weight comes from.
- **Freezing on every hit of a multi-hit attack.** Ten hits with six frames each is a full second of standing still. Shorten or skip the freeze for rapid hits.

## What this demo leaves out

The freeze here is global: there are only two objects, so the shortest code wins. With more than one enemy it should be per entity. The demo also does not buffer input during the freeze, which is the second mistake in the list above. Input buffering gets its own post.

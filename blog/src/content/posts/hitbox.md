---
title: Hitboxes and Hurtboxes
hook: The sword went right through it and nothing happened. The picture never hits anything. A box does, and it is only on for a few ticks.
date: 2026-12-16
episode: 8
field: collision
level: 1
tags: [combat, collision, hitbox, hurtbox]
draft: false
youtubeId: Gs1U3KcnU4A
demo:
  scenario: hitbox
  variants:
    - { id: before, label: "4 ticks" }
    - { id: after, label: "5 ticks" }
    - { id: long, label: "20 ticks" }
    - { id: graze, label: "Close call" }
  initial: before
  poster: /posters/hitbox.png
  manualHint: "Z or J to thrust. A mushroom comes every 2.3 seconds."
numbers:
  - { label: "Thrust", value: "34 ticks (567 ms) from the key press to the end" }
  - { label: "Startup", value: "8 ticks with no hitbox" }
  - { label: "Hitbox on", value: "4 ticks (67 ms), 5 ticks (83 ms) or 20 ticks (333 ms)" }
  - { label: "Blade drawn at full reach", value: "20 ticks, whatever the hitbox does" }
  - { label: "First mushroom", value: "reaches the blade on tick 13 (tick 24 in the 20 ticks mode); with 4 ticks the hitbox is on for ticks 9 to 12" }
  - { label: "Mushroom", value: "drawn 1.2 units wide, hurtbox 0.62 units" }
  - { label: "Hero", value: "drawn 0.92 units wide, hurtbox 0.5 units" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Hitbox/Duel.cs
    from: 6
    to: 109
    notes:
      - lines: [8, 13]
        text: "The timing of the attack. `BladeOutUntil` is for the drawing and `Active` is for the rules. They are separate numbers on purpose."
      - lines: [23, 23]
        text: "The hitbox is on only right after the startup, for `Active` ticks. The blade is still drawn at full reach after that."
      - lines: [59, 63]
        text: "The three boxes. They are plain numbers on the ground plane, and none of them is read from a sprite."
      - lines: [90, 93]
        text: "The whole rule: the hitbox is on, this thrust has not hit anything yet, and the two boxes overlap. The middle check never decides anything here, because a mushroom falls on the first hit. With an enemy that survives, one thrust would hit again on every tick the boxes overlap."
      - lines: [96, 100]
        text: "Contact damage. The mushroom has a single box that both takes hits and deals them, which is enough for an enemy that hurts you by touching you."
interview:
  - q: "What is the difference between a hitbox and a hurtbox, and why not test against the character's mesh or sprite?"
    a: "A hitbox is the area where an attack can hit. A hurtbox is the area where a character can be hit. Testing the picture itself is expensive, it changes the balance every time an animator changes a pose, and it lets players be hit in the hair or the tip of a cape. Simple shapes kept apart from the picture are cheap, predictable, and can be tuned as numbers."
  - q: "An attack stays active for several frames. How do you stop it from hitting the same target more than once?"
    a: "Each attack remembers what it has already hit. With a single target one boolean is enough. With several targets, keep a set of target ids per attack and clear it when a new attack starts. A multi-hit move clears the set between its hits, or gives each hit its own id. Giving the victim a short invulnerability also works, but it can make them ignore other attackers too, so it solves a different problem."
  - q: "A sword moves so fast that it skips over an enemy between two frames. What do you do?"
    a: "That is tunneling: only the current position is tested. Test the area swept since the last tick instead, with a box or capsule cast, or with line segments from the previous to the current position of a few points along the blade. Run the test in the fixed tick and not in the render frame, so the result does not depend on the frame rate, and split the tick into smaller steps if that is still not enough."
sources:
  - title: "Hitboxes and Hurtboxes in Unity"
    by: Nahuel Gladstein, Game Developer, 2018
    url: https://www.gamedeveloper.com/design/hitboxes-and-hurtboxes-in-unity
    note: "Defines hitbox, hurtbox and pushbox, shows that hitboxes exist only on the hitting frames, and discusses building them in Unity. The numbers and the one-tick-late mushroom on this page are from my own demo."
---

## What it is

You thrust a sword into a monster. The blade is clearly inside it, nothing happens, and then the monster hurts you.

The game did not make a mistake. It never looked at the sword. The picture of the sword is only a picture, and the hit is decided by two invisible boxes:

- A **hitbox** is where an attack can hit. It exists only for a few ticks of the attack.
- A **hurtbox** is where a character can be hit.

A hit happens when the hitbox is on and it overlaps a hurtbox. In this demo the box was switched off one tick before the mushroom arrived.

## Try it

Start with **4 ticks**. The red box is the hitbox, the yellow boxes are hurtboxes. The strip below shows the thrust one tick per cell: the top row is red while the hitbox is on, the bottom row turns yellow while the mushroom's hurtbox overlaps the area of the blade. The two rows miss each other by one cell.

Switch to **5 ticks**. The thrust and the mushroom are exactly the same, but the red row is one cell longer, and it hits. (The second mushroom arrives earlier and is hit either way.)

**20 ticks** keeps the hitbox on for as long as the blade is drawn. A mushroom that comes late now dies on a sword that stopped moving a quarter of a second ago.

**Close call** has no attack. The mushroom walks right up to the hero and its cap covers more than a third of him, but the hurtboxes do not touch, so there is no damage.

Choose "Play it yourself" and press Z or J to time the thrust on your own.

## How it works

An attack has three parts. During the startup (8 ticks here) the arm moves and nothing can be hit. Then the hitbox is on for a few active ticks. The rest is recovery: the attack can no longer hit, but the character is still busy.

The blade stays at full reach for 20 ticks, because a thrust that vanished after 4 would be hard to see. So for most of the time you can see the blade, it is harmless.

Every tick the game checks three things: is the hitbox on, has this thrust already hit something, and do the two rectangles overlap. Those are the three conditions in front of `Land()`.

## Tuning notes

- The number of active ticks decides how exact the player's timing has to be. Changing it needs no new animation.
- More is not always better. When the box outlives the motion, enemies die by walking into a blade that is standing still, and it looks wrong.
- A player's hurtbox is often made smaller than the drawing. When something only brushes the edge of the picture, the player gets away with it, and a close call feels better than an unfair hit.
- If players say "that should have hit", draw the boxes first. The answer is usually a tick or a few pixels.

## Common mistakes

- **Using one collider for everything.** The box that stops you from walking through walls, the box that hurts and the box that gets hurt have different sizes and different jobs.
- **Forgetting to remember the hit.** Without it, one swing deals its damage again on every tick the boxes overlap.
- **Leaving the hitbox on until the animation ends.** This is the 20 ticks mode.
- **Counting active time in render frames.** Use a fixed tick, or the same attack is shorter on a faster monitor.

## What this demo leaves out

The boxes live on the floor plane, so height plays no part in the hit (the height you see is only drawn). The hitbox stays in one place for the whole thrust, while real action games move and resize it from frame to frame. Nothing here is fast enough to skip over a box between two ticks, which would need a swept test. And 5 ticks is not the right answer in general. It is one value that fits this mushroom.

The blade is fully stretched on the first active tick, so even the 5 ticks hit lands 4 ticks (67 ms) after it stopped. Nobody notices that. In the 20 ticks mode it is 15 ticks (250 ms), and you can see it.

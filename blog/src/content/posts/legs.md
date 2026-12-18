---
title: Procedural Legs
hook: An eight-legged robot crosses rough stones with zero keyframes. Four small rules do the walking.
date: 2026-12-19
episode: 11
field: procedural
level: 3
tags: [procedural-animation, inverse-kinematics, fabrik, locomotion]
draft: false
youtubeId: ojTPyg-NSJc
demo:
  scenario: legs
  variants:
    - { id: before, label: "Walk cycle" }
    - { id: after, label: "Procedural" }
    - { id: together, label: "No turns" }
  initial: before
  poster: /posters/legs.png
  overlayLabel: Markers
  manualHint: "Up and down arrows (or W and S) walk, left and right (or A and D) turn."
numbers:
  - { label: "Circle a foot may stay in", value: "0.9 m around its home" }
  - { label: "One step", value: "13 ticks (0.22 s), 0.55 m high" }
  - { label: "Landing spot", value: "0.54 m past home (60% of the circle's radius), home predicted 13 ticks ahead" }
  - { label: "Walking speed", value: "1.7 m/s" }
  - { label: "Walk cycle: planted feet off the stone by more than 10 cm", value: "76% of the time" }
  - { label: "Procedural: the same measurement", value: "0%, by design: a foot is always placed on the stone" }
  - { label: "Most feet in the air at once", value: "4 with turns, 6 without" }
  - { label: "Circle in the video's extremes", value: "0.25 m and 2.3 m" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/ProceduralLegs/LegWalker.cs
    from: 122
    to: 175
    notes:
      - lines: [135, 140]
        text: "The whole walk is in this `if`. Nothing here knows what a walk looks like."
      - lines: [143, 156]
        text: "Taking turns. The eight legs form two groups, like the colors of a chessboard. Only one group may lift. As soon as a foot of the other group waits, nobody else joins the swing, so the turn always gets passed on."
      - lines: [159, 164]
        text: "Home keeps moving during the step, so the foot aims at where home will be when it lands, plus a bit more. `OnGround` puts the target on top of the stone there. In a real level this is a raycast straight down."
      - lines: [168, 174]
        text: "One step: slide from the old spot to the new one and add an arc. `From` and `To` do not change on the way."
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/ProceduralLegs/LegWalker.cs
    from: 196
    to: 267
    notes:
      - lines: [196, 201]
        text: "The body's height is the average height of its feet plus a fixed distance. It sinks 5 cm for every lifted foot, so each step gets a little weight."
      - lines: [215, 226]
        text: "The lean. One arrow from the back feet to the front feet, one from left to right. The direction at right angles to both is the new up."
      - lines: [244, 247]
        text: "The knee starts in a raised position every tick. The solver keeps the bend it is given, so the knee never flips downward."
      - lines: [254, 267]
        text: "FABRIK. Each pass puts the joints back at bone length, first from the foot toward the hip, then from the hip toward the foot."
interview:
  - q: "How do you make a many-legged creature walk without animation clips?"
    a: "Keep every foot planted in world space and give each one a home position that moves with the body. When the distance between foot and home passes a limit, start one step to a point slightly past the spot where home will be on landing, with the height taken from a raycast. Split the legs into groups that take turns, and make sure the turn is always passed on. Then set the body's height and lean from the feet, and solve the joints with IK."
  - q: "Why should the foot land past home and not exactly on it?"
    a: "Home moves with the body, also while the foot is in the air. So first predict where home will be: its speed times the length of the step. A foot that lands exactly there starts falling behind at once. Landing a bit farther gives a longer stride and fewer steps, and it moves the foot's range toward the center of what the leg can reach."
  - q: "What does FABRIK do, and when would you use something else?"
    a: "It solves a chain of joints by moving points along lines: from the target back to the root, then from the root to the target, keeping every bone length. It is short, handles any number of bones and needs few passes. For exactly two bones the law of cosines gives the answer directly. If joints have strict angle limits, you need the constrained version of FABRIK or another solver."
sources:
  - title: "Procedural Animation Tutorial (Making Bonehead)"
    by: WeaverDev
    url: https://www.weaverdev.io/projects/proc-anim-tutorial
    note: "The leg part of this demo follows its stepping idea: a home position per leg, a step when the foot is too far from it, overshoot, and alternating leg groups. The tutorial builds a four-legged gecko. The robot, the code and the numbers here are my own."
  - title: "FABRIK: A fast, iterative solver for the Inverse Kinematics problem"
    by: Andreas Aristidou and Joan Lasenby, Graphical Models 73(5)
    year: 2011
    url: https://www.andreasaristidou.com/FABRIK.php
    note: "The solver that bends the knees. I read the authors' project page, not the full paper."
---

## What it is

A walk cycle is a recording. It looks right on the floor it was made for, and it plays the same way on every other floor.

**Procedural legs** turn that around. No walk is stored anywhere. Each foot follows a few rules, the ground decides where the foot lands, and the walk is what comes out.

## Try it

**Walk cycle** plays a fixed loop that matches the walking speed. On a flat floor it would be perfect. Here a red box marks every foot that should be standing but hangs in the air or sinks into a stone. That happens 76% of the time.

**Procedural** uses the four rules. The circles show where the feet on the near side may stay. A circle turns red when its foot reaches the edge or waits outside it, and white while the foot is stepping.

**No turns** switches one rule off. Watch the first second: six of the eight feet lift almost together, and the robot hangs on two.

Choose "Play it yourself" and drive. Turning on the spot is the best test, because no walk cycle was ever made for it.

## The four rules

1. **Plant the foot.** A standing foot has a position in the world, not on the robot. It doesn't move at all while the body passes over it.
2. **Step when too far.** Every foot has a home: a spot next to the body that moves with it. When the foot is more than 0.9 m from home, it takes one step toward home, and a little past it.
3. **Take turns.** The legs form two groups. One group may lift its feet only while the whole other group stands. When a foot of the other group is waiting, the turn has to pass.
4. **The body follows the feet.** The body's height is the average of the feet, and its lean comes from comparing front with back and left with right.

With rule 1 alone, the robot walks 2.7 m and gets stuck, because the first leg is almost fully stretched.

## The knees come last

Nothing above mentions a knee. The rules only say where the hip is and where the foot is. A solver fills in the joint between them. This is called inverse kinematics, or IK.

This demo uses FABRIK. It treats the joints as points and pulls them back to the right distance from each other, first from the foot upward, then from the hip downward, ten times per tick.

## Tuning notes

- **The circle is the character of the walk.** At 0.25 m the robot tiptoes with quick little steps. At 2.3 m it drags its legs behind it.
- The circle has to fit the leg. If a foot can wait outside its circle for its turn, the leg needs length left for that. In this demo a foot gets as far as 1.75 m from home while it waits on the recorded path, and up to about 2.8 m when you drive and turn at the same time.
- Faster bodies need faster steps. If the step time stays the same, the feet land behind home and never catch up.
- Smooth the body, not the feet. A planted foot that drifts by one centimeter is easy to see.

## Common mistakes

- **Making the foot target a child of the body.** Then it slides along with the body, and nothing is planted.
- **Landing at the old ground height.** Look up the height at the new spot.
- **Letting every leg decide alone.** The legs start in the same state, so they lift at the same time.
- **Turns that never pass.** My first version only checked that the other group was standing. With a small circle, one group kept stepping and the other four legs were left behind. A waiting foot has to close the current turn.

## What this demo leaves out

Many games mix both worlds: a hand-made walk cycle, plus IK that moves the feet onto the ground. For people and animals that is often the better choice, because the style of a walk is hard to write as rules. The comparison here is with a plain cycle without that correction.

A foot looks at the ground only where it lands. If a tall stone stands in the way, the foot passes through it. A real game would check the path or raise the arc.

There are no physics. The body is placed on its feet, and nothing would fall over.

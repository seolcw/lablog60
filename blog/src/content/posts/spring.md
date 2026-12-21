---
title: Three Numbers for a Spring
hook: One toy, three personalities. A second-order spring with three numbers makes the same motion bouncy, heavy, or wind up first.
date: 2026-12-24
episode: 15
field: feel
level: 2
tags: [procedural-animation, spring, second-order-system, game-feel]
draft: false
youtubeId: 2lxMO6xUkrw
demo:
  scenario: spring
  variants:
    - { id: before, label: "Lerp" }
    - { id: after, label: "Spring" }
    - { id: noclamp, label: "No clamp" }
  initial: after
  poster: /posters/spring.png
  overlayLabel: Numbers
  manualHint: "Left and right arrows (or A and D) move the yellow marker, down puts it in the middle. Up switches which number changes between the shelves."
numbers:
  - { label: "Bouncy", value: "f 2.5 Hz, damping 0.25, response 0: 43% overshoot" }
  - { label: "Heavy", value: "f 0.9 Hz, damping 1, response 0: no overshoot, within 5% after 0.87 s" }
  - { label: "Winds up", value: "f 2 Hz, damping 0.5, response -2: 25% the wrong way first, then 18% overshoot" }
  - { label: "Frequency 0.6 / 1.5 / 4 Hz (damping 0.5)", value: "16% / 15% / 12% overshoot, within 5% after 1.38 / 0.53 / 0.18 s" }
  - { label: "Damping 0.15 / 0.5 / 1 (2 Hz)", value: "62% / 14% / 0% overshoot" }
  - { label: "Response -2 / 0 / 2 (2 Hz, damping 0.5)", value: "25% wrong way / eases in / 32% overshoot" }
  - { label: "Lerp rates in the demo", value: "0.03, 0.08 and 0.25 of the gap per tick: never overshoots" }
  - { label: "Blows up without the clamp", value: "15 Hz at 60 ticks per second: heavy after 4 ticks, winds up after 9, bouncy after about 1 s (62 ticks)" }
  - { label: "Clamped at 15 Hz, what it really does", value: "moves like about 8 to 12 Hz; damping changes too (heavy 1 to about 0.56); the wind-up is gone" }
  - { label: "Jump of the marker", value: "1.9 m, every 3 s" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Spring/SecondOrder.cs
    from: 1
    to: 51
    notes:
      - lines: [32, 38]
        text: "Three numbers in, three constants out. With w = 2πf: k1 = 2ζ/w, k2 = 1/w², k3 = rζ/w."
      - lines: [42, 43]
        text: "How fast the target moved this tick. When the target jumps, this is huge for exactly one tick, and that kick is what the response number scales."
      - lines: [44, 45]
        text: "Semi-implicit Euler: move by the old velocity first, then pull the velocity toward the target. The pull grows with the distance, and k1·V brakes it."
      - lines: [49, 50]
        text: "The clamp. If k2 is too small for the tick, every step overshoots a bit more than the last and the value explodes. Keeping k2 above this minimum keeps it stable."
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Spring/SecondOrder.cs
    from: 53
    to: 66
    notes:
      - lines: [65, 65]
        text: "The usual lerp for comparison. It has no velocity, so it can only arrive, never overshoot or wind up."
interview:
  - q: "What is the difference between following a target with a lerp and with a spring?"
    a: "A per-tick lerp is a first-order filter: it has no velocity, so it never overshoots and its only knob is speed. A second-order spring keeps position and velocity, so you can set speed (frequency), wobble (damping) and the first reaction (response) separately. Also, a lerp written as a fixed share per frame changes feel with the frame rate unless you write it as 1 - exp(-k·dt)."
  - q: "You raised the frequency and the object flew off the screen. Why, and how do you fix it?"
    a: "An explicit step like semi-implicit Euler is only stable while the time step is small compared to the system's own time scale. At 15 Hz and 1/60 s, k2 is too small and the error grows every step. Fixes: clamp k2 to a minimum that depends on dt, split the tick into smaller steps, or use an exact or implicit solution. The clamp is cheapest, but it is not free: a spring clamped at 15 Hz really moves like an 8 to 12 Hz one, its damping changes, and a negative response loses its wind-up."
  - q: "Why does a negative response make the object move the wrong way first, and where would you use it?"
    a: "The equation has a term with the target's velocity, k3·x', and k3 = rζ/(2πf). When the target jumps, x' spikes for one tick, and with r < 0 that spike pushes the velocity the other way. It works like anticipation in animation: a character crouches before a jump, a menu pulls back before it slides out. If the target moves slowly, x' stays small and so does the effect. And if the frequency is so high for the tick that k2 has to be clamped, the wind-up disappears too."
sources:
  - title: "Giving Personality to Procedural Animations using Math"
    by: t3ssel8r (YouTube)
    year: 2022
    url: https://www.youtube.com/watch?v=KPoeNZZ6H4s
    note: "The idea of describing follow motion with three numbers (frequency, damping, initial response), the constants k1, k2, k3, the semi-implicit Euler step and the k2 clamp follow the formulation from this video, as it is widely reproduced. The workshop, the toys, the code and the numbers here are my own."
---

## What it is

When something (a camera, a menu, a pet) follows a target, the usual tool is a lerp: close a share of the gap every frame. It works, but it has one knob. Turn it, and the motion gets faster or slower. It never gets a different *character*.

A **second-order system** is a spring with a brake. It keeps a velocity, so it can overshoot, settle, or even move the wrong way first. Three numbers describe it:

- **Frequency (f)**: how fast it answers, in hertz.
- **Damping (ζ)**: below 1 it wobbles past the target, at 1 it stops right on it, above 1 it creeps.
- **Response (r)**: how it starts. 0 eases in, 1 starts at once, above 1 jumps ahead, below 0 winds up the other way first.

## Try it

All three toys follow the same yellow marker.

**Lerp** uses three lerp rates. They go from slow to quick, but none of them overshoots or winds up. That is all a lerp can do.

**Spring** gives each toy its own three numbers: bouncy, heavy, and one that winds up before it goes. The shelf shows how far each toy went past the marker after its last jump, and how far it went the wrong way first.

**No clamp** sets the frequency of all three toys to 15 Hz and turns off the clamp. Two of them blow up within ten ticks of the first jump. The bouncy one wobbles wider with every swing and is gone after about a second.

Choose "Play it yourself" to move the marker. Press up to switch between the sets: personalities, then frequency, damping and response. In each set only the yellow number changes from shelf to shelf.

## The equation

The toy's position y follows the target x:

y + k1·y' + k2·y'' = x + k3·x'

The three constants come straight from the three numbers. With w = 2πf:

- k1 = 2ζ / w
- k2 = 1 / w²
- k3 = r·ζ / w

Every tick, the code moves the toy by its velocity, then changes the velocity by how far the toy is from where it should be. That is two lines.

## The trap: too fast for the tick

At 60 ticks per second, a frequency of 15 Hz is too much for this simple step. The pull is so strong that each tick overshoots further than the last, and the toy is gone: the heavy one after 4 ticks, the bouncy one, with less damping, after about a second. Keeping k2 above a small minimum (`K2` in the code) makes the step stable at any frequency. The price is real: at 15 Hz the clamped toys actually move like springs of about 8 to 12 Hz, its damping changes too (the heavy one goes from 1 to about 0.56), and the wind-up of a negative response disappears, because the kick is no longer strong enough for one tick.

## Tuning notes

- Start with damping. Most UI and camera motion looks good between 0.5 and 1.
- Frequency barely changes the shape. It stretches the same curve in time.
- Response is the fun one, but it only shows when the target moves suddenly. A target that glides has a small velocity, so the kick is small.
- The tilt of the toys here is not a second spring. It is the spring's velocity turned into an angle.

## What this demo leaves out

Only one axis moves. In a game you would run the same system on a whole vector, and rotations need their own care.

The marker only jumps. With smooth targets the differences between the personalities are smaller.

The clamp is a safety net, not a free lunch: a spring clamped at 15 Hz is really an 8 to 12 Hz spring, and it loses its wind-up. If you need that speed, step it several times per tick.

The tick here is fixed. With a changing frame time, the clamp matters even more, because one long frame is enough to blow up an unclamped spring.

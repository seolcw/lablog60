---
title: Fixed Timestep
hook: The same jump code misses the bell at 30 FPS and rings it at 60. The frame rate was deciding how high you jump.
date: 2026-12-17
episode: 9
field: optimization
level: 1
tags: [physics, game loop, frame rate, determinism]
draft: false
youtubeId: kJRA200jtXY
demo:
  scenario: timestep
  variants:
    - { id: before, label: "Variable" }
    - { id: after, label: "Fixed" }
    - { id: freeze, label: "Freeze" }
  initial: before
  poster: /posters/timestep.png
  manualHint: "Space, X or K to jump. All the computers jump at once."
numbers:
  - { label: "Jump speed, gravity", value: "16 m/s, 60 m/s²" }
  - { label: "Height by the formula v²/2g", value: "2.13 m" }
  - { label: "One step per frame", value: "1.87 m at 30 FPS, 2.00 m at 60 FPS, 2.08 m at 144 FPS" }
  - { label: "Steps on the way up", value: "7, 15 and 38" }
  - { label: "Fixed steps of 1/60 s", value: "2.00 m and 15 steps on all three" }
  - { label: "Bell", value: "rings when the feet reach 1.98 m" }
  - { label: "Freeze", value: "250 ms: 1 step of 250 ms, or 15 steps of 16.7 ms" }
  - { label: "Floor", value: "0.7 m thick" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Timestep/Jumper.cs
    from: 11
    to: 79
    notes:
      - lines: [48, 49]
        text: "The only difference between the two versions. The variable one hands the whole frame to the physics. The fixed one cuts it up first."
      - lines: [53, 61]
        text: "The accumulator, here called `bank`. Frame time goes in, equal steps come out. What is left over is smaller than one step and stays for the next frame."
      - lines: [69, 70]
        text: "Gravity first, then movement. The first move of a jump already uses the speed at the end of the step, so a longer step starts out slower and ends lower."
      - lines: [76, 77]
        text: "A simple floor check: are the feet inside the floor at the end of this step? A step longer than the floor is thick can jump right over it."
interview:
  - q: "You already multiply by deltaTime. Why can a game still behave differently at different frame rates?"
    a: "Multiplying by deltaTime is exact only when the speed stays constant during the step. With acceleration, the step size changes the result: here a longer step subtracts more gravity before moving, so the jump is lower. Collision checks at the end of each step also depend on how far one step goes. The fix is to simulate in steps of a constant size, no matter how long the frame took."
  - q: "How does an accumulator loop work, and what can go wrong with it?"
    a: "Add the frame time to an accumulator, and run the simulation in constant steps while there is at least one step in it. The remainder stays for the next frame. If a step takes longer to compute than the time it simulates, every frame needs more steps than the last one, which is the spiral of death. Clamp the frame time or the number of steps per frame and accept that the game slows down for a moment."
  - q: "The simulation runs at 60 steps per second and the monitor at 144 Hz. What does the player see, and how do you fix it?"
    a: "Some frames show a new state and others repeat the old one, so motion stutters slightly. Keep the previous and the current state and draw a blend of the two, using accumulator divided by step as the factor. The picture is then up to one step behind the simulation. In Unity this is what Rigidbody interpolation does for bodies moved in FixedUpdate."
sources:
  - title: "Fix Your Timestep!"
    by: Glenn Fiedler, Gaffer On Games
    year: 2004
    url: https://gafferongames.com/post/fix_your_timestep/
    note: "Goes from a fixed step per frame to a variable step, shows why that breaks, and ends with the accumulator and interpolation. It names the same two symptoms: a slightly different feel and players falling through the floor. The bells and all numbers on this page are from my own demo."
---

## What it is

Three computers run the same jump code. At 60 and 144 FPS the character rings the bell. At 30 FPS the same jump stops 13 cm lower and misses it.

The code does multiply by the frame time, as every tutorial says. That is not enough. The game takes one physics step per frame, so the frame rate decides how big the steps are, and the size of the steps changes the result.

A **fixed timestep** separates the two. The game draws as often as it can, and the physics always moves in steps of the same size.

## Try it

Start with **Variable**. Every mark next to a character is one physics step on the way up. At 30 FPS there are 7, at 144 FPS there are 38. The white line is the rim of the bell. The bar under each computer shows how long one step is.

Switch to **Fixed**. All three now take 15 steps up and reach exactly 2.00 m. The 30 FPS computer takes two steps per frame. The 144 FPS computer needs two or three frames to save up one step, and the grey part of its bar is what it keeps for later.

**Freeze** runs both versions at 60 FPS and stops them for a quarter of a second in mid-air, the way a game does when it loads something at the wrong moment. The variable version makes up for it in one step and ends up under the floor. The fixed version takes 15 normal steps, lands on the 12th and stands for the last three.

Choose "Play it yourself" and press Space to jump on your own. The "Hitboxes" button shows and hides the step marks here.

## How it works

Each step first lowers the speed by gravity, then moves the character. At 30 FPS the first step already takes off 2 m/s before anything moves. At 144 FPS it takes off 0.4 m/s. Added up over the jump, the loss is about half a step of the starting speed: 27 cm at 30 FPS, 13 cm at 60, 6 cm at 144, compared with the 2.13 m from the formula.

With fixed steps that loss is still there, but it is the same 13 cm for everyone, so you can tune the jump once and trust it.

The loop that does it is short. Put the frame time in a bank. While there is enough for one step, take a step and pay for it. Keep the rest.

## Tuning notes

- 1/60 s is a common choice for action games. Unity's physics uses 1/50 s unless you change it.
- Smaller steps are more accurate and cost more. Pick one value early, because changing it later changes every jump in the game.
- Limit how much time one frame may add. The article uses 0.25 s. Without a limit, a long freeze is followed by a burst of steps that can cause the next freeze.

## Common mistakes

- **Reading button presses inside the fixed step.** At 144 FPS many frames have no step at all. A press that only exists in one of those frames is lost. Store it and use it in the next step.
- **Using the frame time inside the fixed step.** One `deltaTime` left over from the old version brings the problem back.
- **Moving the character in the fixed step and the camera in the frame.** The two drift in and out of sync and the character seems to shake.

## What this demo leaves out

The three computers are simulated inside one program, and the video and the demo show 60 pictures per second at most, so you never see the 144 FPS picture itself. There is no interpolation between steps, and no limit on the frame time, because the freeze here is exactly 0.25 s.

The low jump also depends on the order inside `Move`. If you move first and apply gravity after, a low frame rate makes the jump higher instead. Better formulas remove this error for a simple jump, but they do not help with collisions, and a fixed step handles both.

The floor check is deliberately simple. A swept test, which checks the whole path of the step, would catch the fall in the variable version too.

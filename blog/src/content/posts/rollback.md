---
title: Rollback netcode
hook: The opponent's inputs always arrive late. Rollback uses your input at once, guesses theirs, and quietly rewrites the last few frames when the guess was wrong.
date: 2026-12-11
episode: 3
field: network
level: 3
tags: [network, netcode, determinism, fighting-games]
draft: true
demo:
  scenario: rollback
  variants:
    - { id: delay, label: "Delay-based" }
    - { id: rollback, label: "Rollback" }
    - { id: rollback_steps, label: "Rollback, step by step" }
  initial: rollback
  poster: /posters/rollback.png
  manualHint: "Arrows or A/D walk. Space, X or K jumps. Z or J punches. The opponent follows a fixed script."
numbers:
  - { label: "Network delay", value: "6 frames one way (100 ms at 60 fps)" }
  - { label: "Input delay, delay-based", value: "6 frames on every press" }
  - { label: "Input delay, rollback", value: "0 frames" }
  - { label: "Frames redone per wrong guess", value: "6 (equal to the delay)" }
  - { label: "Saved state", value: "one 52-byte struct per frame, 256 frames kept" }
  - { label: "Guess", value: "the opponent repeats their last known input" }
  - { label: "Guesses right in the scripted demo", value: "about 98% over the 9-second script (9 wrong out of 534)" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Rollback/RollbackNet.cs
    from: 120
    to: 160
    notes:
      - lines: [121, 128]
        text: "One normal frame. Before stepping, the state is copied into a ring buffer and the remote input that was used (real or guessed) is written down. With localDelay above zero this same function is delay-based netcode: my input is stored a few frames ahead instead of at the current frame."
      - lines: [131, 143]
        text: "A real remote input arrives. If it is for a frame that has not been simulated yet, nothing was guessed. Otherwise it is compared with what that frame was simulated with. Only a mismatch costs anything."
      - lines: [146, 157]
        text: "The rollback itself. Load the state saved at the start of the wrong frame, then run the ordinary step function for every frame up to the present. Each replayed frame is saved again, because a later input can still prove it wrong."
      - lines: [160, 160]
        text: "The guess. Frames at or before Confirmed use the real input. Later frames assume the opponent keeps doing what they did last."
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Rollback/RollbackNet.cs
    from: 22
    to: 47
    notes:
      - lines: [39, 47]
        text: "The whole game is one function from (state, two inputs) to the next state. It reads no clock, no random numbers and nothing outside its arguments. Replaying a frame only gives the same answer because of that."
interview:
  - q: "What does a game need before rollback netcode can work at all?"
    a: "Three things. First, a deterministic simulation: the same state and the same inputs must produce the same next state on every machine and on every replay, so no wall-clock time, no unseeded random numbers, no iteration over unordered containers, and care with floating point across platforms. Second, the ability to save and restore the complete simulation state cheaply, every frame. Third, a simulation step that is fast enough to run many times in one frame, because a rollback of N frames costs N extra steps on top of the normal one. Rendering, sound and effects must be kept outside the simulation so they are not replayed."
  - q: "Compare delay-based and rollback netcode. When would you still choose input delay?"
    a: "Delay-based netcode holds the local input back until the remote input for the same frame has arrived. It never shows anything wrong, but every action responds late, and when a packet is late the whole game has to stall. Rollback applies local input at once and predicts the remote input, so controls feel the same as offline; the cost is CPU time for re-simulation and visible corrections when a prediction was wrong. Input delay is still useful in small amounts. Most rollback games add one to three frames of fixed delay, because each frame of delay removes one frame of rollback, which makes corrections shorter (and, once the delay covers the whole lag, removes them). Pure delay also remains reasonable when the simulation is too expensive to re-run or cannot be made deterministic."
  - q: "A punch sound played, then a rollback showed the punch never happened. How do you handle effects during rollback?"
    a: "Keep effects out of the simulated state and treat them as events the simulation reports. During re-simulation, do not play anything; instead compare the events produced by the replay with the ones already played. An event that appears in both keeps playing. An event that only the old timeline had is cancelled or faded out quickly. A new event is started, ideally skipped ahead by the number of frames it is late. Many games also delay risky feedback, such as a round-ending announcement, until the frame is confirmed, meaning the real remote input for it has arrived."
sources:
  - title: "8 Frames in 16ms: Rollback Networking in Mortal Kombat and Injustice 2"
    by: Michael Stallone (NetherRealm Studios)
    year: 2018
    url: https://www.youtube.com/watch?v=7jb0FOcImdg
    note: "GDC 2018. How a shipped fighting game was moved from delay-based netcode to rollback, and what it took to re-simulate several frames inside one."
  - title: "GGPO (Good Game Peace Out)"
    by: Tony Cannon
    year: 2019
    url: https://github.com/pond3r/ggpo
    note: "The rollback library that made the approach well known in fighting games. Open source under the MIT license since 2019. The save, load and advance callbacks in its API are the same three pieces this demo uses."
---

## What it is

Two players in an online match each run their own copy of the game. Only button presses travel over the network, and they take time to arrive. In this demo that time is 6 frames, which is 100 ms at 60 frames per second.

So on any frame, you know your own input, but the newest opponent input you have is 6 frames old. There are two ways to deal with that.

**Delay-based netcode** waits. Your own input is held back by the same 6 frames, so that by the time a frame is simulated both inputs are known. Nothing on screen is ever wrong, but every press responds 6 frames late.

**Rollback netcode** does not wait. Your input is used on the frame you press. For the opponent, the game guesses that they are still doing what they did last. When the real input arrives and the guess was right, nothing happens. When it was wrong, the game loads the state it saved at that frame, replays every frame since then with the corrected input, and shows the result. All of that happens inside one frame.

## Try it

The screen in the demo is your copy of the match. You are the orange fighter.

- The **dots on the wire** are the opponent's inputs on their way to you. A large yellow dot means a button is held.
- The **row of cells** is the last 14 frames. Teal means the frame was simulated with the opponent's real input. Yellow with a question mark means it was simulated with a guess.
- The two lamps show **when you press** and **when the game uses the press**.

Start with **Delay-based** and jump. The second lamp lights 6 frames after the first, and you can feel it.

Switch to **Rollback** and jump again: both lamps light together. Now watch the opponent. When they start a jump or a walk, they appear a short way into the move instead of at its start. That snap is the rollback, and the outline shows where the guess had put them.

**Rollback, step by step** pauses the game on every wrong guess and plays the repair slowly: the wrong frame turns red, the cursor walks back, and the frames turn green as they are replayed. In the real thing this takes no time at all.

## How it works

1. **Save every frame.** Before each step, copy the whole game state into a ring buffer. Here the state is a small struct, so saving is one assignment.
2. **Guess the missing input.** For frames whose real remote input has not arrived, reuse the last input that did. Write down what you used.
3. **Compare on arrival.** When the real input for a frame arrives, compare it with what that frame was simulated with. Equal means the frame was already correct.
4. **Rewind and replay.** On a mismatch, load the saved state from that frame and run the normal step function forward to the present. Then carry on as usual.

The guess is right most of the time for a simple reason: a button is held for many frames, and an idle player stays idle for many frames. Guesses only fail on the frames where the opponent changes what they are doing.

## The rule that makes it possible

Replaying a frame must give the same result every time, on both machines. That means the step function may only depend on the state and the two inputs.

- No wall-clock time and no frame-time deltas inside the simulation.
- Random numbers come from a seed that is part of the saved state.
- Nothing may be left out of the saved state. A forgotten timer or cooldown will slowly pull the two machines apart.
- Floating-point results must match across the machines that play together. Many fighting games use fixed-point math to be safe.

## What it costs

- **CPU.** A wrong guess with 6 frames of lag means 7 steps of the simulation in one frame instead of 1. The simulation has to be cheap enough for the worst case.
- **Memory.** One saved state per frame for as far back as you are willing to roll back.
- **Visible corrections.** The opponent snaps to where they really are. More lag means more frames redone and a bigger snap. Compare 6 and 12 frames in the video.
- **Things that already happened.** A hit you saw can be undone, and a hit you did not see can already have landed. In the scripted demo the opponent's punch arrives after its hit frame has passed, so you are knocked back the instant you learn about it.

## Common mistakes

- **Rolling back effects.** Sounds and particles are not part of the simulation. Replaying them makes them stutter or play twice.
- **Guessing "no input".** If the opponent was walking, guessing that they stopped is wrong on almost every frame. Repeat the last input instead.
- **Unlimited rollback.** Past some distance the correction looks worse than a short pause. Real games cap the number of frames and stall when the cap is reached.
- **Checking only the newest input.** Every late input has to be compared with the guess for its own frame, in order.

## What this demo leaves out

- **A second machine.** Only one player's copy is simulated. The opponent is a fixed input script that is delivered late, so the network never loses or reorders anything.
- **Packet loss and jitter.** Real implementations send the last several inputs in every packet and deal with packets that arrive out of order.
- **Input delay mixed with rollback.** Most games use both: a few frames of fixed delay and rollback for the rest.
- **Time sync.** If one machine runs ahead of the other, it has to slow down slightly so that both sides roll back by a similar amount.
- **Effects.** There is no sound or particle handling here, so the hard problem of cancelling effects from a wrong timeline does not appear.
- **Desync detection.** Shipping games compare checksums of confirmed frames to catch a simulation that was not deterministic after all.

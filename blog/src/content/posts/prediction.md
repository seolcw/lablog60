---
title: Client-Side Prediction
hook: The server decides where you are, and its answer is a round trip away. So the client moves you now and settles up with the server later.
date: 2026-12-15
episode: 7
field: network
level: 2
tags: [netcode, multiplayer, prediction, reconciliation]
draft: false
youtubeId: MKTK_aty_Ls
demo:
  scenario: prediction
  variants:
    - { id: before, label: "Off" }
    - { id: after, label: "Predict" }
    - { id: norecon, label: "No replay" }
    - { id: shove, label: "Shove" }
  initial: after
  poster: /posters/prediction.png
  manualHint: "Left and right arrow keys, or A/D, to walk."
numbers:
  - { label: "Simulated delay", value: "6 ticks (100 ms) each way, so a 200 ms ping" }
  - { label: "Server updates", value: "one state every 3 ticks (20 per second)" }
  - { label: "Key press to screen, no prediction", value: "12 ticks = 200 ms (up to 14 ticks when the press falls between two server updates)" }
  - { label: "Key press to screen, prediction", value: "0 ticks: the same tick as the key press" }
  - { label: "At a 500 ms ping (15 ticks each way)", value: "30 ticks = 500 ms without prediction, still 0 with it" }
  - { label: "Runner", value: "3 units per second (0.05 units per tick)" }
  - { label: "Shove", value: "the server moves the runner 0.8 units; the client finds out 6 ticks later" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Prediction/PredictionNet.cs
    from: 30
    to: 110
    notes:
      - lines: [34, 35]
        text: "The movement rule. The client and the server both call this one function. Prediction only works because both sides compute the same result from the same input."
      - lines: [72, 76]
        text: "The client numbers every input and sends it. With prediction on, it also applies the input right away. With reconciliation on, it keeps the input in `pending` until the server has confirmed it."
      - lines: [78, 86]
        text: "The server applies inputs as they arrive, `Lag` ticks late, and remembers the number of the last one. Every `SendEvery` ticks it sends back its position together with that number."
      - lines: [99, 108]
        text: "Reconciliation. The server's position is the truth, but it is old: it does not include the inputs still on the wire. So the client takes it, drops the inputs the server has confirmed, and replays the rest on top. When nothing unexpected happened, the result is exactly where the client already stood."
      - lines: [102, 103]
        text: "Without the replay, the first line alone throws away every input the server has not seen yet. That is the No replay mode. While the input holds steady the loss is hidden, because the server moved as far as the client predicted in the meantime. Every time the input changes (start, stop, turn), the old states undo the change for a full round trip."
interview:
  - q: "What is client-side prediction and why is it needed?"
    a: "With an authoritative server the client sends inputs and the server decides the result, so the answer to a key press comes back a full round trip later. At a 200 ms ping the character starts moving 200 ms after the key, which feels broken. With prediction the client runs the same movement code on its own input immediately and shows that result, while still sending the input to the server. The server stays the authority: the client's result is only a guess, and it is replaced by the server's state when that arrives. It works because movement is deterministic enough that the guess is almost always right."
  - q: "Why is prediction alone not enough? What does reconciliation do?"
    a: "The state the server sends is old by the time it arrives. It contains the inputs the server had processed when it sent the message, not the ones the client has applied since. The state itself is one trip old, and counted in your own inputs it is a full round trip behind. If the client simply overwrites its position with that state, every change of input (start, stop, turn) is undone for a round trip: the character steps forward and is snapped back, again and again, until the server has caught up. While the input holds steady there is no snapping, but the character has lost its head start and trails as if there were no prediction. Reconciliation fixes this with sequence numbers. Each input has a number, the server's state says which input it applied last, and the client keeps the unconfirmed inputs in a list. On each server state the client resets to the server's position, discards confirmed inputs, and re-applies the rest. If the server agreed, the client ends up exactly where it was and nothing visible happens."
  - q: "When does the prediction go wrong, and what do you do about it?"
    a: "When the server knows something the client did not: another player pushed you, you were stunned, a door closed, or the simulation is not fully deterministic. After reconciliation the client's position is then different from what it had predicted, and the character visibly snaps. Games hide this by blending toward the corrected position over a few frames instead of teleporting. They also avoid predicting things that are hard to take back, such as a death or a kill, and wait for the server for those. Prediction of this kind is normally used only for your own character. Other players are shown from old server states, which is a separate problem solved with interpolation and lag compensation."
sources:
  - title: "Fast-Paced Multiplayer (Part II): Client-Side Prediction and Server Reconciliation"
    by: Gabriel Gambetta
    url: https://www.gabrielgambetta.com/client-side-prediction-server-reconciliation.html
    note: "The standard introduction. It walks through the delay with an authoritative server, predicting the result of your own input, and why the old server state needs sequence numbers and replay. Part I of the series explains why the server is the authority in the first place."
---

## What it is

In most online games the server is the authority. Your game sends your key presses to it, the server moves your character, and it sends the result back. That stops a modified client from simply claiming a position. It also means the result of a key press is a round trip away.

At a 200 ms ping, a client that only shows what the server says moves your character 200 ms after you press the key.

Client-side prediction removes that wait. The client runs the same movement code on your input right away and shows the result. The input still goes to the server, and the server still has the last word. Most of the time the server's answer is the same as the client's guess, so nothing changes on screen.

## Try it

Switch between **Off** (no prediction) and **Predict**. The scripted runner takes a short step right, one left, a long walk each way, then zigzags. The lit key caps show when the key is actually down.

The yellow brackets are the server's copy of the runner. The panel shows the wire: yellow squares are inputs on their way to the server, white squares are states coming back. Small grey dots are ticks with no key down. The counter shows how long the last key press took to reach the screen.

Then try **No replay**: prediction without reconciliation. Every time the input changes, the server's old states snap the runner back for a round trip (the brackets turn red and read CORRECTED). It shows best in the zigzag at the end. During a steady walk nothing snaps, but the runner trails the server's copy. **Shove** shows the one case where a correction is right: the server moves the runner and the client could not have known.

Take over with the keyboard and tap a key in Off. You let go before anything moves.

## How it works

One client and one server run in the same 60 Hz tick. Two queues hold every message for 6 ticks, so the simulated ping is 200 ms.

Each tick the client numbers the current input and sends it. With prediction on, it also applies that input to its own position and keeps it in a list of inputs the server has not confirmed.

The server applies inputs as they arrive and remembers the number of the last one. Every 3 ticks it sends its position and that number.

When a state arrives, the client takes the server's position. That position is old: it does not include the inputs that were still travelling. So the client drops the confirmed inputs from its list and replays the rest on top of the server's position. Both sides use the same `Step` function with the same inputs in the same order, so the replay lands exactly where the prediction already was.

## Tuning notes

- The delay without prediction is the full round trip (plus up to one server update interval), and it grows with the ping: 200 ms at a 200 ms ping, 500 ms at 500. With prediction it stays at zero for your own movement.
- The pending list grows with the ping. At 200 ms it holds about 12 inputs, and every server state replays all of them. Keep the movement step cheap.
- The server here sends 20 states per second. With prediction and reconciliation the rate does not change what you see for your own character. Without prediction it is the rate at which your character moves.
- Number the inputs. Matching states to inputs by time does not work once packets are lost or reordered.

## Common mistakes

- **Predicting without reconciling.** Each server state discards the inputs it has not seen, so every start, stop and turn is snapped back for a round trip. This is the No replay mode.
- **Different movement code on the client and the server.** Any difference, including frame-rate dependent steps, makes the two drift apart, and the character is corrected constantly. Use a fixed step and shared code.
- **Teleporting on a correction.** When the server really disagrees, blend toward the new position over a few frames.
- **Predicting everything.** Results that cannot be taken back cleanly, such as a death, should wait for the server.

## What this demo leaves out

There is one player and no packet loss, so the prediction is never wrong except for the scripted shove. The correction teleports instead of blending. No-prediction mode shows the server's states as they arrive, 20 per second, with no interpolation, which is why it also looks steppy. Other players, who cannot be predicted this way, are the subject of the later parts of Gambetta's series (entity interpolation and lag compensation).

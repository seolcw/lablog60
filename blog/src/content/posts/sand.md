---
title: Falling Sand
hook: Every pixel in the tank follows one tiny rule. The rules are easy. The order you run them in is where the bugs hide.
date: 2026-12-22
episode: 13
field: procedural
level: 2
tags: [falling-sand, cellular-automata, simulation, update-order]
draft: false
youtubeId: IX55CD8klkA
demo:
  scenario: sand
  variants:
    - { id: before, label: "Top down" }
    - { id: after, label: "Bottom up" }
    - { id: ltr, label: "No flip" }
  initial: before
  poster: /posters/sand.png
  overlayLabel: Counters
  manualHint: "Left and right (or A and D) move the spout. Space pours sand, Z pours water, Up drops fire, Down drops wood."
numbers:
  - { label: "Grid", value: "128 × 150 cells, one tick every 1/60 s" }
  - { label: "Longest fall of one grain in one tick, top-down scan", value: "149 cells: the whole tank" }
  - { label: "The same, bottom-up scan", value: "1 cell" }
  - { label: "Water: cells it may flow sideways per tick", value: "5 (the video compares 1 and 8)" }
  - { label: "Longest sideways run of one water cell in one tick, left-to-right scan", value: "up to 30 cells (the rule allows 5)" }
  - { label: "Fire: life of one flame", value: "14 to 33 ticks" }
  - { label: "Burning wood: chance to light a wooden neighbor", value: "1.2% per neighbor per tick (a loose flame: 5%)" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Sand/SandWorld.cs
    from: 84
    to: 115
    notes:
      - lines: [106, 111]
        text: "The scan. With `BottomUp`, row 0 (the floor) goes first, so a grain that falls lands in a row that was already scanned and is not seen again this tick. `Flip` runs every other tick from right to left."
      - lines: [112, 113]
        text: "A cell that already moved this tick is skipped. Falling needs nothing more than the bottom-up order, but flames and smoke move up and water moves sideways, into cells the scan has not reached yet."
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Sand/SandWorld.cs
    from: 134
    to: 161
    notes:
      - lines: [136, 139]
        text: "Sand: down, else down to one side, else down to the other side. Water and smoke count as free space, so sand sinks through water."
      - lines: [150, 160]
        text: "Water: the same three tries, then flow sideways as far as `Spread` cells. The first side is picked at random each time."
interview:
  - q: "Why does a falling-sand simulation scan the grid from the bottom up?"
    a: "Each cell is updated in place. If you scan from the top, a grain that moves down one row lands in a row you have not scanned yet, so the scan meets it again and moves it again. It falls through the whole world in one tick, and grains stacked above it have to wait because the cell below them was still full when they were checked. Scanning from the bottom means a falling grain always lands in a row that is already done."
  - q: "Bottom-up fixes falling. What about things that move up or sideways?"
    a: "Smoke and fire move up, into rows the bottom-up scan has not reached, and water moves along the row it is on. So either mark each cell when it moves and skip it for the rest of the tick, or use two buffers. I mark it with the tick number, so nothing has to be cleared. To keep sideways movement fair, the scan direction flips every tick and the first side a cell tries is random."
  - q: "How would you make this run on a world much bigger than one screen?"
    a: "Split the world into chunks and only update chunks where something changed, with a dirty rectangle per chunk. To use several threads, update every other chunk in a checkerboard pattern over a few passes, so two threads never write to the same cells at the same time. That is how Noita describes its engine."
sources:
  - title: "Exploring the Tech and Design of 'Noita'"
    by: Petri Purho (Nolla Games), GDC 2019 Independent Games Summit
    year: 2019
    url: https://gdcvault.com/play/1025695/Exploring-the-Tech-and-Design
    note: "The talk about Noita's falling-sand engine. I checked the session page; the talk is also free on the GDC YouTube channel (youtube.com/watch?v=prXuyMCgbTc). I did not take anything from its video or slides."
  - title: "Noita: a Game Based on Falling Sand Simulation"
    by: Nolla Games, interviewed by 80 Level
    year: 2019
    url: https://80.lv/articles/noita-a-game-based-on-falling-sand-simulation/
    note: "Where the developers say the world has to be updated from the bottom up, and describe liquids, fire, gas, chunks and dirty rects. The tank, the rules' numbers and the code here are my own."
---

## What it is

A **falling-sand** world is a grid where every cell is one grain of something: sand, water, wood, fire, smoke. There are no physics bodies and no particles. Every tick, each cell looks at the cells right next to it and follows one small rule.

- **Sand** falls. If the cell below is full, it slides down to one side.
- **Water** does the same, then flows sideways.
- **Fire** rises, flickers, burns the wood it touches and dies into smoke. Water puts it out.
- **Wood** stays put until it catches fire.

That is the whole game. Everything else in the tank is what comes out when thousands of cells follow those rules at once.

## Try it

**Top down** scans the grid from the top row to the floor, and lets a cell move again after it moved (no other checks). Watch the spouts: the sand never falls. It appears on the floor, because a grain that moved down one row is met again by the scan on the next row, and again, until it lands. The counter shows the longest fall of a single grain in one tick.

**Bottom up** scans from the floor up, flips the direction every tick, and moves each cell at most once. Now the sand falls one cell per tick, as it should.

**No flip** keeps the bottom-up scan, but always runs each row from left to right and lets a cell move again after it moved. Sand is fine. Water is not. A cell that flows right lands in a column the scan has not reached yet, so it is met again and flows again: the counter shows the longest sideways run of one cell in one tick. And a cell that flows left leaves a gap that its neighbor, scanned right after it, fills at once, so a whole row can shift in a single pass. The pool slides to one side instead of spreading evenly.

Choose "Play it yourself" to pour your own: Left and Right (or A and D) move the spout, Space pours sand, Z pours water, Up drops fire and Down drops wood.

## Why the order matters

The cells are updated **in place**: when a grain moves, the grid changes at once, and the rest of the scan sees the new grid.

Scan from the top, and a grain that falls from row 80 to row 79 is scanned again when the loop reaches row 79. It falls again. In one tick it can cross the whole tank: 149 cells in this demo. The grains stacked above it don't move at all, because when they were checked the cell below them was still full. So only the bottom grain of each stack falls, all the way, in one tick.

Scan from the bottom, and a grain that falls lands in a row that is already done. It moves one cell per tick, and a whole block falls together.

Two smaller rules make the rest fair:

- Things that move **up** (fire, smoke) or **sideways** (water) still reach cells that the scan has not seen yet. Each cell stores the tick in which it last moved, and is skipped if that is the current tick.
- A row scanned always from left to right has the same problem sideways: water that flows right is met again, and gaps opened on the left are filled in the same pass. Flip the scan direction every tick, and let each cell pick the side it tries first at random.

## Tuning notes

- **Water spread** is the number of cells water may flow sideways in one tick. At 1 a poured block piles up like jelly and takes seconds to settle. At 8 it is flat almost at once. This demo uses 5.
- Flames live 14 to 33 ticks. Shorter and they barely leave the burner; longer and the tank fills with fire.
- Fire uses only three colors: pale yellow, yellow and red, picked by how much life a flame has left.

## What this demo leaves out

Noita's world is far bigger than one screen. It splits the world into 64 × 64 chunks, updates only the part of each chunk that changed, and runs chunks on several threads in a checkerboard pattern. It also turns groups of pixels into rigid bodies that can tumble and break. None of that is here: this tank is one small grid on one thread.

Real materials also have density (oil floats on water), temperature and pressure. Here only sand sinks through water.

The random side choice uses a fixed seed, so the recording and the demo play the same tank every time.

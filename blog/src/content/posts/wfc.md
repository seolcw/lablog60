---
title: A Village That Builds Itself
hook: Nobody placed these houses. Every empty cell starts with all 19 tiles, and the village appears by crossing out the ones that can't fit.
date: 2026-12-25
episode: 16
field: procedural
level: 2
tags: [wave-function-collapse, constraint-propagation, tilemaps, procedural-generation]
draft: false
youtubeId: MQ3AfikpCVs
demo:
  scenario: wfc
  variants:
    - { id: before, label: "Random" }
    - { id: after, label: "WFC" }
    - { id: nospread, label: "No spread" }
  initial: after
  poster: /posters/wfc.png
  overlayLabel: Counters
  manualHint: "Press Space (Jump) to build a new village with the next seed. Counters shows how many tiles each open cell can still be."
numbers:
  - { label: "Plot", value: "10 × 14 = 140 cells" }
  - { label: "Tiles", value: "19: grass, tree, sand, water, 11 roads, 4 houses" }
  - { label: "Speed in the demo", value: "1 tile every 2 frames (30 per second)" }
  - { label: "WFC, 200 seeds", value: "200 finished on the first try" }
  - { label: "No spread + any cell, 200 seeds", value: "178 hit a dead end on the first try (after about 70 tiles on average)" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Wfc/WfcGrid.cs
    from: 93
    to: 176
    notes:
      - lines: [96, 102]
        text: "The whole loop: pick a cell, collapse it, propagate. If propagation empties a cell, that's a contradiction and the caller starts over."
      - lines: [107, 119]
        text: "Pick the open cell with the fewest tiles left. Ties are broken at random, with a fair pick among all tied cells. The original uses weighted Shannon entropy instead of a plain count."
      - lines: [141, 158]
        text: "Propagation with a stack. A neighbor that lost tiles goes on the stack, so its own neighbors are checked too. The \"No spread\" button turns off the push on line 154, and also picks any open cell instead of the fewest."
      - lines: [161, 176]
        text: "A tile survives in the neighbor only if at least one tile still left in this cell can sit next to it."
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Wfc/WfcTiles.cs
    from: 22
    to: 73
    notes:
      - lines: [35, 42]
        text: "The only rule: which edges may touch. A door must face a road, so every house ends up on a street."
interview:
  - q: "Explain Wave Function Collapse in thirty seconds."
    a: "It is constraint solving used as procedural generation. Every cell starts with the full set of tiles. Each step picks the most constrained open cell (lowest weighted entropy in the original, fewest options in a simple version), collapses it to one tile chosen by weight, and propagates: neighbors drop tiles that can't sit next to what is left, until nothing changes. When every cell has one tile you are done. When a cell has none, it's a contradiction: restart or backtrack."
  - q: "Why collapse the cell with the fewest options first?"
    a: "That cell is the closest to running out. Deciding it early lets its constraints spread, so the rest of the map adapts to it. Filling relaxed cells first tends to box the tight ones in until nothing fits. It's the same reason you fill a sudoku cell with one candidate first. In this demo, dropping both this rule and the spreading led to a dead end in 178 of 200 runs; with this forgiving tileset, keeping either one alone was enough."
  - q: "What breaks when you use WFC for a big map or at runtime, and what do you do about it?"
    a: "Cost and contradictions. Propagation grows with cells times tiles, and the chance of at least one contradiction grows with the map, so restarting from scratch gets expensive. Common fixes: AC-4 style propagation that keeps support counts, generating in chunks with fixed borders, limited backtracking, pinning important cells (roads, coastlines) in advance so WFC only fills the details, and designing the tileset so it rarely blocks."
sources:
  - title: "WaveFunctionCollapse"
    by: Maxim Gumin (GitHub repository mxgmn/WaveFunctionCollapse)
    year: 2016
    url: https://github.com/mxgmn/WaveFunctionCollapse
    note: "The algorithm and its name. I read the README: observe the cell with the lowest entropy, collapse it, propagate, and stop on a contradiction. This post uses the simple tiled model with a plain count instead of entropy. The tiles, their rules and all code here are my own; none of the repository's sample tilesets are used."
---

## What it is

Every empty cell of the plot starts with every tile still possible: 19 of them. The algorithm never asks "which tile goes here?" first. It asks "which tiles can't go here?", crosses those out, and lets the village appear from what is left.

Maxim Gumin named it **Wave Function Collapse** after the physics picture: each cell is a superposition of tiles until it is observed.

## Try it

**Random** gives each cell a random tile and ignores the rules. With Counters on, the red dots and the counter show how many edges don't fit: roads that stop in the grass, doors that open onto a field.

**WFC** is the real thing. Watch the numbers: each open cell shows how many tiles it can still be. The cell that just collapsed gets a yellow outline, and the numbers that just dropped turn yellow.

**No spread** picks any open cell and only tells its four neighbors. It runs into a cell where no tile fits (red), and starts over. Press Space to try the next seed.

## The four steps

1. **All tiles everywhere.** Every cell can be any of the 19 tiles.
2. **Collapse.** Pick a cell and keep one of its tiles, chosen at random by weight. Grass and houses are common, four-way crossings are rare.
3. **Propagate.** Its neighbors drop every tile that can't touch it. If a neighbor lost something, its own neighbors check again, and so on.
4. **Fewest first.** The next cell is the one with the fewest tiles left. A cell down to one tile goes right away.

Repeat until every cell has one tile.

The rule itself is tiny: road meets road, a door must face a road, water needs sand or water beside it, grass and sand meet freely. Because a door must face a road, every house in the village sits on a street, and nobody wrote "put houses on streets" anywhere.

## Common mistakes

- **Checking only the neighbors you already placed.** That is "No spread". A cell can look fine locally and still be boxed in two steps away.
- **Scanning row by row with no propagation.** Same problem, and it also makes the map lean in the scan direction.
- **A tileset with no way out.** If some combination of edges has no tile, contradictions follow. Here roads come in every shape with 2, 3 or 4 road sides, so any mix of road and grass edges has a tile.

## What this demo leaves out

The cell is chosen by the plain count of tiles left. Gumin's version uses Shannon entropy weighted by how often each tile appears, plus a little noise to break ties.

On a contradiction the plot starts over. There is no backtracking.

Propagation here re-checks every pair of tiles between two cells (19 × 19). The original keeps counts of supporting tiles (the AC-4 algorithm) and is much faster on big tilesets.

In this tileset, either "fewest first" or "spreading" alone was enough to avoid every dead end in 200 runs. Dropping both is what fails. Harder tilesets fail more, even with full WFC.

Rules alone don't make a coastline or a town square. Real projects pin some cells first and let WFC fill in the rest.

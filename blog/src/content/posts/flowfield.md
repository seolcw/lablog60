---
title: Flow Fields
hook: Five hundred units, five hundred path searches. Or flood the map once from the goal and let everyone read the floor.
date: 2026-12-13
episode: 5
field: ai
level: 2
tags: [pathfinding, crowds, rts]
draft: false
youtubeId: Z3lLmveWtVE
demo:
  scenario: flowfield
  variants:
    - { id: after, label: "Flow field" }
    - { id: before, label: "A* each" }
    - { id: build, label: "Build it" }
    - { id: after_big, label: "1000 units" }
  initial: after
  poster: /posters/flowfield.png
numbers:
  - { label: "Grid", value: "16 x 22 cells, 314 of them reachable" }
  - { label: "Flow field", value: "1 flood, 314 cells settled, the same for 500 or 1000 units" }
  - { label: "A* per unit, 500 units", value: "500 searches, 44,495 cells expanded (about 89 per search)" }
  - { label: "A* per unit, 1000 units", value: "1000 searches, 87,753 cells expanded" }
  - { label: "Search budget in the demo", value: "300 cells per tick: the last of 500 units waits 148 ticks (2.5 s) for its path" }
  - { label: "Step cost", value: "10 straight, 14 diagonal, no cutting wall corners" }
  - { label: "Units", value: "radius 0.07, speed 2.4 units/s, cells are 0.5 units" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/FlowField/FlowField.cs
    from: 61
    to: 97
    notes:
      - lines: [67, 68]
        text: "Take the open cell that is closest to the goal. A cell can sit in the heap more than once; an entry that is longer than what the cell already has is skipped."
      - lines: [73, 81]
        text: "The whole flood. A neighbor is one step further out than the cell we came from. If that beats what it had, write it down and queue it. This is the loop shown in the video."
      - lines: [87, 97]
        text: "Each settled cell points at its lowest neighbor. Because cells are settled nearest first, every lower neighbor already has its final distance."
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/FlowField/CrowdSim.cs
    from: 117
    to: 179
    notes:
      - lines: [132, 140]
        text: "The other side of the comparison: one A* per unit, sharing a budget of cells per tick. A search cannot stop halfway, so one that overruns is paid back on the next ticks."
      - lines: [172, 179]
        text: "All a unit does with a flow field: find the cell under its feet and return that cell's arrow. No per-unit path, no per-unit memory."
interview:
  - q: "When is a flow field the wrong tool?"
    a: "When few units share a goal. One flood touches every reachable cell of the map (or of the sectors on the way), no matter how many units use it. A single unit crossing a big map is cheaper with A*, which only expands cells near its route. Flow fields win when many units go to the same place, because the cost is paid once per goal, not once per unit. Many different goals at the same time mean many fields, in time and in memory, so real games cache them and build them per sector."
  - q: "The map is 2000 by 2000 cells. Flooding all of it for every move order is too slow. What do you do?"
    a: "Split the map into sectors joined by portals, as the Supreme Commander 2 chapter describes. First run A* on the small portal graph to find which sectors the route crosses. Then build flow field tiles only for those sectors, a few per tick, and cache them so the next order through the same portal reuses them. Units far from the goal follow the tile of their own sector toward the next portal."
  - q: "Units following a flow field move in eight directions and look robotic. How do you fix that?"
    a: "Do not use the arrow as the velocity. Treat it as one steering input: blend the arrows of the four nearest cells by position, or steer toward the gradient of the distance field, and mix it with separation from neighbors. Close to the goal, mark cells with a clear line of sight and steer straight at the goal there. The source does exactly this with a line-of-sight pass before the cost pass."
sources:
  - title: "Crowd Pathfinding and Steering Using Flow Field Tiles"
    by: Elijah Emerson
    year: 2013
    url: http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter23_Crowd_Pathfinding_and_Steering_Using_Flow_Field_Tiles.pdf
    note: "Game AI Pro, chapter 23. How Supreme Commander 2 moved large armies: cost fields, integration fields and flow fields built per 10 x 10 sector, with portals between sectors and a line-of-sight pass near the goal."
---

## What it is

A* answers one question: how does *this* unit get to the goal? Ask it for five hundred units and you run five hundred searches, even when all of them are walking to the same spot.

A flow field answers a different question once: from *any* cell, which way is the goal? You flood the map outward from the goal so every cell learns its distance, then make every cell point at its lowest neighbor. After that a unit does no searching at all. It looks up the arrow of the cell it is standing on.

## Try it

Switch between **A\* each** and **Flow field**. Both crowds use the same movement code and head for the same exit. The only difference is how they find the way, and the counters at the top show what that costs.

- **A\* each**: one search per unit, 500 searches, 44,495 cells expanded. The demo lets the path finder visit 300 cells per tick, so requests queue up and the grey units are still waiting for their turn.
- **Flow field**: 1 flood, 314 cells. Everyone moves at once.
- **Build it** runs the flood slowly so you can watch it: the exit first, then the distances spreading out (yellow is near, blue is far), then the arrows, then the crowd.
- **1000 units** doubles the crowd. The flow field still costs 314 cells.

## How it works

1. **Start at the goal.** The exit cells get distance zero and go into a priority queue.
2. **Flood outward.** Take the cell with the lowest distance. Each open neighbor is one step further: 10 for a straight step, 14 for a diagonal. If that is lower than what the neighbor had, store it and queue the neighbor. This is Dijkstra's algorithm run backwards from the goal.
3. **Point downhill.** Every cell stores the direction of its lowest neighbor. That grid of arrows is the flow field.
4. **Follow.** Each tick a unit reads the arrow under its feet and steers along it. Separation between units and sliding along walls are the same code in both modes.

Diagonal steps are refused when they would cut a wall corner, so an arrow never points a unit through one.

## Tuning notes

The comparison counts cells, not milliseconds, because a count is the same on every machine. Per-unit A* expanded about 89 cells per search on this small map; on a real RTS map each search is far larger.

The budget of 300 cells per tick is this demo's value, chosen so the queue is visible. A real game would afford more per frame, but the shape is the same: per-unit searches add up with the crowd, and something has to wait.

## Common mistakes

- **Using the arrow as the velocity.** Movement snaps to eight directions. Blend neighboring arrows or steer toward them.
- **Letting diagonals cut corners.** Units get pushed into wall corners and stick.
- **Rebuilding the field every frame.** Rebuild when the goal or the walls change.
- **One field for the whole huge map.** The flood is paid for every reachable cell. Build it per sector, only along the route.

## What this demo leaves out

The source builds flow fields in 10 x 10 **tiles** connected by portals, runs A* over the portal graph first, and caches tiles between orders. This demo floods one small grid in one piece. It also has no line-of-sight pass near the goal, no varying terrain cost (every open cell costs the same), and it floods with eight neighbors where the source uses four plus line of sight. Units pick the arrow of a single cell without blending.

The A* side is deliberately naive: one independent search per unit. Real games soften that too, by sharing paths inside a group or searching a coarser graph. The comparison shows why they have to.

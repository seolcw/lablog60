---
title: A* Search
hook: One path across the reef is 37 steps long. The search behind it can look at 1,143 tiles, or at 184.
date: 2026-12-18
episode: 10
field: ai
level: 2
tags: [pathfinding, a-star, dijkstra, heuristics, grid]
draft: false
youtubeId: u1_P1LlrfzA
demo:
  scenario: astar
  variants:
    - { id: before, label: "Dijkstra" }
    - { id: after, label: "A*" }
    - { id: greedy, label: "Greedy" }
  initial: before
  poster: /posters/astar.png
  overlayLabel: Counters
  manualHint: "Arrow keys or WASD move the pearl. The search runs again after every move."
numbers:
  - { label: "Map", value: "36 x 42 tiles, 1,264 of them reachable" }
  - { label: "Movement", value: "4 directions, every step costs 1" }
  - { label: "Dijkstra (steps only)", value: "1,143 tiles checked, path of 37 steps" }
  - { label: "A* (steps + guess)", value: "184 tiles checked, path of 37 steps" }
  - { label: "Greedy (guess only)", value: "135 tiles checked, path of 55 steps" }
  - { label: "A* with the guess doubled (video only)", value: "173 tiles checked, path of 55 steps" }
  - { label: "Guess", value: "columns + rows to the pearl, walls ignored" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/AStar/PathSearch.cs
    from: 51
    to: 118
    notes:
      - lines: [52, 53]
        text: "The guess (the heuristic): how many steps would be left if there were no walls. Walls can only make the real way longer, so this number is never too high. `GuessTimes` is 1 except in the one shot of the video that doubles the guess."
      - lines: [57, 60]
        text: "The whole difference between the three searches. Steps only is Dijkstra's algorithm, steps plus guess is A*, guess only is greedy best-first search."
      - lines: [84, 87]
        text: "Take the waiting tile with the lowest total. This is the moment a tile lights up and the counter goes up by one."
      - lines: [88, 94]
        text: "Stop when the goal is taken out of the queue, not when it is first seen, then follow `cameFrom` back to the start."
      - lines: [116, 117]
        text: "Many tiles share the same total. Taking the one closest to the goal first keeps A* from checking all of them. All three searches use the same rule."
interview:
  - q: "How does A* differ from Dijkstra's algorithm?"
    a: "Only in the priority. Dijkstra orders the open tiles by the cost from the start. A* orders them by that cost plus an estimate of the cost that is left, so tiles that lead away from the goal sink in the queue and usually never get checked. With an estimate of zero, A* is Dijkstra."
  - q: "When does A* guarantee the shortest path?"
    a: "When the estimate is never larger than the real remaining cost, which is called admissible. If closed tiles are never opened again, as in this code, the estimate should also be consistent: it may not drop by more than the cost of the step. Manhattan distance on a 4-way grid with step cost 1 satisfies both. With diagonal moves it overestimates, so you would switch to octile distance."
  - q: "Your game has hundreds of units and A* is too slow. What do you try?"
    a: "First make the graph smaller: a navmesh or a coarse grid of regions instead of tiny cells. Then spread searches over several frames and reuse paths. If many units share one goal, one flow field from that goal replaces all the searches. If slightly longer paths are fine, multiply the guess by a factor above 1: the path is at most that factor longer than the best one, and fewer tiles are usually checked."
sources:
  - title: "Introduction to the A* Algorithm"
    by: Amit Patel, Red Blob Games
    year: 2014
    url: https://www.redblobgames.com/pathfinding/a-star/introduction.html
    note: "Builds A* step by step from breadth first search, Dijkstra's algorithm and greedy best-first search, and explains why the heuristic must not overestimate. The reef, the code and all numbers on this page are from my own demo."
---

## What it is

A diver wants to walk to a pearl. The shortest way is 37 steps. To be sure of that, the game has to look at tiles that are not on the way. The question is how many.

**A\*** (say "A star") is the standard answer in games. It finds the same shortest path as a plain search, and it checks far fewer tiles because it leans toward the goal.

## Try it

Every tile the search checks lights up. The newest ones are white.

**Dijkstra** knows only how many steps it took to reach a tile. It always continues from the lowest number, so the light spreads like a ripple, also away from the pearl. 1,143 tiles.

**A\*** adds a guess to each tile and checks 184. The path is just as short. Watch the bay under the long reef: the guess says the pearl is close, so the search fills the bay before it goes around.

**Greedy** trusts only the guess. It checks even fewer tiles, 135, but the path has 55 steps. It never asks how long the way has become.

Dijkstra and A* may draw different shapes. On a grid there are often many paths with the same number of steps, and each search finds one of them.

Choose "Play it yourself" and move the pearl with the arrow keys. Put it on the open sand just below the diver and A* runs almost straight to it. Put it behind a reef and the light has to spread.

## How it works

The search keeps a list of tiles it has seen but not checked yet. In each round it takes the one with the lowest total, marks it as checked and adds its neighbors. What changes between the three versions is the total:

- steps so far: Dijkstra's algorithm
- steps so far + guess of the steps left: A*
- guess only: greedy best-first search

The guess here is the number of columns plus the number of rows to the pearl. It ignores walls on purpose, because it has to be cheap.

Next to the start, a step toward the pearl gives 1 + 36 = 37. A step away gives 1 + 38 = 39. The shortest path is 37 steps long, so a tile with a total of 39 can't be on a path that short, and A* never gets to it.

## Why the guess must not be too high

If the guess is too high for the tiles on the best path, they sink in the queue and a worse path can reach the goal first. In this demo, doubling the guess is enough: A* then comes back with the 55-step path.

If the guess is never higher than the real distance, a shortest path can't be pushed behind a longer one. This code also never reopens a checked tile, so it needs a second property: one step may not lower the guess by more than that step costs. Columns plus rows has both.

A guess of zero is also never too high. That is Dijkstra's algorithm: correct, but with no sense of direction. A good guess is as large as possible without going over.

## Tuning notes

- Match the guess to the movement. 4 directions: columns + rows. 8 directions: octile distance. Free movement: straight-line distance.
- If tiles have different costs, scale the guess by the cheapest step.
- Break ties toward the goal. On open ground a lot of tiles share the same total, and without a rule A* may check all of them.

## Common mistakes

- **Stopping as soon as the goal is seen.** With different step costs, a cheaper way may still be waiting in the queue.
- **Using columns + rows with diagonal movement.** The guess becomes too high and paths stop being the shortest.
- **Searching for a goal that can't be reached.** A* then checks everything it can reach. Test for that first, for example with region numbers.

## What this demo leaves out

Every step costs 1 here, so Dijkstra's algorithm behaves like breadth first search. Its real strength is maps with different costs.

How much A* saves depends on the map. Six times fewer tiles is the result on this reef, not a rule. In a maze full of dead ends the two get much closer.

The counter shows tiles taken from the queue, not milliseconds. Each A* tile costs a little more work, because the guess has to be computed. The search is also slowed down on purpose so you can watch it. In the demo all three run at the same speed. The video shows some of them slower than others, so compare the counters there, not the time.

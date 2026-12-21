---
title: Boids
hook: Four hundred birds turn as one shape, and none of them is in charge. Each one follows three simple rules about its neighbors.
date: 2026-12-23
episode: 14
field: ai
level: 2
tags: [boids, flocking, steering-behaviors, spatial-grid, emergence]
draft: false
youtubeId: Q2WrFLwbDQc
demo:
  scenario: boids
  variants:
    - { id: before, label: "No rules" }
    - { id: separation, label: "Rule 1" }
    - { id: alignment, label: "Rules 1+2" }
    - { id: after, label: "All 3 rules" }
  initial: before
  poster: /posters/boids.png
  overlayLabel: Counter
numbers:
  - { label: "Birds", value: "400" }
  - { label: "Neighborhood", value: "4 m around the bird, minus a blind spot behind it (anything more than 120° off the flight direction)" }
  - { label: "Rule weights", value: "separation 1, alignment 4, cohesion 4" }
  - { label: "Speed", value: "4.5 to 7.5 m/s, steering force at most 14 m/s²" }
  - { label: "Biggest flock (birds closer than 2 m count as linked)", value: "about 8 to 20 of 400 with no rules, 400 of 400 with all three" }
  - { label: "Distance checks per tick with the grid", value: "about 58,000 to 91,000 in a tight flock, about 11,000 to 14,000 when the birds are spread out. Testing every pair: 159,600" }
  - { label: "Circle in the video's extremes", value: "1 m (no flock forms) and 15 m (one stiff ball, every pair gets checked)" }
code:
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Boids/Flock.cs
    from: 86
    to: 175
    notes:
      - lines: [93, 98]
        text: "First every bird decides, then everyone moves. Moving birds inside the first loop would let early birds see a newer world than late ones."
      - lines: [119, 126]
        text: "One pass over the neighbors collects three sums. `away / away.sqrMagnitude` is a unit vector divided by the distance, so a neighbor twice as close pushes twice as hard."
      - lines: [131, 138]
        text: "The three rules. Alignment and cohesion are \"where I'd like to be\" minus \"where I am\": the average velocity minus mine, the average position minus mine."
      - lines: [152, 167]
        text: "The neighborhood: closer than the radius, and not in the blind spot behind the bird. Only birds from the 27 grid cells around it are tested."
  - path: unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Boids/BirdGrid.cs
    from: 23
    to: 70
    notes:
      - lines: [23, 51]
        text: "The grid is rebuilt every tick with a counting sort: count birds per cell, turn the counts into start offsets, then drop every bird into its slice. No lists, no allocations."
      - lines: [57, 70]
        text: "A cell is at least as wide as the radius, so every neighbor is in the bird's own cell or one of the 26 around it."
interview:
  - q: "What are the three boids rules, and why do they make a flock?"
    a: "Separation steers away from neighbors that are too close, alignment steers toward their average velocity, cohesion steers toward their average position. Each bird only reacts to birds within a small radius. Cohesion pulls nearby birds together, alignment makes them agree on a direction, separation keeps them from collapsing into one point. Groups that touch merge, so after a while one shape forms, though nobody knows where the flock is or where it goes."
  - q: "With 400 agents, how do you find neighbors without testing every pair?"
    a: "A uniform grid with cells at least as wide as the search radius. Rebuild it every tick with a counting sort and test only the 3×3×3 block of cells around each agent. When the agents are spread out this cuts the work by about ten times here. In a dense flock the gain is smaller, and if the radius is huge compared to the flock, the 27-cell block around each agent covers the whole world and you are back to all pairs. Then you limit the number of neighbors, or use a smaller radius for separation."
  - q: "Why compute all steering forces first and move afterwards?"
    a: "So the result doesn't depend on the loop order. If bird 3 moved before bird 4 looked at it, bird 4 would react to a newer position than bird 2 did. With two passes every bird sees the same snapshot, the update is deterministic and it can run in parallel."
sources:
  - title: "Steering Behaviors For Autonomous Characters"
    by: Craig W. Reynolds, Game Developers Conference
    year: 1999
    url: https://www.red3d.com/cwr/steer/gdc99/
    note: "The paper defines separation (repulsion weighted by 1/r), cohesion (average position minus own position) and alignment, a neighborhood made of a distance and an angle, and says the neighbor search may use spatial partitioning. The scene, the code and the numbers here are my own."
  - title: "Boids (Flocks, Herds, and Schools: a Distributed Behavioral Model)"
    by: Craig Reynolds
    url: https://www.red3d.com/cwr/boids/
    note: "The author's page about the original 1986 model and the SIGGRAPH '87 paper. I read this page, not the 1987 paper itself."
---

## What it is

A flock of starlings or gulls turns like one animal. It is tempting to think somebody leads, or that every bird knows the shape of the whole flock.

**Boids** show that neither is needed. Every bird looks only at the few birds near it and follows three rules. The shape of the flock is not written anywhere in the code. It comes out of the rules.

## Try it

**No rules.** Every bird wanders on its own. The counter shows the biggest group of birds that are closer than 2 m to each other, and it stays tiny.

**Rule 1.** Separation alone. Birds push away from neighbors that come too close. From far away it looks almost the same as no rules, because the birds were spread out already. The video shows it up close instead, with the red arrow.

**Rules 1+2.** Separation and alignment. Birds turn toward the direction their neighbors fly. Streams form, but they drift apart again.

**All 3 rules.** Separation, alignment and cohesion. Birds also steer toward the middle of their neighbors. Streams merge, and within a few seconds the counter reaches 400 of 400.

The "Counter" button hides the number and the red bird.

## The three rules

For one bird, look at every bird within 4 m that isn't in the blind spot behind it. Then:

1. **Separation.** For each neighbor, take the direction away from it, divided by the distance. Add them up. Close neighbors push hard, far ones barely.
2. **Alignment.** Average the neighbors' velocities. Steer by the difference between that average and your own velocity.
3. **Cohesion.** Average the neighbors' positions. Steer toward that point.

Add the three, limit the total, add it to the velocity, keep the speed between a minimum and a maximum. Birds never stop and never hover.

Two helpers act on every bird alike, with or without the rules: a small random wander, so that birds without rules do something, and a soft fence that turns birds back once they leave the sky above the sea. The fence is not a leader. It doesn't know where the flock is.

## Finding neighbors

Testing every bird against every other bird is 400 × 399 = 159,600 distance checks per tick. (Each pair is tested twice, once from each side, because each bird sums up its own neighbors. Counting each pair once it would be 79,800.) That is fine for 400 birds on a PC, but it grows with the square of the count.

This demo sorts the birds into a grid of 4 m cells every tick and tests only the 27 cells around each bird. Spread out, that is about 11,000 to 14,000 checks a tick. In the tight flock, many birds share the same cells, and it is about 58,000 to 91,000. With a 15 m radius the cells are 15 m wide, the 27-cell block around each bird covers the whole sky the birds fly in, and the grid saves nothing: every pair is checked again.

## Tuning notes

- **The radius is the scale of the flock.** At 1 m birds almost never see each other and no flock forms. At 15 m everyone sees everyone, all birds turn at the same moment, and the flock becomes a stiff ball. The interesting shapes are in between.
- **Separation must be short-ranged.** With 1/r weighting it already is. A separation weight that is too high spreads the flock until it fills the whole radius and the shape gets lost.
- **Cohesion is what closes the flock.** With separation and alignment only, streams form, but the biggest group in the recording stays somewhere between about 60 and 330 birds and keeps changing. With cohesion it reaches all 400 within a few seconds.
- **Speed limits matter.** A minimum speed keeps birds from stopping inside the flock, which would look like a hovering swarm of insects.

## What this demo leaves out

Real birds don't have a fence. Reynolds' paper describes other behaviors for that, like obstacle avoidance and path following, and you combine them with the flocking rules.

The birds don't avoid the lighthouse or the cliff. The fence just keeps them away.

There is one neighborhood for all three rules. Many implementations give separation a smaller radius of its own.

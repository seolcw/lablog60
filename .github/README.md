# Lab Log 60

Game development techniques, explained by building them.

Each entry takes one idea from how real games are made (GDC and CEDEC talks, papers, breakdowns of shipped games) and rebuilds it from scratch in Unity. This repository holds the code behind the videos and the blog.

- Blog (code viewer + playable WebGL demos): https://seolcw.github.io/lablog60/
- YouTube: https://www.youtube.com/@lab_log60
- Instagram: https://www.instagram.com/lab_log60/

## What is here

| Folder | Contents |
|---|---|
| `unity/ShortsLab/` | The Unity project. Every technique is a scenario under `Assets/Lab/Runtime/Scenarios/`, with a before and an after variant. |
| `blog/` | The blog (Astro). Posts, the code viewer, and the WebGL demos built from the Unity project. |

## Techniques so far

Each post has the short, the source it is based on, the key lines of code explained, and a demo you can play in the browser.

<!-- techniques:start -->
| Log | Technique | Field | Post | Video | Code |
|---|---|---|---|---|---|
| 01 | Hitstop | Game feel | [Post](https://seolcw.github.io/lablog60/posts/hitstop/) | [Short](https://youtube.com/shorts/QfL7fZPusfU) | [`HitStop/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/HitStop/) |
| 04 | Coyote Time and Jump Buffering | Game feel | [Post](https://seolcw.github.io/lablog60/posts/coyote/) | [Short](https://youtube.com/shorts/erTXmEaJ-ns) | [`Coyote/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Coyote/) |
| 05 | Flow Fields | AI & pathfinding | [Post](https://seolcw.github.io/lablog60/posts/flowfield/) | [Short](https://youtube.com/shorts/Z3lLmveWtVE) | [`FlowField/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/FlowField/) |
| 06 | The Camera Window (Dead Zone) | Camera | [Post](https://seolcw.github.io/lablog60/posts/camerawindow/) | [Short](https://youtube.com/shorts/SLTK-zgJPgc) | [`CameraWindow/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/CameraWindow/) |
| 07 | Client-Side Prediction | Networking | [Post](https://seolcw.github.io/lablog60/posts/prediction/) | [Short](https://youtube.com/shorts/MKTK_aty_Ls) | [`Prediction/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Prediction/) |
| 08 | Hitboxes and Hurtboxes | Collision | [Post](https://seolcw.github.io/lablog60/posts/hitbox/) | [Short](https://youtube.com/shorts/Gs1U3KcnU4A) | [`Hitbox/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Hitbox/) |
| 09 | Fixed Timestep | Optimization | [Post](https://seolcw.github.io/lablog60/posts/timestep/) | [Short](https://youtube.com/shorts/kJRA200jtXY) | [`Timestep/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Timestep/) |
| 10 | A* Search | AI & pathfinding | [Post](https://seolcw.github.io/lablog60/posts/astar/) | [Short](https://youtube.com/shorts/u1_P1LlrfzA) | [`AStar/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/AStar/) |
| 11 | Procedural Legs | Procedural generation | [Post](https://seolcw.github.io/lablog60/posts/legs/) | [Short](https://youtube.com/shorts/ojTPyg-NSJc) | [`ProceduralLegs/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/ProceduralLegs/) |
| 12 | Bigger on the Inside | Rendering | [Post](https://seolcw.github.io/lablog60/posts/portal/) | [Short](https://youtube.com/shorts/LGFvcSE70-Q) | [`Portal/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Portal/) |
| 13 | Falling Sand | Procedural generation | [Post](https://seolcw.github.io/lablog60/posts/sand/) | [Short](https://youtube.com/shorts/IX55CD8klkA) | [`Sand/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Sand/) |
| 14 | Boids | AI & pathfinding | [Post](https://seolcw.github.io/lablog60/posts/boids/) | [Short](https://youtube.com/shorts/Q2WrFLwbDQc) | [`Boids/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Boids/) |
| 15 | Three Numbers for a Spring | Game feel | [Post](https://seolcw.github.io/lablog60/posts/spring/) | [Short](https://youtube.com/shorts/2lxMO6xUkrw) | [`Spring/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Spring/) |
| 16 | A Village That Builds Itself | Procedural generation | [Post](https://seolcw.github.io/lablog60/posts/wfc/) | [Short](https://youtube.com/shorts/MQ3AfikpCVs) | [`Wfc/`](../unity/ShortsLab/Assets/Lab/Runtime/Scenarios/Wfc/) |
<!-- techniques:end -->

## Running it

- Unity: open `unity/ShortsLab` with Unity 6000.5 or newer. The simulation runs at a fixed 60 ticks per second, so every run is identical.
- Blog: `cd blog`, then `npm install` and `npm run dev` (Node 22).

## License

Code is MIT. Blog text, artwork and the mascot are all rights reserved. See [LICENSE](../LICENSE).

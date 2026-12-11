# Lab Log 60

Game development techniques, explained by building them.

Each entry takes one idea from how real games are made (GDC and CEDEC talks, papers, breakdowns of shipped games) and rebuilds it from scratch in Unity. This repository holds the code behind the videos and the blog.

- YouTube: https://www.youtube.com/@lab_log60
- Instagram: https://www.instagram.com/lab_log60/

## What is here

| Folder | Contents |
|---|---|
| `unity/ShortsLab/` | The Unity project. Every technique is a scenario under `Assets/Lab/Runtime/Scenarios/`, with a before and an after variant. |
| `blog/` | The blog (Astro). Posts, the code viewer, and the WebGL demos built from the Unity project. |

## Techniques so far

| Log | Technique | Code |
|---|---|---|
| 01 | Hitstop | `unity/ShortsLab/Assets/Lab/Runtime/Scenarios/HitStop/` |
| 02 | Trauma-based screen shake | `unity/ShortsLab/Assets/Lab/Runtime/Scenarios/ScreenShake/` |

## Running it

- Unity: open `unity/ShortsLab` with Unity 6000.5 or newer. The simulation runs at a fixed 60 ticks per second, so every run is identical.
- Blog: `cd blog`, then `npm install` and `npm run dev` (Node 22).

## License

Code is MIT. Blog text, artwork and the mascot are all rights reserved. See [LICENSE](../LICENSE).

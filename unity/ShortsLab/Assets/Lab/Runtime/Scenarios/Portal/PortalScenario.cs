using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>
    /// A tiny shed in a bamboo grove at dawn, and a whole library behind its door (HD-2D stage).
    /// The library is not in the shed: it stands 26 m away. The door shows what a second camera sees there.
    /// The rules live in PortalPair; this file is the stage, the second camera and the drawing.
    ///   before   the second camera stays put and the picture is pasted on the door: a poster
    ///   after    the second camera copies yours from the other door, and its near plane sits on that door
    ///   noclip   it copies yours, but with the ordinary near plane it films the back of the library's wall
    /// In manual control, left/right move your camera along the path.
    /// Parameters: view (0 the path, 1 three-quarter, 2 the reveal from above, 3 inside the library,
    /// 4 close above the exit door: the portal camera, its near plane and the wall),
    /// start (meters the mascot starts inside the library), hud=0 (hide the map and markers).
    /// The "Hitboxes" switch of the lab hides the map too.
    /// </summary>
    public sealed class PortalScenario : Scenario
    {
        public override string Id => "portal";
        public override string[] Variants => new[] { "before", "after", "noclip" };
        public override float DurationSeconds => 11f;
        public override int PixelScale => 1;
        public override bool Stage3D => true;

        const float Aspect = LabConst.OutWidth / (float)LabConst.OutHeight;
        const float DoorWidth = 1.1f, DoorHeight = 2.0f;
        const float ShedHalf = 1.2f, ShedDepth = 2.0f, ShedHeight = 2.6f;
        const float HallHalf = 7f, HallDepth = 32f, HallHeight = 13f, WallThick = 0.16f;
        const float WalkSpeed = 1.5f, StopAt = -1.3f;

        static readonly Vector3 HallOffset = new Vector3(26f, 0f, 0f);
        static readonly Color Yellow = new Color32(255, 220, 100, 255); // brand yellow #ffdc64
        static readonly Color Red = new Color32(220, 44, 52, 255);      // brand red #dc2c34
        static readonly Color White = new Color(0.95f, 0.97f, 1f);
        static readonly Color Ink = new Color(0.05f, 0.06f, 0.12f, 0.85f);

        readonly PortalPair doors = new PortalPair(Vector3.zero, HallOffset, Vector3.back);

        int ticks, view;
        float start, dolly = 0.5f;
        bool markers, manual, posterTaken;

        Hd2dKit kit;
        Mascot hero;
        Camera portalCam;
        RenderTexture picture;
        Material portalMat;
        MeshRenderer roof;
        GameObject gizmos;
        Transform eyeGizmo, portalGizmo;
        readonly List<Transform> cards = new List<Transform>();

        CameraPose you, seen;      // `you` is the player's camera; `seen` is what the portal camera used this frame
        Vector3 heroPos;
        bool heroInHall;

        protected override void Setup()
        {
            view = Ctx.Params.GetInt("view", 0);
            markers = Ctx.Params.GetBool("hud", true);
            start = Ctx.Params.GetFloat("start", Variant == "before" ? 30f : 11f); // in the poster the mascot stays deep inside

            kit = new Hd2dKit(Ctx);
            BuildLook();
            BuildGrove();
            BuildShed();
            BuildHall();
            BuildPortal();
            BuildGizmos();

            hero = new Mascot(Ctx, "Hero", MascotLook.Hero(), 0, 0.0145f);
            var skin = kit.Emissive(kit.White, new Color(0.3f, 0.28f, 0.26f));
            skin.SetFloat("_SpriteNormal", 1f);
            hero.UseInStage(skin, 0f);

            Debug.Log($"[ShortsLab] portal {Variant}: shed {ShedDepth:F1} m deep, library {HallDepth:F0} m deep ({HallDepth / ShedDepth:F0}x), {Vector3.Distance(doors.Entry, doors.Exit):F0} m apart, 2 renders per frame");
        }

        // ------------------------------------------------------------------ rules

        public override void Tick(float dt)
        {
            ticks++;
            float move = (Ctx.Input.Held(LabButton.Right) ? 1f : 0f) - (Ctx.Input.Held(LabButton.Left) ? 1f : 0f);
            if (move != 0f) manual = true;
            if (manual) dolly = Mathf.Clamp01(dolly + move * dt * 0.45f);
            else dolly = 0.5f - 0.5f * Mathf.Cos(ticks / 60f / DurationSeconds * Mathf.PI); // one slow pass, left to right

            // The mascot walks out of the library, through the door, and stops on the path.
            float walk = start + -StopAt;
            float cycle = walk / WalkSpeed + 3f;
            float t = Mathf.Repeat(ticks / 60f, cycle);
            float z = Mathf.Max(start - t * WalkSpeed, StopAt); // distance beyond the door, in either world
            heroInHall = z > 0f;
            heroPos = heroInHall ? doors.ThroughEntry(new Vector3(0f, 0f, z)) : new Vector3(0f, 0f, z);
        }

        // ------------------------------------------------------------------ cameras

        /// <summary>The player's camera for this view.</summary>
        CameraPose Eye()
        {
            float time = ticks / 60f;
            switch (view)
            {
                case 1:
                case 2: // three-quarter view: the shed's side wall shows how shallow it is
                {
                    float a = Mathf.Lerp(52f, 30f, Mathf.SmoothStep(0f, 1f, time / DurationSeconds)) * Mathf.Deg2Rad;
                    var p = new Vector3(Mathf.Sin(a) * 7.4f, 1.55f, -Mathf.Cos(a) * 7.4f);
                    return CameraPose.LookAt(p, new Vector3(-0.3f, 1.1f, 0.1f), 40f);
                }
                case 3: // inside the library, walking backward in front of the mascot
                {
                    var hall = doors.ThroughExit(heroPos);
                    float z = Mathf.Max(hall.z - 5.6f, 0.6f);
                    var p = HallOffset + new Vector3(0.9f, 1.7f, z - 1f);
                    return CameraPose.LookAt(p, HallOffset + new Vector3(0f, 1.5f, z + 8f), 56f);
                }
                default: // on the path, sliding sideways (view 4 watches this camera's twin)
                {
                    var p = new Vector3(Mathf.Lerp(-2.6f, 2.6f, dolly), 1.45f, -6.6f);
                    return CameraPose.LookAt(p, new Vector3(0f, 0.55f, 0.5f), 40f);
                }
            }
        }

        /// <summary>The camera that renders the frame. Only the reveal differs from the player's camera.</summary>
        CameraPose Shot(CameraPose eye)
        {
            if (view == 4) // above and in front of the library's front wall, looking at the portal camera and the exit door
                return CameraPose.LookAt(HallOffset + new Vector3(-1.2f, 7.8f, -15.5f), HallOffset + new Vector3(0f, 0.6f, -3.2f), 40f);
            if (view != 2) return eye;
            // Rise straight up out of the grove, then turn to look down with the library at the top of the screen.
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ticks / 60f / 3.2f));
            var target = new Vector3(17f, 0f, 5f);
            var high = target + new Vector3(-10f, 62f, 0f);
            var lift = new Vector3(eye.Position.x, 34f, eye.Position.z);
            Vector3 p = Vector3.Lerp(Vector3.Lerp(eye.Position, lift, k), Vector3.Lerp(lift, high, k), k);
            var down = Quaternion.LookRotation(target - high, Vector3.right);
            return new CameraPose { Position = p, Rotation = Quaternion.Slerp(eye.Rotation, down, k), Fov = Mathf.Lerp(eye.Fov, 58f, k) };
        }

        // The poster is shot once, from the middle of the path, and pasted on the door.
        static readonly CameraPose PosterSpot = CameraPose.LookAt(new Vector3(0f, 1.45f, -6.6f), new Vector3(0f, 0.55f, 0.5f), 40f);

        void RenderPortal()
        {
            // The camera the picture is made for: yours, or the fixed spot for the poster.
            var screenOf = Variant == "before" ? PosterSpot : you;
            seen = doors.PortalCamera(screenOf);
            if (posterTaken) return; // the poster is filmed once, on the first frame, and never again
            portalCam.transform.position = seen.Position;
            portalCam.transform.rotation = seen.Rotation;
            portalCam.fieldOfView = seen.Fov;
            portalCam.ResetProjectionMatrix();
            if (Variant != "noclip") portalCam.projectionMatrix = portalCam.CalculateObliqueMatrix(doors.ClipPlane(seen));

            // The picture is looked up where the door sits on that camera's screen.
            portalMat.SetMatrix("_PortalVP", screenOf.Projection(Aspect, 0.3f, 200f) * screenOf.View);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Ctx.Look.Ambient;
            RenderSettings.fog = false;
            roof.enabled = true;
            gizmos.SetActive(false);
            PoseHero(screenOf.Yaw);
            portalCam.Render();
            posterTaken = Variant == "before";
        }

        // ------------------------------------------------------------------ stage

        void BuildLook()
        {
            var sky = new Color(0.2f, 0.3f, 0.44f);
            Ctx.Background = sky;
            Ctx.Look.FogColor = new Color(0.36f, 0.48f, 0.6f);
            Ctx.Look.FogStart = 9f;
            Ctx.Look.FogEnd = 60f;
            Ctx.Look.FogMax = 0.7f;
            Ctx.Look.FocusDistance = 6.6f;
            Ctx.Look.FocusRange = 3f;
            Ctx.Look.FocusFalloff = 10f;
            Ctx.Look.BloomThreshold = 0.85f;
            Ctx.Look.BloomIntensity = 0.85f;
            Ctx.Look.Vignette = 0.7f;
            Ctx.Look.Contrast = 1.08f;
            Ctx.Look.Saturation = 1.1f;
            Ctx.Look.Ambient = new Color(0.34f, 0.4f, 0.54f);
            kit.Sun(new Vector3(-0.45f, -0.5f, 0.75f), new Color(0.78f, 0.86f, 1f), 0.55f); // pale light before sunrise
        }

        void BuildGrove()
        {
            kit.Box("Ground", new Vector3(-90f, -1f, -90f), new Vector3(90f, 0f, 90f), kit.Lit(Moss()), false);
            var stone = kit.Lit(PathStone());
            for (int i = 0; i < 9; i++) // stepping stones up to the door
            {
                float z = -1.0f - i * 0.95f, x = Mathf.Sin(i * 1.7f) * 0.12f;
                kit.Box("Step", new Vector3(x - 0.42f, 0f, z - 0.3f), new Vector3(x + 0.42f, 0.05f, z + 0.3f), stone);
            }

            var r = new System.Random(17);
            var stalk = kit.Lit(Bamboo(), sprite: false);
            var leaves = new[] { kit.Lit(Leaves(1), sprite: true), kit.Lit(Leaves(2), sprite: true) };
            int placed = 0;
            for (int tries = 0; placed < 210 && tries < 4000; tries++)
            {
                float x = (float)(r.NextDouble() * 64.0 - 22.0), z = (float)(r.NextDouble() * 52.0 - 18.0);
                bool path = Mathf.Abs(x) < 4.2f && z < 1.5f && z > -12f;   // the path and the camera
                bool side = x > 1.5f && x < 9.5f && z < 2f && z > -9.5f;  // the three-quarter camera
                bool shed = Mathf.Abs(x) < ShedHalf + 0.8f && z < ShedDepth + 1.2f && z > -1f;
                bool hall = x > HallOffset.x - HallHalf - 1.5f && x < HallOffset.x + HallHalf + 1.5f && z > -12f && z < HallDepth + 1.5f;
                bool reveal = x < 0f && x > -10f && Mathf.Abs(z - 2f) < 4.5f; // the reveal camera looks over here
                if (reveal) continue;
                if (path || side || shed || hall) continue;
                float h = 5.5f + (float)r.NextDouble() * 4.5f, w = 0.06f + (float)r.NextDouble() * 0.05f;
                kit.Box("Bamboo", new Vector3(x - w, 0f, z - w), new Vector3(x + w, h, z + w), stalk);
                for (int k = 0; k < 2; k++)
                    cards.Add(kit.Sprite("Leaves", leaves[(placed + k) % 2], new Vector3(x, h - 1.5f - k * 1.6f, z), true, 1.2f + (float)r.NextDouble() * 0.6f).transform);
                placed++;
            }

            var lantern = kit.Emissive(Plain(C(255, 214, 110)), new Color(1.6f, 1.2f, 0.5f));
            kit.Box("Post", new Vector3(-1.75f, 0f, -0.55f), new Vector3(-1.63f, 1.1f, -0.43f), kit.Lit(Plain(C(70, 58, 56))));
            kit.Box("Lantern", new Vector3(-1.82f, 1.1f, -0.62f), new Vector3(-1.56f, 1.42f, -0.36f), lantern);
            kit.Point("LanternLight", new Vector3(-1.69f, 1.3f, -0.8f), new Color(1f, 0.78f, 0.45f), 1.4f, 4.5f);
        }

        void BuildShed()
        {
            var wood = kit.Lit(Planks(C(96, 112, 116), C(70, 82, 90)));
            var trim = kit.Lit(Plain(C(220, 44, 52)));
            float l = -ShedHalf, rgt = ShedHalf, h = ShedHeight, d = ShedDepth, t = 0.08f, dw = DoorWidth / 2f;
            // front wall with a doorway, back and sides
            kit.Box("Front", new Vector3(l, 0f, 0f), new Vector3(-dw, h, t), wood);
            kit.Box("Front", new Vector3(dw, 0f, 0f), new Vector3(rgt, h, t), wood);
            kit.Box("Front", new Vector3(-dw, DoorHeight, 0f), new Vector3(dw, h, t), wood);
            kit.Box("Back", new Vector3(l, 0f, d - t), new Vector3(rgt, h, d), wood);
            kit.Box("Side", new Vector3(l, 0f, 0f), new Vector3(l + t, h, d), wood);
            kit.Box("Side", new Vector3(rgt - t, 0f, 0f), new Vector3(rgt, h, d), wood);
            kit.Box("Roof", new Vector3(l - 0.25f, h, -0.35f), new Vector3(rgt + 0.25f, h + 0.18f, d + 0.25f), kit.Lit(Planks(C(58, 54, 72), C(40, 38, 54))));
            // the frame around the door
            kit.Box("Frame", new Vector3(-dw - 0.09f, 0f, -0.05f), new Vector3(-dw, DoorHeight + 0.09f, 0.02f), trim);
            kit.Box("Frame", new Vector3(dw, 0f, -0.05f), new Vector3(dw + 0.09f, DoorHeight + 0.09f, 0.02f), trim);
            kit.Box("Frame", new Vector3(-dw - 0.09f, DoorHeight, -0.05f), new Vector3(dw + 0.09f, DoorHeight + 0.09f, 0.02f), trim);
            // what is really behind the door: a broom and a bucket
            kit.Box("Broom", new Vector3(0.6f, 0f, 1.6f), new Vector3(0.66f, 1.5f, 1.66f), kit.Lit(Plain(C(140, 104, 70))));
            kit.Box("Bucket", new Vector3(-0.8f, 0f, 1.4f), new Vector3(-0.45f, 0.35f, 1.75f), kit.Lit(Plain(C(120, 130, 140))));
        }

        void BuildHall()
        {
            Vector3 o = HallOffset;
            var floor = kit.Lit(Planks(C(150, 96, 64), C(118, 72, 50)));
            var carpet = kit.Lit(Carpet());
            var wall = kit.Lit(Plaster());
            var brick = kit.Lit(Brick());
            var books = kit.Lit(Books());
            var dark = kit.Lit(Plain(C(80, 50, 44)));
            var gold = kit.Emissive(Plain(C(255, 220, 100)), new Color(0.35f, 0.3f, 0.1f));

            kit.Box("HallFloor", o + new Vector3(-HallHalf, -0.02f, 0f), o + new Vector3(HallHalf, 0.01f, HallDepth), floor, false);
            kit.Box("Carpet", o + new Vector3(-1.1f, 0.01f, 0f), o + new Vector3(1.1f, 0.03f, HallDepth - 2f), carpet, false);
            // the front wall is solid: the exit door is only a frame on its inside
            kit.Box("HallFront", o + new Vector3(-HallHalf, 0f, -WallThick), o + new Vector3(HallHalf, HallHeight, 0f), brick);
            kit.Box("HallBack", o + new Vector3(-HallHalf, 0f, HallDepth), o + new Vector3(HallHalf, HallHeight, HallDepth + WallThick), wall);
            kit.Box("HallSide", o + new Vector3(-HallHalf - WallThick, 0f, -WallThick), o + new Vector3(-HallHalf, HallHeight, HallDepth + WallThick), brick);
            kit.Box("HallSide", o + new Vector3(HallHalf, 0f, -WallThick), o + new Vector3(HallHalf + WallThick, HallHeight, HallDepth + WallThick), brick);
            roof = kit.Box("HallRoof", o + new Vector3(-HallHalf - 0.4f, HallHeight, -0.6f), o + new Vector3(HallHalf + 0.4f, HallHeight + 0.4f, HallDepth + 0.6f), kit.Lit(Planks(C(58, 54, 72), C(40, 38, 54))));
            float dw = DoorWidth / 2f;
            kit.Box("ExitFrame", o + new Vector3(-dw - 0.1f, 0f, 0.01f), o + new Vector3(-dw, DoorHeight + 0.1f, 0.06f), dark);
            kit.Box("ExitFrame", o + new Vector3(dw, 0f, 0.01f), o + new Vector3(dw + 0.1f, DoorHeight + 0.1f, 0.06f), dark);
            kit.Box("ExitFrame", o + new Vector3(-dw - 0.1f, DoorHeight, 0.01f), o + new Vector3(dw + 0.1f, DoorHeight + 0.1f, 0.06f), dark);

            // shelves the full height of both long walls, with a gallery halfway up
            for (int side = -1; side <= 1; side += 2)
            {
                float inner = side * (HallHalf - 0.7f), outer = side * HallHalf;
                kit.Box("Shelf", o + new Vector3(Mathf.Min(inner, outer), 0f, 1.2f), o + new Vector3(Mathf.Max(inner, outer), HallHeight - 1.2f, HallDepth - 1.2f), books);
                float g0 = side * (HallHalf - 1.9f);
                kit.Box("Gallery", o + new Vector3(Mathf.Min(g0, inner), 5.4f, 1.2f), o + new Vector3(Mathf.Max(g0, inner), 5.6f, HallDepth - 1.2f), dark);
                kit.Box("Rail", o + new Vector3(g0 - 0.05f, 5.6f, 1.2f), o + new Vector3(g0 + 0.05f, 6.5f, HallDepth - 1.2f), gold);
                for (int k = 0; k < 5; k++)
                {
                    float z = 8f + k * 5f, x = side * (HallHalf - 2.6f);
                    kit.Box("Column", o + new Vector3(x - 0.35f, 0f, z - 0.35f), o + new Vector3(x + 0.35f, HallHeight, z + 0.35f), wall);
                }
            }

            // a round window at the far end and hanging lamps along the carpet
            var window = kit.Glow(Disc(), new Color(0.32f, 0.38f, 0.6f));
            kit.Card("Window", window, 3.6f, 3.6f, o + new Vector3(0f, 6.5f, HallDepth - 0.05f), false);
            var lampMat = kit.Glow(Disc(), new Color(2.6f, 2.1f, 0.9f));
            var chain = kit.Lit(Plain(C(60, 52, 48)));
            for (int k = 0; k < 4; k++)
            {
                float z = 4f + k * 7f;
                kit.Box("Chain", o + new Vector3(-0.02f, 7.2f, z - 0.02f), o + new Vector3(0.02f, HallHeight, z + 0.02f), chain, false);
                cards.Add(kit.Card("Lamp", lampMat, 0.9f, 0.9f, o + new Vector3(0f, 6.75f, z), false).transform);
                kit.Point("Lamp", o + new Vector3(0f, 6.4f, z), new Color(1f, 0.8f, 0.5f), 1.7f, 15f);
            }
            // a desk and a globe near the window
            kit.Box("Desk", o + new Vector3(-1.4f, 0f, HallDepth - 5f), o + new Vector3(1.4f, 0.9f, HallDepth - 3.8f), dark);
            kit.Box("Globe", o + new Vector3(2.2f, 0f, HallDepth - 4.6f), o + new Vector3(2.9f, 1.4f, HallDepth - 3.9f), gold);
        }

        void BuildPortal()
        {
            picture = Ctx.Own(new RenderTexture(LabConst.OutWidth, LabConst.OutHeight, 24, RenderTextureFormat.ARGBHalf)
            {
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                name = "PortalPicture",
                hideFlags = HideFlags.HideAndDontSave,
            });
            picture.Create();

            var go = new GameObject("PortalCamera");
            go.transform.SetParent(Ctx.Root, false);
            portalCam = go.AddComponent<Camera>();
            portalCam.enabled = false;
            portalCam.targetTexture = picture;
            portalCam.clearFlags = CameraClearFlags.SolidColor;
            portalCam.backgroundColor = new Color(0.05f, 0.04f, 0.06f);
            portalCam.nearClipPlane = 0.3f;
            portalCam.farClipPlane = 200f;
            portalCam.allowHDR = true;
            portalCam.allowMSAA = true;
            portalCam.aspect = Aspect;

            portalMat = Ctx.Own(new Material(Resources.Load<Shader>("Hd2d/Hd2dPortal")) { hideFlags = HideFlags.HideAndDontSave });
            portalMat.mainTexture = picture;
            portalMat.SetFloat("_Cutoff", 0f);
            kit.Card("Door", portalMat, DoorWidth, DoorHeight, doors.Entry + Vector3.back * 0.012f, false);
        }

        // Two little cameras for the reveal: yours (red) and the portal's (yellow).
        void BuildGizmos()
        {
            gizmos = new GameObject("Gizmos");
            gizmos.transform.SetParent(Ctx.Root, false);
            eyeGizmo = CameraModel("You", kit.Emissive(Plain(C(220, 44, 52)), new Color(0.5f, 0.1f, 0.1f)));
            portalGizmo = CameraModel("Portal", kit.Emissive(Plain(C(255, 220, 100)), new Color(0.6f, 0.5f, 0.15f)));

            Transform CameraModel(string name, Material mat)
            {
                var root = new GameObject(name).transform;
                root.SetParent(gizmos.transform, false);
                var body = kit.Box(name, new Vector3(-0.32f, -0.24f, -0.5f), new Vector3(0.32f, 0.24f, 0.2f), mat);
                var lens = kit.Box(name, new Vector3(-0.16f, -0.16f, 0.2f), new Vector3(0.16f, 0.16f, 0.5f), kit.Lit(Plain(C(30, 30, 40))));
                body.transform.SetParent(root, false);
                lens.transform.SetParent(root, false);
                return root;
            }
        }

        // ------------------------------------------------------------------ drawing

        public override void SyncVisuals()
        {
            you = Eye();
            bool inside = view == 3;
            if (!inside) RenderPortal();

            var shot = Shot(you);
            var cam = Ctx.Camera;
            cam.transform.position = shot.Position;
            cam.transform.rotation = shot.Rotation;
            cam.fieldOfView = shot.Fov;
            Ctx.Look.FocusDistance = view == 4 ? 11f : view == 2 ? Mathf.Lerp(6.6f, 54f, Mathf.Clamp01(ticks / 60f / 3.2f)) : inside ? 5.6f : Vector3.Distance(shot.Position, new Vector3(0f, 1f, 0f));
            Ctx.Look.FocusRange = view == 4 ? 8f : view == 2 ? 30f : inside ? 14f : 2.6f;
            float up = view == 2 ? Mathf.Clamp01(ticks / 60f / 3.2f) : 0f;
            Ctx.Look.FogStart = inside ? 40f : Mathf.Lerp(9f, 80f, up);
            Ctx.Look.FogEnd = Mathf.Lerp(60f, 160f, up);
            Ctx.Look.FogMax = Mathf.Lerp(0.7f, 0.35f, up);

            roof.enabled = view != 2 && view != 4;
            gizmos.SetActive(view == 2 || view == 4);
            if (view == 2 || view == 4)
            {
                Place(eyeGizmo, you);
                Place(portalGizmo, seen);
            }
            foreach (var card in cards) card.localRotation = Quaternion.Euler(0f, shot.Yaw, 0f);
            PoseHero(shot.Yaw);

            void Place(Transform g, CameraPose p)
            {
                g.localPosition = p.Position;
                g.localRotation = p.Rotation;
                g.localScale = Vector3.one * (view == 4 ? 1.1f : 2.6f);
            }
        }

        void PoseHero(float yaw)
        {
            bool walking = heroPos.z > StopAt + 0.01f && heroPos.z < start + HallOffset.z - 0.01f;
            bool done = !walking && !heroInHall;
            hero.StageZ = heroPos.z;
            hero.Yaw = yaw;
            hero.Apply(new MascotPose
            {
                X = heroPos.x,
                FeetY = done ? Mathf.Abs(Mathf.Sin(ticks * 0.14f)) * 0.1f : 0f,
                Side = 1,
                Walking = walking,
                WalkPhase = ticks * 0.24f,
                Air = done && Mathf.Sin(ticks * 0.14f) > 0f,
                Vy = 1f,
                Punch = -1f,
                Frame = ticks,
            });
        }

        public override void DrawHud(DebugDraw d)
        {
            for (int i = 0; i < 60; i++) // darken the bottom, where the captions go
                d.Fill(new Rect(0f, i * 8f, LabConst.OutWidth, 8f), new Color(0.05f, 0.06f, 0.12f, 0.6f * (1f - i / 60f)));
            if (!markers || !Ctx.ShowDebug) return;
            if (view == 2 || view == 4) DrawReveal(d);
            else if (view != 3) DrawMaps(d);
        }

        // Two maps from above at the same scale: your door, and the door 26 m away.
        void DrawMaps(DebugDraw d)
        {
            const float k = 20f, panelW = 400f, panelH = 250f, y0 = 450f;
            Panel(100f, "YOU", Vector3.zero, you.Position, Red, false);
            Panel(580f, Variant == "before" ? "PORTAL: FIXED" : "PORTAL: COPIES", HallOffset, seen.Position, Yellow, true);

            void Panel(float x0, string title, Vector3 origin, Vector3 camPos, Color camColor, bool hall)
            {
                d.Fill(new Rect(x0, y0, panelW, panelH), Ink);
                HudFont.Draw(d, title, x0 + 16f, y0 + panelH - 42f, 6f, White);
                float cx = x0 + panelW / 2f, cy = y0 + 158f;
                Vector2 P(Vector3 w) => new Vector2(cx + (w.x - origin.x) * k, cy + (w.z - origin.z) * k);
                bool In(Vector2 p) => p.x > x0 + 4f && p.x < x0 + panelW - 4f && p.y > y0 + 4f && p.y < y0 + panelH - 52f;
                void Seg(Vector3 a, Vector3 b, Color c, float size)
                {
                    Vector2 pa = P(a), pb = P(b);
                    int n = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(pa, pb) / (size * 1.4f)));
                    for (int i = 0; i <= n; i++)
                    {
                        var p = Vector2.Lerp(pa, pb, i / (float)n);
                        if (In(p)) d.Fill(new Rect(p.x - size / 2f, p.y - size / 2f, size, size), c);
                    }
                }

                var wall = new Color(0.75f, 0.72f, 0.68f);
                if (!hall)
                {
                    Seg(origin + new Vector3(-ShedHalf, 0f, 0f), origin + new Vector3(-ShedHalf, 0f, ShedDepth), wall, 5f);
                    Seg(origin + new Vector3(ShedHalf, 0f, 0f), origin + new Vector3(ShedHalf, 0f, ShedDepth), wall, 5f);
                    Seg(origin + new Vector3(-ShedHalf, 0f, ShedDepth), origin + new Vector3(ShedHalf, 0f, ShedDepth), wall, 5f);
                    Seg(origin + new Vector3(-ShedHalf, 0f, 0f), origin + new Vector3(ShedHalf, 0f, 0f), wall, 5f);
                }
                else
                {
                    bool hitWall = Variant == "noclip";
                    Seg(origin + new Vector3(-HallHalf, 0f, 0f), origin + new Vector3(HallHalf, 0f, 0f), hitWall ? Red : wall, hitWall ? 8f : 5f);
                    Seg(origin + new Vector3(-HallHalf, 0f, 0f), origin + new Vector3(-HallHalf, 0f, 10f), wall, 5f);
                    Seg(origin + new Vector3(HallHalf, 0f, 0f), origin + new Vector3(HallHalf, 0f, 10f), wall, 5f);
                }
                float dw = DoorWidth / 2f;
                Vector3 left = origin + new Vector3(-dw, 0f, 0f), right = origin + new Vector3(dw, 0f, 0f);
                Seg(left, right, Yellow, 9f);
                Seg(camPos, left, camColor, 4f);
                Seg(camPos, right, camColor, 4f);
                var c0 = P(camPos);
                if (In(c0)) { d.Fill(new Rect(c0.x - 14f, c0.y - 14f, 28f, 28f), White); d.Fill(new Rect(c0.x - 10f, c0.y - 10f, 20f, 20f), camColor); }

                bool heroHere = hall == heroInHall;
                if (heroHere)
                {
                    var h = P(heroPos);
                    if (In(h)) d.Fill(new Rect(h.x - 7f, h.y - 7f, 14f, 14f), White);
                }
            }
        }

        // From above: both cameras, the lines to their doors, and where the near plane is.
        void DrawReveal(DebugDraw d)
        {
            if (view == 2 && ticks / 60f < 2.6f) return;
            if (view == 2) Label("SHED: 2 M DEEP", new Vector3(0f, 0f, ShedDepth + 7f), White);
            if (view == 2) Label("LIBRARY: 32 M DEEP", HallOffset + new Vector3(0f, HallHeight, HallDepth * 0.4f), White);
            if (view == 2) Frustum(you.Position, doors.Entry, Red, "YOUR CAMERA");
            Frustum(seen.Position, doors.Exit, Yellow, "PORTAL CAMERA");
            if (Variant == "noclip")
            {
                // the ordinary near plane: a small square right in front of the portal camera
                var f = seen.Rotation * Vector3.forward;
                var c = seen.Position + f * 0.6f;
                var r = seen.Rotation * Vector3.right * 0.5f; // drawn larger than the real 0.3 m plane so it can be seen
                var u = seen.Rotation * Vector3.up * 0.8f;
                Rect3(c - r - u, c + r - u, c + r + u, c - r + u, Red);
                Label("NEAR PLANE", c - r * 2.4f, Red);
            }
            else if (Variant == "after")
            {
                float dw = DoorWidth / 2f;
                var e = doors.Exit;
                Rect3(e + new Vector3(-dw, 0f, 0f), e + new Vector3(dw, 0f, 0f), e + new Vector3(dw, DoorHeight, 0f), e + new Vector3(-dw, DoorHeight, 0f), Yellow);
                if (view == 4) Label("NEAR PLANE", e + Vector3.right * (dw + 1.6f) + Vector3.up * 1f, Yellow);
            }

            void Frustum(Vector3 from, Vector3 door, Color c, string name)
            {
                float dw = DoorWidth / 2f;
                foreach (var corner in new[] { new Vector3(-dw, 0f, 0f), new Vector3(dw, 0f, 0f), new Vector3(-dw, DoorHeight, 0f), new Vector3(dw, DoorHeight, 0f) })
                    Dots(from, door + corner, c, 30);
                Label(name, from + Vector3.up * 1.4f, c);
            }

            void Rect3(Vector3 a, Vector3 b, Vector3 c2, Vector3 d2, Color c)
            {
                Dots(a, b, c, 12); Dots(b, c2, c, 12); Dots(c2, d2, c, 12); Dots(d2, a, c, 12);
            }

            void Dots(Vector3 a, Vector3 b, Color c, int n)
            {
                for (int i = 0; i <= n; i++)
                {
                    Vector3 s = Ctx.Camera.WorldToScreenPoint(Vector3.Lerp(a, b, i / (float)n));
                    if (s.z > 0f) d.Fill(new Rect(s.x - 5f, s.y - 5f, 10f, 10f), c);
                }
            }

            void Label(string text, Vector3 at, Color c)
            {
                Vector3 s = Ctx.Camera.WorldToScreenPoint(at);
                if (s.z <= 0f) return;
                float w = HudFont.Width(text, 6f);
                s.x = Mathf.Clamp(s.x, w / 2f + 40f, LabConst.OutWidth - w / 2f - 40f);
                d.Fill(new Rect(s.x - w / 2f - 14f, s.y - 12f, w + 28f, 54f), Ink);
                HudFont.Draw(d, text, s.x - w / 2f, s.y, 6f, c);
            }
        }

        // ------------------------------------------------------------------ textures painted in code

        static Color32 C(int r, int g, int b) => PixelPaint.Rgb(r, g, b);

        Texture2D Plain(Color32 c) => new PixelPaint(2, 2).Fill(c).ToTexture(Ctx);

        Texture2D Moss()
        {
            var p = new PixelPaint(48, 48);
            var r = new System.Random(9);
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                {
                    double n = r.NextDouble();
                    p.Set(x, y, n < 0.08 ? C(150, 170, 120) : n < 0.35 ? C(70, 104, 84) : C(84, 120, 94));
                }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D PathStone()
        {
            var p = new PixelPaint(20, 20).Fill(C(150, 156, 170));
            var r = new System.Random(5);
            p.Map((x, y, c) => r.NextDouble() < 0.15 ? C(124, 130, 146) : y > 17 ? C(186, 190, 200) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Bamboo()
        {
            var p = new PixelPaint(8, 60).Fill(C(98, 150, 104));
            p.Rect(0, 0, 2, 60, C(140, 188, 128));
            p.Rect(6, 0, 2, 60, C(70, 112, 82));
            p.Rect(0, 0, 8, 2, C(196, 210, 150));
            p.Rect(0, 2, 8, 1, C(60, 96, 72));
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Leaves(int seed)
        {
            var p = new PixelPaint(90, 70);
            var r = new System.Random(seed);
            for (int i = 0; i < 26; i++)
            {
                float cx = 45f + (float)(r.NextDouble() - 0.5) * 70f, cy = 35f + (float)(r.NextDouble() - 0.5) * 44f;
                float a = (float)r.NextDouble() * Mathf.PI;
                var tip = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.5f - 0.3f) * 16f;
                p.Line(Mathf.RoundToInt(cx), Mathf.RoundToInt(cy), Mathf.RoundToInt(cx + tip.x), Mathf.RoundToInt(cy + tip.y), i % 3 == 0 ? C(150, 196, 130) : C(92, 146, 102), 3);
            }
            p.Outline(C(40, 70, 62));
            return p.ToTexture(Ctx);
        }

        Texture2D Planks(Color32 body, Color32 seam)
        {
            var p = new PixelPaint(40, 40).Fill(body);
            var r = new System.Random(3);
            for (int y = 0; y < 40; y++)
                for (int x = 0; x < 40; x++)
                {
                    if (x % 10 == 0) p.Set(x, y, seam);
                    else if (r.NextDouble() < 0.1) p.Set(x, y, PixelPaint.Shade(body, 0.9f));
                    else if (x % 10 == 1) p.Set(x, y, PixelPaint.Shade(body, 1.12f));
                }
            p.Rect(3, 14, 1, 1, seam);
            p.Rect(26, 31, 1, 1, seam);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Carpet()
        {
            var p = new PixelPaint(40, 40).Fill(C(220, 44, 52));
            p.Map((x, y, c) => (x + y) % 10 == 0 || (x - y + 40) % 10 == 0 ? C(176, 30, 44) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Plaster()
        {
            var p = new PixelPaint(30, 30).Fill(C(196, 160, 128));
            var r = new System.Random(8);
            p.Map((x, y, c) => r.NextDouble() < 0.1 ? C(176, 140, 112) : c);
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Brick()
        {
            var p = new PixelPaint(32, 16).Fill(C(118, 104, 112));
            for (int x = 0; x < 32; x++) { p.Set(x, 0, C(80, 70, 82)); p.Set(x, 8, C(80, 70, 82)); }
            for (int y = 0; y < 8; y++) { p.Set(0, y, C(80, 70, 82)); p.Set(16, y + 8, C(80, 70, 82)); }
            p.Rect(2, 6, 12, 1, C(140, 128, 136));
            p.Rect(18, 14, 12, 1, C(140, 128, 136));
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Books()
        {
            var p = new PixelPaint(60, 40).Fill(C(70, 44, 40));
            var r = new System.Random(12);
            Color32[] spines = { C(220, 44, 52), C(255, 220, 100), C(70, 110, 150), C(96, 140, 96), C(230, 220, 200), C(130, 70, 110) };
            for (int shelf = 0; shelf < 2; shelf++)
            {
                int y0 = shelf * 20 + 2, x = 1;
                while (x < 59)
                {
                    int w = 2 + r.Next(3), h = 12 + r.Next(6);
                    var c = spines[r.Next(spines.Length)];
                    p.Rect(x, y0, w, h, c);
                    p.Rect(x, y0 + h - 2, w, 1, PixelPaint.Shade(c, 0.7f));
                    x += w + (r.NextDouble() < 0.15 ? 2 : 0);
                }
                p.Rect(0, shelf * 20, 60, 2, C(110, 70, 54));
            }
            return p.ToTexture(Ctx, repeat: true);
        }

        Texture2D Disc()
        {
            var p = new PixelPaint(40, 40);
            p.Ellipse(20f, 20f, 19f, 19f, C(200, 200, 200));
            p.Ellipse(20f, 20f, 15f, 15f, C(255, 255, 255));
            return p.ToTexture(Ctx, smooth: true);
        }
    }
}

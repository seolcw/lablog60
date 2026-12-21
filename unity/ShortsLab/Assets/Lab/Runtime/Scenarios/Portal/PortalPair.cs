using UnityEngine;

namespace ShortsLab.Scenarios
{
    /// <summary>A camera placement without a Camera: where it is, where it looks, how wide.</summary>
    public struct CameraPose
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public float Fov;

        public static CameraPose LookAt(Vector3 from, Vector3 target, float fov) =>
            new CameraPose { Position = from, Rotation = Quaternion.LookRotation(target - from), Fov = fov };

        /// <summary>World to camera space, Unity convention (the camera looks down -z).</summary>
        public Matrix4x4 View => Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(Position, Rotation, Vector3.one).inverse;

        public Matrix4x4 Projection(float aspect, float near, float far) => Matrix4x4.Perspective(Fov, aspect, near, far);

        public float Yaw => Rotation.eulerAngles.y;
    }

    /// <summary>
    /// Two doors: you look into the entry, and the room you see is really behind the exit, somewhere else.
    /// Both doors face the same way here, so getting from one to the other is a plain move by Offset.
    ///
    /// The whole trick is two rules:
    ///   1. The portal camera stands where you stand, measured from the other door (PortalCamera).
    ///   2. Its near plane is tilted onto the exit door, so nothing between it and the door is drawn (ClipPlane).
    /// The picture is then looked up at the door's own spot on your screen (Hd2dPortal shader).
    /// </summary>
    public sealed class PortalPair
    {
        public readonly Vector3 Entry;   // bottom center of the entry door
        public readonly Vector3 Exit;    // bottom center of the exit door
        public readonly Vector3 Facing;  // both doors look this way (from the room toward the viewer)

        public PortalPair(Vector3 entry, Vector3 exit, Vector3 facing)
        {
            Entry = entry;
            Exit = exit;
            Facing = facing.normalized;
        }

        public Vector3 Offset => Exit - Entry;

        // Rule 1: copy your camera from the other door.
        public CameraPose PortalCamera(CameraPose you) =>
            new CameraPose
            {
                Position = you.Position + Offset,
                Rotation = you.Rotation,
                Fov = you.Fov,
            };

        /// <summary>A point that walked through the entry comes out here.</summary>
        public Vector3 ThroughEntry(Vector3 p) => p + Offset;

        public Vector3 ThroughExit(Vector3 p) => p - Offset;

        /// <summary>
        /// Rule 2: the exit door's plane in the portal camera's space, keeping only what lies beyond the door.
        /// Pass it to Camera.CalculateObliqueMatrix (Lengyel 2005: the near plane becomes this plane).
        /// </summary>
        public Vector4 ClipPlane(CameraPose portalCamera)
        {
            Vector3 n = -Facing; // points into the room, away from the camera
            Vector3 p = Exit + n * 0.002f;
            var world = new Vector4(n.x, n.y, n.z, -Vector3.Dot(n, p));
            return portalCamera.View.inverse.transpose * world;
        }
    }
}

// WaypointMarker - Copyright (C) 2026 asalehtx
// SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
// Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
// Camera.cs - where the game's camera is and which way it looks.
//
// Decal doesn't say. The game client does: it keeps the camera ("viewer") in its SmartBox object, and the
// client is the same build for everyone on an emulator server (acclient.exe 11.6096, the 2015 end-of-retail
// client), so the SmartBox is found through one fixed pointer. This file only reads: one pointer and 256 bytes,
// with ReadProcessMemory on our own process, which answers "can't" instead of crashing when memory isn't there.
// Nothing is written and nothing is hooked.
//
// What is read (names from the client's own debug symbols, addresses for 11.6096):
//   0x0083DA58            SmartBox *SmartBox::smartbox
//   SmartBox + 0x08       Position viewer:  +0x0C cell id,  +0x10 quaternion w x y z,
//                         +0x20 the same rotation as a 3x3 matrix (m_fl2gv),  +0x44 origin x y z
//   SmartBox + 0xC0       float m_fGameFOV (radians; 90 degrees unless changed)
//   SmartBox + 0xC8       bool m_bUseViewDistance (the field of view is overridden: then it isn't used here)
//   SmartBox + 0xF4       unsigned player_id
// The client renders with exactly these: Render::update_viewpoint takes matrix rows 0-2 as the screen's
// right, 3-5 as the line of sight and 6-8 as the screen's up. How much of the world the screen shows follows
// from the field of view and the screen's shape the way SmartBox and Render::SetFOVInternal work it out:
// the angle from the bottom edge to the top edge is m_fGameFOV / (width / height - 0.1).
//
// Before anything is used it has to add up: the player id must be this character's, the quaternion must be
// a unit one, and the matrix must be the one that quaternion makes. On any other client build those checks
// fail and the plugin carries on the way 1.2 did, without the camera.
using System;
using System.Runtime.InteropServices;

namespace WaypointMarker
{
    /// <summary>The camera: where it is, and its three directions as east / north / up parts.</summary>
    public struct CameraPose
    {
        public AcPos Pos;
        public double Rx, Ry, Rz;       // the screen's right
        public double Fx, Fy, Fz;       // into the screen
        public double Ux, Uy, Uz;       // the screen's up
        public double Fov;              // the game's field-of-view setting in radians; 0 = not known
        // How far the screen reaches from its middle, as tangents: a point this many meters to the right (or up)
        // per meter of depth sits on the screen's right (or top) edge. 0 = not known.
        public double TanRight, TanUp;
        public int ViewWidth, ViewHeight;   // the 3D view in pixels, for /wp status; 0 = not known
    }

    public sealed class GameCamera
    {
        /// <summary>Copies count bytes of the game's memory at address into buffer. False when they can't be read.</summary>
        public delegate bool MemoryReader(uint address, byte[] buffer, int count);

        /// <summary>How memory is read. The offline tests put a made-up memory here.</summary>
        internal static MemoryReader Reader = new MemoryReader(ReadOwnMemory);

        internal const uint SmartBoxPointer = 0x0083DA58;
        internal const int BoxSize = 0x100;
        internal const int CellAt = 0x0C, QuatAt = 0x10, AxesAt = 0x20, OriginAt = 0x44, FovAt = 0xC0, FovOverrideAt = 0xC8, PlayerAt = 0xF4;
        const double Slack = 0.002;     // the client itself accepts a quaternion whose length is off by 0.001

        readonly byte[] pointer = new byte[4];
        readonly byte[] box = new byte[BoxSize];
        readonly double[] m = new double[9], want = new double[9];   // kept, so a read every frame leaves no garbage
        bool dead;                      // memory can't be read at all here (the call itself failed): don't keep trying

        /// <summary>Why the last TryRead said no; empty after a yes.</summary>
        public string Why = "not tried yet";

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadProcessMemory(IntPtr process, IntPtr address, [Out] byte[] buffer, IntPtr size, out IntPtr read);

        static bool ReadOwnMemory(uint address, byte[] buffer, int count)
        {
            IntPtr got;
            return ReadProcessMemory(GetCurrentProcess(), new IntPtr(unchecked((int)address)), buffer, new IntPtr(count), out got)
                && got.ToInt64() == count;
        }

        /// <summary>
        /// The camera right now. playerId is this character's id: the SmartBox must name the same one.
        /// Never throws; false (and Why) when the camera isn't there or doesn't add up.
        /// </summary>
        public bool TryRead(int playerId, out CameraPose pose)
        {
            pose = default(CameraPose);
            if (dead) return false;
            try
            {
                MemoryReader read = Reader;
                if (read == null) return No("no way to read the game's memory");
                if (!read(SmartBoxPointer, pointer, 4)) return No("the game's memory can't be read at the camera's address (not the 2015 client?)");
                uint at = BitConverter.ToUInt32(pointer, 0);
                if (at == 0) return No("the game hasn't set up its 3D view yet");
                if (at < 0x10000 || at > 0xFFFF0000) return No("the camera's address doesn't point anywhere (not the 2015 client?)");
                if (!read(at, box, BoxSize)) return No("the game's memory can't be read where the camera should be (not the 2015 client?)");

                int who = BitConverter.ToInt32(box, PlayerAt);
                if (who == 0) return No("the game hasn't put your character in the world yet");
                if (playerId != 0 && who != playerId) return No("the game's memory isn't laid out the way the 2015 client's is");

                uint cell = BitConverter.ToUInt32(box, CellAt);
                if ((cell >> 16) == 0 || (cell & 0xFFFF) == 0) return No("the camera isn't in the world yet");

                double w = F(QuatAt), x = F(QuatAt + 4), y = F(QuatAt + 8), z = F(QuatAt + 12);
                if (Bad(w) || Bad(x) || Bad(y) || Bad(z) || Math.Abs(w * w + x * x + y * y + z * z - 1.0) > Slack)
                    return No("the camera's rotation doesn't add up");

                // the matrix this quaternion makes, the way the client's Frame::cache fills it in
                want[0] = 1 - 2 * (y * y + z * z); want[1] = 2 * (x * y + w * z); want[2] = 2 * (x * z - w * y);
                want[3] = 2 * (x * y - w * z); want[4] = 1 - 2 * (x * x + z * z); want[5] = 2 * (y * z + w * x);
                want[6] = 2 * (x * z + w * y); want[7] = 2 * (y * z - w * x); want[8] = 1 - 2 * (x * x + y * y);
                for (int i = 0; i < 9; i++)
                {
                    m[i] = F(AxesAt + i * 4);
                    if (Bad(m[i]) || Math.Abs(m[i] - want[i]) > Slack) return No("the camera's rotation doesn't add up");
                }

                double ox = F(OriginAt), oy = F(OriginAt + 4), oz = F(OriginAt + 8);
                if (Bad(ox) || Bad(oy) || Bad(oz) || Math.Abs(ox) > 10000 || Math.Abs(oy) > 10000 || Math.Abs(oz) > 10000)
                    return No("the camera's position doesn't add up");

                pose.Pos = new AcPos(cell, ox, oy, oz);
                pose.Rx = m[0]; pose.Ry = m[1]; pose.Rz = m[2];
                pose.Fx = m[3]; pose.Fy = m[4]; pose.Fz = m[5];
                pose.Ux = m[6]; pose.Uy = m[7]; pose.Uz = m[8];
                double fov = F(FovAt);
                pose.Fov = !Bad(fov) && fov > 0.2 && fov < 3.0 && box[FovOverrideAt] == 0 ? fov : 0;
                Why = "";
                return true;
            }
            catch (Exception ex)
            {
                // the read call itself isn't there (not Windows, or something stranger): no point asking every frame
                dead = true;
                Why = "reading the game's memory failed (" + ex.Message + ")";
                return false;
            }
        }

        /// <summary>
        /// Works out how far the screen reaches (TanRight, TanUp) from the field of view and the 3D view's size
        /// in pixels. Leaves them 0 when either isn't known or the size makes no sense.
        /// </summary>
        public static void SetScreen(ref CameraPose pose, int width, int height)
        {
            pose.TanRight = 0; pose.TanUp = 0; pose.ViewWidth = 0; pose.ViewHeight = 0;
            if (width < 320 || height < 200 || width > 20000 || height > 20000) return;
            double aspect = (double)width / height;
            if (aspect < 0.5 || aspect > 6.0) return;
            pose.ViewWidth = width; pose.ViewHeight = height;
            if (pose.Fov <= 0) return;
            double upDown = pose.Fov / (aspect - 0.1);          // bottom edge to top edge, radians
            if (upDown <= 0.05 || upDown >= 3.0) return;
            pose.TanUp = Math.Tan(upDown * 0.5);
            pose.TanRight = pose.TanUp * aspect;
        }

        bool No(string why)
        {
            Why = why;
            return false;
        }

        double F(int at) { return BitConverter.ToSingle(box, at); }

        static bool Bad(double v) { return double.IsNaN(v) || double.IsInfinity(v); }
    }
}

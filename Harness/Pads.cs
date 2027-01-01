using System;
using System.Runtime.InteropServices;
using MonoMod.RuntimeDetour;

namespace SplitScreenHarness;

/// Virtual Xbox controllers that exist only inside the game process: XInputGetState answers for them.
/// Everything above it, including Rewired's own controller handling, is the real thing.
public static class Pads {
    [Flags] public enum B : ushort { Up = 1, Down = 2, Left = 4, Right = 8, Start = 16, Back = 32, L3 = 64, R3 = 128, LB = 256, RB = 512, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000 }

    [StructLayout(LayoutKind.Sequential)]
    private struct State { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }

    public class Pad {
        public bool On; public B Buttons; public float LX, LY, RX, RY, LT, RT;
        public float RumbleL, RumbleR;
        internal uint packet;
        public void Release() { Buttons = 0; LX = LY = RX = RY = LT = RT = 0f; }
    }
    public static readonly Pad[] All = { new(), new(), new(), new() };
    public static int Calls;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private unsafe delegate uint GetState(uint i, State* s);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private unsafe delegate uint SetState(uint i, ushort* v);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private unsafe delegate uint GetCaps(uint i, uint flags, byte* caps);
    [DllImport("kernel32", CharSet = CharSet.Ansi)] private static extern IntPtr LoadLibrary(string n);
    [DllImport("kernel32", CharSet = CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr h, string n);
    [DllImport("kernel32", EntryPoint = "GetProcAddress")] private static extern IntPtr GetProcOrdinal(IntPtr h, IntPtr n);
    private static readonly System.Collections.Generic.List<object> keep = new();

    /// Real: the system's controllers stay, and the buttons here are added to theirs.
    private static bool real;
    private static GetState before;
    public static unsafe void Install(bool keepReal) {
        real = keepReal;
        foreach (var dll in new[] { "xinput1_4.dll", "xinput1_3.dll", "xinput9_1_0.dll" }) {
            var h = LoadLibrary(dll);
            if (h == IntPtr.Zero) continue;
            if (real) {
                // One of them is enough to see which the game uses.
                var t = GetProcAddress(h, "XInputGetState");
                if (t != IntPtr.Zero && before == null) { GetState f = OnReal; keep.Add(f); var d = new NativeDetour(t, Marshal.GetFunctionPointerForDelegate(f)); keep.Add(d); before = d.GenerateTrampoline<GetState>(); Used = dll; }
                continue;
            }
            Hook(GetProcAddress(h, "XInputGetState"), (GetState) OnGetState);
            if (dll != "xinput9_1_0.dll") Hook(GetProcOrdinal(h, (IntPtr) 100), (GetState) OnGetState);
            Hook(GetProcAddress(h, "XInputSetState"), (SetState) OnSetState);
            Hook(GetProcAddress(h, "XInputGetCapabilities"), (GetCaps) OnGetCaps);
        }
    }

    private static void Hook(IntPtr target, Delegate to) {
        if (target == IntPtr.Zero) return;
        keep.Add(to);
        keep.Add(new NativeDetour(target, Marshal.GetFunctionPointerForDelegate(to)));
    }

    private static short S(float v) => (short) (Math.Max(-1f, Math.Min(1f, v)) * 32767f);

    public static string Used;
    private static unsafe uint OnReal(uint i, State* s) {
        Calls++;
        uint r = before(i, s);
        if (r == 0 && i < 4 && All[i].Buttons != 0) { s->Buttons |= (ushort) All[i].Buttons; s->Packet += ++All[i].packet; }
        return r;
    }

    private static unsafe uint OnGetState(uint i, State* s) {
        Calls++;
        if (i > 3 || !All[i].On) return 1167; // not connected
        var p = All[i];
        *s = new State { Packet = ++p.packet, Buttons = (ushort) p.Buttons, LT = (byte) (p.LT * 255f), RT = (byte) (p.RT * 255f), LX = S(p.LX), LY = S(p.LY), RX = S(p.RX), RY = S(p.RY) };
        return 0;
    }

    private static unsafe uint OnSetState(uint i, ushort* v) {
        if (i > 3 || !All[i].On) return 1167;
        All[i].RumbleL = v[0] / 65535f; All[i].RumbleR = v[1] / 65535f;
        return 0;
    }

    private static unsafe uint OnGetCaps(uint i, uint flags, byte* c) {
        if (i > 3 || !All[i].On) return 1167;
        for (int k = 0; k < 20; k++) c[k] = 0xff;
        c[0] = 1; c[1] = 1; c[2] = 1; c[3] = 0; // type gamepad, subtype gamepad, force feedback
        return 0;
    }
}

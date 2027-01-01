using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace SplitScreenHarness;

/// Development only. Does nothing unless $BRCSS_PORT is set. Takes one command per line on a
/// localhost socket: the path of a compiled snippet, whose static Run() is called in the game.
/// Run may return a value, or an IEnumerator that runs as a coroutine and calls Harness.Reply.
[BepInPlugin("splitscreen.harness", "Split Screen Harness", "0.1.0")]
public class Harness : BaseUnityPlugin {
    public static Harness Instance;
    public static readonly List<string> Errors = new(); // exceptions the game logged
    private static readonly BlockingCollection<(string line, Action<string> reply)> queue = new();
    private static Action<string> replyTo;
    private const char LineBreak = (char) 1; // stands for a line break inside a reply

    private void Awake() {
        // Playing the copy by hand: only the part that keeps it away from Steam and the real saves.
        if (Environment.GetEnvironmentVariable("BRCSS_OFFLINE") == "1") {
            new Harmony("splitscreen.harness").CreateClassProcessor(typeof(Offline)).Patch();
            Logger.LogInfo("offline copy");
            enabled = false;
            return;
        }
        if (!int.TryParse(Environment.GetEnvironmentVariable("BRCSS_PORT"), out int port)) { enabled = false; return; }
        var go = new GameObject("SplitScreenHarness") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        Application.runInBackground = true;
        AudioListener.volume = 0f;
        // In a real Janus session the game's own way to Steam (Goldberg's, there) and the controllers stay.
        bool real = Environment.GetEnvironmentVariable("BRCSS_REAL") == "1";
        if (real) new Harmony("splitscreen.harness").CreateClassProcessor(typeof(WhoThrows)).Patch();
        else new Harmony("splitscreen.harness").PatchAll(typeof(Harness).Assembly);
        Pads.Install(real);
        Application.logMessageReceived += (msg, stack, type) => {
            if (type == LogType.Exception && Errors.Count < 200) Errors.Add(msg + "\n" + stack);
        };
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        new Thread(() => { while (true) { var c = listener.AcceptTcpClient(); new Thread(() => Serve(c)) { IsBackground = true }.Start(); } }) { IsBackground = true }.Start();
        Instance = this;
        go.AddComponent<Pump>();
        Logger.LogInfo("harness listening on " + port);
    }

    private static void Serve(TcpClient client) {
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream);
        using var writer = new StreamWriter(stream) { AutoFlush = true };
        string line;
        while ((line = reader.ReadLine()) != null) {
            using var done = new ManualResetEventSlim();
            string answer = null;
            queue.Add((line, r => { answer = r; done.Set(); }));
            done.Wait();
            writer.WriteLine((answer ?? "null").Replace("\r", "").Replace('\n', LineBreak));
        }
    }

    public static void Reply(object o) { var r = replyTo; replyTo = null; r?.Invoke(o?.ToString()); }

    /// On an object of its own: the game may destroy or disable the loader's.
    public class Pump : MonoBehaviour {
        private void Update() {
            AudioListener.volume = 0f;
            if (replyTo != null || !queue.TryTake(out var item)) return;
            replyTo = item.reply;
            try {
                var asm = Assembly.Load(File.ReadAllBytes(item.line));
                MethodInfo run = null;
                foreach (var t in asm.GetTypes()) run ??= t.GetMethod("Run", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                var r = run.Invoke(null, null);
                if (r is IEnumerator e) StartCoroutine(Guard(e)); else Reply(r);
            } catch (Exception e) { Reply("EXCEPTION " + (e.InnerException ?? e)); }
        }
    }

    private static IEnumerator Guard(IEnumerator e) {
        // Nested steps are run here too: an error in one of them must be answered as well.
        var stack = new Stack<IEnumerator>();
        stack.Push(e);
        while (stack.Count > 0) {
            object cur;
            try { if (!stack.Peek().MoveNext()) { stack.Pop(); continue; } cur = stack.Peek().Current; }
            catch (Exception x) { Reply("EXCEPTION " + x); yield break; }
            if (cur is IEnumerator inner && cur is not CustomYieldInstruction) stack.Push(inner); else yield return cur;
        }
        Reply("done");
    }

    /// Screenshot of the finished frame. Use as: yield return Harness.Shot(path);
    public static IEnumerator Shot(string path) {
        yield return new WaitForEndOfFrame();
        var t = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(path, ImageConversion.EncodeToPNG(t));
        Destroy(t);
    }
}

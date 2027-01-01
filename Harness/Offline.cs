using System.Collections.Generic;
using System.Linq;
using System;
using System.Collections;
using System.IO;
using HarmonyLib;
using Reptile;
using Rewired.Integration.UnityUI;
using UnityEngine;

namespace SplitScreenHarness;

/// Keeps the test copy away from Steam altogether, so it can't reach the real saves, cloud or
/// achievements. Saves are plain files in the test copy's own prefix.
[HarmonyPatch]
internal static class Offline {
    [HarmonyPatch(typeof(SteamManager), nameof(SteamManager.Initialize)), HarmonyPrefix]
    private static bool NoSteam() => false;

    [HarmonyPatch(typeof(APlatform), nameof(APlatform.CreatePlatformInstance)), HarmonyPrefix]
    private static bool Platform(ref APlatform __result) { __result = new TestPlatform(); return false; }

    [HarmonyPatch(typeof(Steamworks.SteamAPI), nameof(Steamworks.SteamAPI.RunCallbacks)), HarmonyPrefix]
    private static bool NoCallbacks() => false;

    [HarmonyPatch(typeof(SteamControllerGuidHandler), "RunSteamInputFrame"), HarmonyPrefix]
    private static bool NoFrame() => false;
    [HarmonyPatch(typeof(SteamControllerGuidHandler), "CacheConnectedSteamInputControllers"), HarmonyPrefix]
    private static bool NoCache() => false;
    [HarmonyPatch(typeof(SteamControllerGuidHandler), "CacheSteamInputTypesByGamepadIndex"), HarmonyPrefix]
    private static bool NoTypes() => false;
}

/// Names whoever throws in the game's update: the game itself only says that somebody did.
[HarmonyPatch]
public static class WhoThrows {
    static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[] { "SendUpdateEvent", "SendFixedUpdateEvent", "SendLateUpdateEvent" }.Select(n => (System.Reflection.MethodBase)AccessTools.Method(typeof(Core), n));
    static bool Prefix(System.Reflection.MethodBase __originalMethod) {
        var name = __originalMethod.Name.Replace("Send", "On").Replace("Event", "");
        if (AccessTools.Field(typeof(Core), name).GetValue(null) is not Delegate all) return false;
        foreach (var d in all.GetInvocationList())
            try { switch (d) { case Core.OnUpdateHandler u: u(); break; case Core.OnFixedUpdateHandler f: f(); break; case Core.OnLateUpdateHandler l: l(); break; } }
            catch (Exception e) { Debug.LogError("THROWN in " + d.Method.DeclaringType.Name + "." + d.Method.Name + " of " + d.Target + ": " + e); }
        return false;
    }
}

public class TestPlatform : APlatform {
    public TestPlatform() {
        platformName = "Test";
        storage = new TestStorage(Application.persistentDataPath);
        user = new TestUser();
        downloadableContent = new DownloadableContentEditor();
        errorHandler = new RegularErrorHandler(Core.Instance.errorQueuePrefab, storage);
    }
    /// The real platform crashes the game here.
    public override void HandleExceptionInGame(Exception e) { Debug.LogException(e); }
    protected override void SetRewiredEventSystemParameters(RewiredStandaloneInputModule m) { m.allowMouseInput = true; m.allowTouchInput = false; }
}

public class TestId : IUserId {
    public object Identifier => 1u;
    public string UserName => "Test";
    public bool IsValid => true;
    public bool Equals(IUserId o) => o is TestId;
}

public class TestUser : AUser {
    public TestUser() { videoSettingsManager = new VideoSettingsManager(); }
    protected override IUserId GetDefaultUserID() => userId = new TestId();
    protected override IEnumerator LoginUserASync() { isLoggedIn = true; videoSettingsManager.Init(VideoSettingsManager.GetDefaultAvailableVideoOptions()); yield break; }
    protected override void LogoutUser() { isLoggedIn = false; }
    public override void SetUserSettings() { base.SetUserSettings(); SetUserVideoSettings(); }
    public override SystemLanguage GetUserLanguage() => saveManager.Settings.gameplaySettings.currentLanguage;
}

public class TestStorage : AStorage {
    private readonly string root;
    public TestStorage(string dir) : base(dir) { root = Path.Combine(dir, "test-saves"); Directory.CreateDirectory(root); }
    private string At(string name) => Path.Combine(root, name);

    private static void Try(ATransaction t, Action a) {
        try { a(); t.ChangeStatus(ATransaction.TransactionStatus.SUCCESS); }
        catch (FileNotFoundException) { t.ChangeStatus(ATransaction.TransactionStatus.FILE_NOT_FOUND); }
        catch (Exception e) { Debug.Log("test storage: " + e); t.ChangeStatus(ATransaction.TransactionStatus.CORRUPTED_DATA); }
    }
    public override void PlatformSaveData<T>(SaveTransaction<T> t) => Try(t, () => { using var f = File.Create(At(t.FileName)); WriteToStream(f, t); });
    public override void PlatformLoadData<T>(LoadTransaction<T> t) => Try(t, () => { using var f = File.OpenRead(At(t.FileName)); ReadFromStream(f, t); });
    public override void PlatformDeleteData(DeleteTransaction t) => Try(t, () => File.Delete(At(t.FileName)));
    public override bool PlatformInitUserSaveData(IUserId id) => true;
    public override void PlatformClearUserSaveData(IUserId id) { }
    public override void PlatformStartNextTransaction() => SetNextTransaction();
    public override void PlatformRetrieveDirectoryInfo(DirectoryInfoTransaction t) => Try(t, () => {
        var l = Directory.GetFiles(root);
        for (int i = 0; i < l.Length; i++) l[i] = Path.GetFileName(l[i]);
        t.DirectoryFileNames = l;
    });
    public override void PlatformCreateDirectory(DirectoryCreateTransaction t) => Try(t, () => { });
    public override void PlatformRenameFile(RenameFileTransaction t) => Try(t, () => { File.Copy(At(t.OldFileName), At(t.NewFileName), true); File.Delete(At(t.OldFileName)); });
}

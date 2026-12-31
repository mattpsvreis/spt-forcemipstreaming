using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using EFT.Settings.Graphics;
using HarmonyLib;
using Il2CppInterop.Runtime;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace ForceMipStreaming
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency("com.sptushonka.core", ">=5.0.0")]
    public class Plugin : BasePlugin
    {
        public const string PluginGuid = "com.dark.forcemipstreaming";
        public const string PluginName = "ForceMipStreaming";
        public const string PluginVersion = "1.0.2";
        public const string PluginAuthor = "Dark";

        internal const float ForcedBudgetMb = 1024f;
        internal const float SettleSeconds = 0.35f;
        internal const float LocationWaitTimeout = 30f;

        internal static Plugin Instance;
        internal static ManualLogSource Logger;
        internal static GraphicsSettingsController Controller;
        internal static ForceMipHost Host;
        internal static bool LoggedOn;
        internal static bool LoggedOff;
        internal static bool HoldOffUntilNextRaid;
        static IntPtr _holdFromGame;
        static bool _forcing;
        static float _idleSince = -1f;
        static ulong _seenUploads = ulong.MaxValue;

        public override void Load()
        {
            Instance = this;
            Logger = base.Log;
            try { Il2CppInjection.RegisterAll(typeof(Plugin).Assembly, base.Log); }
            catch (Exception ex) { Logger.LogError($"IL2CPP types not registered: {ex}"); }

            TryPatch("CreateBindings", () => new CreateBindingsPatch().Enable());
            TryPatch("SetMipStreaming", () => new SetMipStreamingPatch().Enable());
            TryPatch("ChangeMipStreaming", () => new ChangeMipStreamingPatch().Enable());
            TryPatch("ChangeTexturesQuality", () => new ChangeTexturesQualityPatch().Enable());
            TryPatch("LocationSelect", () => new LocationSelectPatch().Enable());
            TryPatch("Transit", () => new TransitPatch().Enable());
            TryPatch("LocalGameStop", () => new LocalGameStopPatch().Enable());
            TryPatch("GameSessionEnd", () => new GameSessionEndPatch().Enable());
            TryPatch("HideoutHide", () => new HideoutHidePatch().Enable());
            TryPatch("HideoutUnload", () => new HideoutUnloadPatch().Enable());

            AddComponent<ForceMipHost>();
            // Menu bundle unloads deadlock if mip streaming is active. Keep it off until a raid
            // exists, which is also when Shoreline needs the lower texture memory.
            ForceOff("plugin load");
            Logger.LogInfo($"{PluginName} {PluginVersion} loaded");
        }

        static void TryPatch(string name, Action enable)
        {
            try { enable(); }
            catch (Exception ex) { Logger.LogError($"Patch {name} failed: {ex.InnerException?.Message ?? ex.Message}"); }
        }

        internal static bool RaidActive()
        {
            try
            {
                if (!Singleton<AbstractGame>.Instantiated || Singleton<AbstractGame>.Instance == null)
                    return false;
                // Hideout and narrate also create an AbstractGame. They are menu scenes, and
                // location select still unloads menu bundles after leaving them.
                if (IsMenuGame(Singleton<AbstractGame>.Instance) || HideoutWorldActive())
                    return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsMenuGame(AbstractGame game)
        {
            if (game == null) return false;
            try
            {
                return game.TryCast<HideoutGame>() != null || game.TryCast<NarrateGame>() != null;
            }
            catch
            {
                return false;
            }
        }

        internal static bool HideoutWorldActive()
        {
            try
            {
                if (!Singleton<GameWorld>.Instantiated) return false;
                var world = Singleton<GameWorld>.Instance;
                if (world == null) return false;
                if (world.TryCast<HideoutGameWorld>() != null) return true;
                var location = world.LocationId;
                return location != null && location.Equals("hideout", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        internal static bool GameStopping()
        {
            try
            {
                if (!RaidActive()) return false;
                var status = Singleton<AbstractGame>.Instance.Status;
                return status == GameStatus.Stopping
                    || status == GameStatus.SoftStopping
                    || status == GameStatus.Stopped;
            }
            catch
            {
                return false;
            }
        }

        internal static IntPtr CurrentGamePtr()
        {
            try
            {
                if (!RaidActive()) return IntPtr.Zero;
                return Singleton<AbstractGame>.Instance.Pointer;
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        internal static bool ShouldStream()
        {
            if (HoldOffUntilNextRaid)
            {
                var current = CurrentGamePtr();
                // Stay off for the raid that started the unload, and through the gap
                // before the next raid object exists.
                if (current == IntPtr.Zero || current == _holdFromGame || GameStopping())
                    return false;

                HoldOffUntilNextRaid = false;
                _holdFromGame = IntPtr.Zero;
            }

            return RaidActive() && !GameStopping();
        }

        internal static void BeginUnloadGuard(string reason)
        {
            HoldOffUntilNextRaid = true;
            _holdFromGame = CurrentGamePtr();
            ForceOff(reason);
        }

        internal static bool StreamingBusy()
        {
            if (!QualitySettings.streamingMipmapsActive) return false;
            return Texture.streamingTexturePendingLoadCount > 0
                || Texture.streamingTextureLoadingCount > 0
                || Texture.streamingMipmapUploadCount != _seenUploads;
        }

        internal static void NoteStreamingState()
        {
            bool busy = StreamingBusy();
            _seenUploads = Texture.streamingMipmapUploadCount;
            if (busy) _idleSince = -1f;
            else if (_idleSince < 0f) _idleSince = Time.unscaledTime;
        }

        internal static bool StreamingSettled()
        {
            NoteStreamingState();
            return _idleSince >= 0f && Time.unscaledTime - _idleSince >= SettleSeconds;
        }

        internal static void SyncStreaming(string reason)
        {
            if (ShouldStream()) ForceOn(reason);
            else ForceOff(reason);
        }

        // QualitySettings only. SetMipStreaming calls ChangeTexturesQuality, so calling it from a
        // ChangeTexturesQuality patch recurses until the stack guard fires.
        internal static void ForceOn(string reason)
        {
            if (_forcing) return;
            _forcing = true;
            try
            {
                QualitySettings.streamingMipmapsActive = true;
                if (QualitySettings.streamingMipmapsMemoryBudget < ForcedBudgetMb)
                    QualitySettings.streamingMipmapsMemoryBudget = ForcedBudgetMb;
                QualitySettings.streamingMipmapsAddAllCameras = true;
                if (QualitySettings.streamingMipmapsMaxFileIORequests < 768)
                    QualitySettings.streamingMipmapsMaxFileIORequests = 768;

                if (QualitySettings.streamingMipmapsActive)
                {
                    if (!LoggedOn)
                    {
                        LoggedOn = true;
                        LoggedOff = false;
                        Logger.LogInfo($"Mip streaming forced on ({reason}). budget={QualitySettings.streamingMipmapsMemoryBudget:0} MB");
                    }
                }
                else
                {
                    Logger.LogWarning($"Mip streaming still off after force ({reason})");
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Force mip streaming failed ({reason}): {ex.Message}");
            }
            finally
            {
                _forcing = false;
            }
        }

        internal static void ForceOff(string reason)
        {
            if (_forcing) return;
            _forcing = true;
            try
            {
                if (QualitySettings.streamingMipmapsActive)
                    QualitySettings.streamingMipmapsActive = false;

                if (!QualitySettings.streamingMipmapsActive)
                {
                    if (!LoggedOff)
                    {
                        LoggedOff = true;
                        LoggedOn = false;
                        Logger.LogInfo($"Mip streaming held off ({reason}) until raid load.");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Hold mip streaming off failed ({reason}): {ex.Message}");
            }
            finally
            {
                _forcing = false;
            }
        }
    }

    public class ForceMipHost : MonoBehaviour
    {
        public ForceMipHost(IntPtr pointer) : base(pointer) { }

        void Awake()
        {
            Plugin.Host = this;
        }

        void Update()
        {
            Plugin.SyncStreaming("watchdog");
            Plugin.NoteStreamingState();
            LocationSelectPatch.Tick();
        }
    }

    sealed class CreateBindingsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GraphicsSettingsController), "CreateBindings");

        [PatchPostfix]
        public static void Postfix(GraphicsSettingsController __instance)
        {
            Plugin.Controller = __instance;
            Plugin.SyncStreaming("CreateBindings");
        }
    }

    sealed class SetMipStreamingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GraphicsSettingsController), "SetMipStreaming");

        [PatchPrefix]
        public static void Prefix(ref bool value)
        {
            if (Plugin.ShouldStream()) value = true;
            else if (Plugin.HoldOffUntilNextRaid) value = false;
        }
    }

    sealed class ChangeMipStreamingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GraphicsSettingsController), "ChangeMipStreaming");

        [PatchPrefix]
        public static void Prefix(ref bool value)
        {
            if (Plugin.ShouldStream()) value = true;
            else if (Plugin.HoldOffUntilNextRaid) value = false;
        }
    }

    sealed class ChangeTexturesQualityPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GraphicsSettingsController), "ChangeTexturesQuality");

        [PatchPrefix]
        public static void Prefix(GraphicsSettingsController __instance, ref bool mipStreamingIsOn)
        {
            Plugin.Controller = __instance;
            if (Plugin.ShouldStream()) mipStreamingIsOn = true;
            else if (Plugin.HoldOffUntilNextRaid) mipStreamingIsOn = false;
        }
    }

    // Transit unloads the current map the same way location select unloads menu bundles.
    // Drop streaming before that unload starts, then leave it off until the next raid exists.
    sealed class TransitPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(LocalTransitController), "Transit");

        [PatchPrefix]
        public static void Prefix()
        {
            Plugin.BeginUnloadGuard("transit");
        }
    }

    sealed class LocalGameStopPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(LocalGame), "Stop");

        [PatchPrefix]
        public static void Prefix()
        {
            Plugin.BeginUnloadGuard("raid stop");
        }
    }

    sealed class GameSessionEndPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Player), "OnGameSessionEnd", new[] { typeof(ExitStatus), typeof(float), typeof(string), typeof(string) });

        [PatchPrefix]
        public static void Prefix()
        {
            Plugin.BeginUnloadGuard("raid end");
        }
    }

    sealed class HideoutHidePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(TarkovApplication.HideoutController), "HideHideout");

        [PatchPrefix]
        public static void Prefix()
        {
            Plugin.ForceOff("hideout hide");
        }
    }

    sealed class HideoutUnloadPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(TarkovApplication.HideoutController), "UnloadHideout");

        [PatchPrefix]
        public static void Prefix()
        {
            Plugin.BeginUnloadGuard("hideout unload");
        }
    }

    // If streaming is somehow still on in the menu, hold location select until it looks idle.
    // The real menu guard is keeping streaming off until raid load.
    sealed class LocationSelectPatch : ModulePatch
    {
        static bool _passthrough;
        static MatchmakerOperation _pending;
        static float _waitStarted;

        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(MatchmakerOperation), "_ShowMatchmakerSideSelectionInternal_b__35_0");

        [PatchPrefix]
        public static bool Prefix(MatchmakerOperation __instance)
        {
            if (!Plugin.ShouldStream())
                Plugin.ForceOff("location select");

            if (_passthrough || !QualitySettings.streamingMipmapsActive || Plugin.StreamingSettled())
                return true;

            if (_pending == null)
            {
                _pending = __instance;
                _waitStarted = Time.unscaledTime;
                Plugin.Logger.LogInfo(
                    $"Location select waiting for mip streaming to finish. pending={Texture.streamingTexturePendingLoadCount} loading={Texture.streamingTextureLoadingCount} uploads={Texture.streamingMipmapUploadCount}");
            }
            return false;
        }

        internal static void Tick()
        {
            if (_pending == null) return;

            bool timeout = Time.unscaledTime - _waitStarted >= Plugin.LocationWaitTimeout;
            if (!Plugin.StreamingSettled() && !timeout) return;

            if (timeout)
                Plugin.Logger.LogWarning("Location select wait timed out; opening anyway.");
            else
                Plugin.Logger.LogInfo("Mip streaming idle; opening location select.");

            var op = _pending;
            _pending = null;
            _passthrough = true;
            try
            {
                op._ShowMatchmakerSideSelectionInternal_b__35_0();
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogError($"Location select failed after wait: {ex}");
            }
            finally
            {
                _passthrough = false;
            }
        }
    }
}

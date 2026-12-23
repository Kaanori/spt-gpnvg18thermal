// ---------------------------------------------------------------
//  GPNVG-18 Thermal - client part
//
//  The GPNVG-18 model carries the Unity component
//  EFT.Visual.NightVisionDevice. It only switches the little light
//  on the tubes, but for that it firmly asks for the item's
//  NightVisionComponent:
//
//      _nightVision = item.GetItemComponent<NightVisionComponent>();
//      _subscription = _nightVision.Togglable.OnChanged.Bind(...)
//
//  Our goggles are a ThermalVision and don't have this
//  component -> NullReferenceException -> the whole helmet including goggles
//  is not built (log: "Failed to create item ... NFM HJELM").
//
//  Remedy: if the night vision component is missing, we hang the light
//  on the toggle of the thermal component. For all real
//  night vision devices the original runs unchanged.
//
//  Since 1.1.0 the plugin also draws the housing mask itself
//  (on/off and adjustable in the F12 menu) - see Maske.cs.
// ---------------------------------------------------------------
using BepInEx.Unity.IL2CPP;
using SPTushonka.Reflection.Patching;
using System.Reflection;
using System;
using System.IO;
using BepInEx;
using EFT.InventoryLogic;
using EFT.Visual;
using HarmonyLib;

namespace GPNVG18ThermalClient
{
    // GUID = the one registered on the Forge (the Forge file check requires it
    // exactly). Up to 1.1.0 the plugin was called "com.kaan.gpnvg18thermal.client" -
    // so the cfg has a different name too; AlteEinstellungenUebernehmen() fetches it.
    [BepInPlugin(Guid, "GPNVG-18 Thermal (Client)", "2.0.0")]
    public class Plugin : BasePlugin
    {
        public const string Guid = "com.kaan.gpnvg18thermal";
        private const string AlteGuid = "com.kaan.gpnvg18thermal.client";

        public override void Load()
        {
            AlteEinstellungenUebernehmen();
            Maske.Binden(Config, Log);
            new InitPatch().Enable();
            new MaskePatch().Enable();
            Log.LogInfo("NightVisionDevice patch and housing mask active");
        }

        // One-time: if the new cfg doesn't exist yet but the old one (up to 1.1.0) does,
        // the old one is taken over and then renamed to *.migrated.
        private void AlteEinstellungenUebernehmen()
        {
            try
            {
                string neu = Config.ConfigFilePath;
                string alt = Path.Combine(Path.GetDirectoryName(neu), AlteGuid + ".cfg");
                if (File.Exists(neu) || !File.Exists(alt))
                    return;
                File.Copy(alt, neu);
                Config.Reload();
                File.Move(alt, alt + ".migrated");
                Log.LogInfo("Settings taken over from " + AlteGuid + ".cfg");
            }
            catch (Exception e)
            {
                Log.LogWarning("Could not take over the old settings: " + e.Message);
            }
        }
    }

    internal class InitPatch : ModulePatch
    {
    	protected override MethodBase GetTargetMethod()
    	{
    		return AccessTools.Method(typeof(NightVisionDevice), nameof(NightVisionDevice.Init));
    	}

        [PatchPrefix]
        private static bool Prefix(NightVisionDevice __instance, Item item)
        {
            if (item.GetItemComponent<NightVisionComponent>() != null)
                return true;   // real night vision device: let the original run

            var waerme = item.GetItemComponent<ThermalVisionComponent>();
            var licht = __instance._light;
            if (waerme == null)
            {
                // Neither - light off. Empty subscription instead of null: Deinit() calls it
                // unchecked (Deinit itself can't be patched in 5.0, shared code).
                if (licht != null) licht.enabled = false;
                __instance._subscription = new Action(() => { });
                return false;
            }

            var schalter = waerme.Togglable;
            __instance._subscription = schalter.OnChanged.Bind(new Action(() =>
            {
                if (licht != null) licht.enabled = schalter.On;
            }));
            return false;
        }
    }
}

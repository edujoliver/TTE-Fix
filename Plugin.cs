using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace TTE_Fix
{
    // Patch for the FirstPerson.EVABoundFix NullReferenceException loop
    // in the Through-The-Eyes mod.
    //
    // FirstPersonEVA.Update() runs every frame and, whenever the active
    // vessel changes, calls EVABoundFix.Hook(eva). Hook builds a new
    // EVABoundFix instance, whose constructor touches several KFSM fields
    // (On_bound_fall, On_bound_land, st_bound_fl). With some custom EVA
    // suits or specific game states those fields are still null, so the
    // ctor throws NREs that get logged hundreds of times per second.
    //
    // The constructor is private; instead of patching it directly, this
    // patches the public Hook entry point with a Prefix that validates
    // the relevant fields and skips Hook entirely if any of them is null.

    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class Plugin : MonoBehaviour
    {
        const string HARMONY_ID = "tte.fix";
        static bool patched;

        void Start()
        {
            if (patched) return;
            patched = true;

            try
            {
                var type = AccessTools.TypeByName("FirstPerson.EVABoundFix");
                if (type == null)
                {
                    // Through-The-Eyes not installed
                    return;
                }

                var hook = AccessTools.Method(type, "Hook");
                if (hook == null)
                {
                    Debug.LogError("[TTE_Fix] EVABoundFix.Hook not found");
                    return;
                }

                var harmony = new Harmony(HARMONY_ID);
                var prefix = new HarmonyMethod(typeof(Plugin).GetMethod(nameof(HookPrefix),
                    BindingFlags.NonPublic | BindingFlags.Static));
                harmony.Patch(hook, prefix: prefix);

                Debug.Log("[TTE_Fix] patched EVABoundFix.Hook");
            }
            catch (Exception ex)
            {
                Debug.LogError("[TTE_Fix] patch failed: " + ex);
            }
        }

        // Returning false skips the original Hook. The constructor would
        // throw on the first null field; rather than wrapping each access
        // in a try/catch we just refuse to call Hook unless every field
        // it needs is in a usable state.
        static bool HookPrefix(KerbalEVA eva)
        {
            try
            {
                if (eva == null)
                {
                    LogOnce("[TTE_Fix] skipped Hook: eva is null");
                    return false;
                }

                if (eva.vessel == null)
                {
                    LogOnce("[TTE_Fix] skipped Hook: eva.vessel is null");
                    return false;
                }

                var t = typeof(KerbalEVA);

                if (AccessTools.Field(t, "On_bound_fall")?.GetValue(eva) == null)
                {
                    LogOnce("[TTE_Fix] skipped Hook: On_bound_fall is null");
                    return false;
                }

                if (AccessTools.Field(t, "On_bound_land")?.GetValue(eva) == null)
                {
                    LogOnce("[TTE_Fix] skipped Hook: On_bound_land is null");
                    return false;
                }

                if (AccessTools.Field(t, "st_bound_fl")?.GetValue(eva) == null)
                {
                    LogOnce("[TTE_Fix] skipped Hook: st_bound_fl is null");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                LogOnce("[TTE_Fix] prefix check threw, skipping Hook: " + ex.Message);
                return false;
            }
        }

        // Per-message log dedup. Without this any state that triggers the
        // skip path would spam at ~60 messages per second.
        static readonly HashSet<string> seen = new HashSet<string>();
        static void LogOnce(string message)
        {
            if (seen.Add(message)) Debug.Log(message);
        }
    }
}

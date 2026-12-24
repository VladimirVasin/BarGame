using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Fit the publican once, retaining the worker rig, materials and service sockets.</summary>
    internal static class BarBartenderFittings
    {
        internal static readonly Dictionary<string, Color> Dyes = new()
        {
            ["CLO_Outer_workBody"] = new Color32(52, 67, 69, 255),
            ["CLO_Outer_workPocket.L"] = new Color32(52, 67, 69, 255),
            ["CLO_Outer_workPocket.R"] = new Color32(52, 67, 69, 255),
            ["CLO_Outer_workPocketFlap.L"] = new Color32(47, 59, 60, 255),
            ["CLO_Outer_workPocketFlap.R"] = new Color32(47, 59, 60, 255),
            ["CLO_ApronPanel"] = new Color32(147, 104, 73, 255),
            ["CLO_ApronPocket"] = new Color32(113, 77, 56, 255),
            ["CLO_ApronStrap.L"] = new Color32(102, 71, 52, 255),
            ["CLO_ApronStrap.R"] = new Color32(102, 71, 52, 255)
        };

        internal static SkinnedMeshRenderer Fit(VillageResidentPresentation actor)
        {
            var source = Resources.Load<GameObject>("Bar/Publican");
            if (!source) throw new InvalidOperationException("Missing publican fittings.");
            return CounterWorkerFittings.Fit(actor, source, "CLO_Outer_work");
        }
    }
}

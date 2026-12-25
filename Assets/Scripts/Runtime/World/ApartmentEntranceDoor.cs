using System;
using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>One fixed-metre authored apartment door shared by Home and the warehouse entrance.</summary>
    public static class ApartmentEntranceDoor
    {
        public const float FrameWidth = 1.32f;
        public const float FrameHeight = 2.3f;
        public const float FrameDepth = .22f;
        public static IReadOnlyList<string> PartNames { get; } = Array.AsReadOnly(new[]
        {
            "Home Exit Door", "Home Entry Door Recessed Panels", "Home Entry Door Panel Mouldings",
            "Home Entry Door Frame", "Home Entry Door Architraves", "Home Entry Door Threshold",
            "Home Entry Door Hinges", "Home Entry Door Handle Plates", "Home Entry Door Levers",
            "Home Entry Door Peephole", "Home Entry Door Hardware Insets", "Home Entry Door Edge Wear"
        });

        // The isolated exit and its reverse side have no Home day controller.
        internal static void ApplyFinalWear(GameObject door)
        {
            var library = HomeInteriorModelLibrary.Load();
            var block = new MaterialPropertyBlock();
            foreach (var renderer in door.GetComponentsInChildren<MeshRenderer>(true))
            {
                var part = library.Binding(renderer.name);
                if (!Enum.TryParse(part.sheet, out HomeSurfaceKind kind)) continue;
                var chart = SurfaceDamageLibrary.Resolve("home", part.name, renderer.name, kind.ToString());
                renderer.GetPropertyBlock(block);
                SurfaceDamageLibrary.Apply(renderer, block, chart, door.transform, 1f, renderer.sharedMaterial);
                renderer.SetPropertyBlock(block);
            }
        }

        public static GameObject Create(Transform parent, Vector3 localPosition, string name)
        {
            var door = new GameObject(name);
            door.transform.SetParent(parent, false);
            door.transform.localPosition = localPosition;
            HomeInteriorModelLibrary library = HomeInteriorModelLibrary.Load();
            foreach (string partName in PartNames)
            {
                HomeAuthoredPart part = library.Binding(partName);
                GameObject model = HomeAuthoredVisualFactory.Place(part, partName, door.transform,
                    part.Position, Vector3.one);
                model.transform.localRotation = Quaternion.Euler(part.Rotation);
                if (partName == "Home Exit Door")
                {
                    // Place() supplies visuals only. Keep the closed leaf solid
                    // for every consumer, independently of its interaction trigger.
                    BoxCollider leaf = model.AddComponent<BoxCollider>();
                    leaf.size = part.Size;
                }
            }
            return door;
        }
    }
}

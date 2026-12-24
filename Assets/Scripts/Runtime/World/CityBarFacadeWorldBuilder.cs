using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    /// <summary>
    /// Places the complete passive, collider-free pub exterior. City and the
    /// bounded Home exterior share the same fixed-metre authored building;
    /// gameplay entrances and logical collision remain plan-owned.
    ///
    /// Its source origin is the gameplay door, local +X faces the street and
    /// local Z runs across the frontage. The imported door anchor is measured
    /// in world space before the FBX hierarchy is flattened, so the importer's
    /// 100/0.01 unit conversion cannot move the building away from the route.
    /// </summary>
    public static class CityBarFacadeWorldBuilder
    {
        private static readonly int BaseColorId =
            Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId =
            Shader.PropertyToID("_Color");
        private static readonly int BaseMapId =
            Shader.PropertyToID("_BaseMap");
        private static readonly int SmoothnessId =
            Shader.PropertyToID("_Smoothness");
        private static readonly int MetallicId =
            Shader.PropertyToID("_Metallic");

        public static void BuildCity(
            Transform parent,
            BuildingLot lot)
        {
            Validate(parent, lot);
            Build(
                parent,
                lot.DoorPosition,
                ResolveDirection(lot),
                lot.BarId, city: true);
        }

        public static void BuildHomeExterior(
            Transform parent,
            HomeExteriorContextPlan context,
            BuildingLot lot)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            Validate(parent, lot);
            Build(
                parent,
                PlayerHomeBalconyGeometry.ToHomeLocal(
                    context.PlayerHome,
                    lot.DoorPosition),
                PlayerHomeBalconyGeometry.ToHomeLocalDirection(
                    context.PlayerHome,
                    ResolveDirection(lot)),
                lot.BarId);
        }

        private static void Build(
            Transform parent,
            Vector3 doorPosition,
            Vector3 direction,
            string barId, bool city = false)
        {
            direction.y = 0f;
            direction.Normalize();

            GameObject prefab = BarModelResources.LoadFacadePrefab();
            if (prefab == null)
            {
                throw new InvalidOperationException(
                    "The bar exterior model is missing. Run " +
                    "tools/build-bar-3d-model.py through Blender, then " +
                    "Bar Promenade/Bar/Build Runtime Prefabs.");
            }

            GameObject instance = Object.Instantiate(prefab, parent);
            instance.name = $"Bar Exterior {barId}";
            instance.transform.localPosition = doorPosition;
            // The model is authored with +X outward. LookRotation maps local
            // +Z to its first argument, so direction x up is the forward that
            // makes the imported local +X land on the lot frontage.
            instance.transform.localRotation =
                Quaternion.LookRotation(
                    Vector3.Cross(direction, Vector3.up),
                    Vector3.up);
            instance.transform.localScale = Vector3.one;

            BarAssetRegistry registry =
                instance.GetComponent<BarAssetRegistry>();
            if (registry == null)
            {
                throw new InvalidOperationException(
                    "The bar exterior prefab has no BarAssetRegistry.");
            }

            if (!registry.TryGetAnchor(
                    "exterior_door",
                    out Transform doorAnchor))
            {
                throw new InvalidOperationException(
                    "The bar exterior has no exterior_door anchor.");
            }

            // Never read localPosition from an FBX anchor. Unity imports the
            // authoring root at 100 and each child at 0.01; only the measured
            // world point survives that split unchanged.
            Vector3 targetDoor = parent.TransformPoint(doorPosition);
            instance.transform.position += targetDoor - doorAnchor.position;
            if (city)
            {
                CityWallOcclusion.AttachPub(instance.transform);
                // Lower front edge of Bar Entrance Canopy, clear of the inset.
                CityRainDripEdge.Add(instance.transform, new Vector3(1.065f, 2.59f, -1.32f),
                    new Vector3(1.065f, 2.59f, 1.32f));
            }
            CityRainRunoffSite.AddLocalOutlet(instance.transform, new Vector3(-.02f, -.003f, -5.86f), Vector3.down, .058f);
            CityRainRunoffSite.AddLocalOutlet(instance.transform, new Vector3(-8.52f, -.003f, 5.88f), Vector3.down, .054f);
            CityRainRunoffSite.AddLocalOutlet(instance.transform, new Vector3(-13.39f, -.003f, -5.18f), Vector3.down, .054f);

            if (!registry.TryGetAnchor(
                    "sign_pivot",
                    out Transform signAnchor))
            {
                throw new InvalidOperationException(
                    "The bar exterior has no sign_pivot anchor.");
            }

            Transform marker = BuildMarker(
                parent,
                barId,
                parent.InverseTransformPoint(signAnchor.position),
                Quaternion.Inverse(parent.rotation) *
                instance.transform.rotation,
                out BarBuildingMarker markerComponent);
            Vector3 signOffset =
                signAnchor.position - doorAnchor.position;

            var groundWindows = new List<Renderer>();
            foreach (BarPartBinding binding in registry.Parts)
            {
                Renderer renderer = binding?.Renderer;
                if (renderer == null)
                {
                    continue;
                }

                Transform part = renderer.transform;
                bool sign = binding.Group != null &&
                    binding.Group.StartsWith(
                        BarAssetRegistry.PivotGroupPrefix,
                        StringComparison.Ordinal);
                Transform destination = sign && marker != null
                    ? marker
                    : parent;
                if (sign && marker == null)
                {
                    Object.DestroyImmediate(part.gameObject);
                    continue;
                }

                if (sign)
                {
                    // Sign meshes are authored around their own zero and the
                    // anchor carries the hanging point. Move them to that
                    // point before preserving their imported world scale.
                    part.position += signOffset;
                }

                //  KeepWorld: an imported FBX splits its unit conversion
                //  across the hierarchy - the authoring root arrives scaled
                //  100 and every part scaled 0.01 - so lifting a part out
                //  without preserving its world transform shrinks it by a
                //  hundred.
                part.SetParent(destination, true);
                ApplyAppearance(binding, renderer);
                CitySurfaceLibrary.ApplyBarFacade(renderer, binding.SourceName);
                if (binding.Role == "exterior_window_ground")
                {
                    groundWindows.Add(renderer);
                }

                if (sign && markerComponent != null)
                {
                    markerComponent.RegisterSignPart(
                        part.gameObject,
                        string.Equals(
                            binding.SourceName,
                            "Bar Sign Panel",
                            StringComparison.Ordinal));
                }
            }

            var hours = new GameObject($"Bar {barId} Window Hours");
            hours.transform.SetParent(parent, false);
            hours.AddComponent<BarFacadeHoursPresentation>().Initialize(groundWindows);
            Object.DestroyImmediate(instance);
        }

        /// <summary>
        /// Hangs the blade sign's own object at the imported semantic anchor.
        /// </summary>
        private static Transform BuildMarker(
            Transform parent,
            string barId,
            Vector3 markerPosition,
            Quaternion markerRotation,
            out BarBuildingMarker markerComponent)
        {
            var markerObject = new GameObject("Bar Landmark Marker");
            markerObject.transform.SetParent(parent, false);
            markerObject.transform.localPosition = markerPosition;
            markerObject.transform.localRotation = markerRotation;
            markerComponent =
                markerObject.AddComponent<BarBuildingMarker>();
            markerComponent.Initialize(barId);
            return markerObject.transform;
        }

        private static void ApplyAppearance(
            BarPartBinding binding,
            Renderer renderer)
        {
            string role = binding.Role ?? string.Empty;
            if (role == "exterior_window_ground")
            {
                renderer.sharedMaterial =
                    CityWindowAppearance.ResolveLitMaterial(
                        CityWindowFamily.Bar);
                CityWindowAppearance.ApplyAuthoredGlassPane(renderer);
                return;
            }

            if (role == "exterior_window_upper_warm")
            {
                renderer.sharedMaterial =
                    CityWindowAppearance.ResolveLitMaterial(
                        CityWindowFamily.Bar);
                CityWindowAppearance.ApplyAuthoredGlassPane(renderer);
                return;
            }

            Color tint = binding.Tint.Resolve();
            if (role == "exterior_window_upper_dark")
            {
                ApplyFlat(renderer, tint, 0.18f, 0f);
                return;
            }

            if (BarExteriorSurfaceAppearance.TryResolveSheet(
                    binding.Sheet,
                    out BarExteriorSurfaceKind surface))
            {
                BarExteriorSurfaceAppearance.Apply(
                    renderer,
                    surface,
                    tint);
                return;
            }

            bool metal = role == "exterior_metal";
            ApplyFlat(
                renderer,
                tint,
                metal ? 0.24f : 0.10f,
                metal ? 0.38f : 0f);
        }

        private static Vector3 ResolveDirection(BuildingLot lot)
        {
            return new Vector3(
                lot.FrontageDirection.x,
                0f,
                lot.FrontageDirection.y);
        }

        private static void ApplyFlat(
            Renderer renderer,
            Color tint,
            float smoothness,
            float metallic)
        {
            renderer.sharedMaterial = RuntimePrimitiveFactory.DefaultMaterial;
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            properties.SetTexture(BaseMapId, Texture2D.whiteTexture);
            properties.SetColor(BaseColorId, tint);
            properties.SetColor(ColorId, tint);
            properties.SetFloat(SmoothnessId, smoothness);
            properties.SetFloat(MetallicId, metallic);
            renderer.SetPropertyBlock(properties);
        }

        private static void Validate(
            Transform parent,
            BuildingLot lot)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (lot == null)
            {
                throw new ArgumentNullException(nameof(lot));
            }

            if (!lot.IsBar ||
                !lot.HasRoadFrontage)
            {
                throw new ArgumentException(
                    "A passive bar exterior requires a bar lot with street frontage.",
                    nameof(lot));
            }
        }
    }
}

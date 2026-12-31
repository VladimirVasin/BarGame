using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Only the seated Faust meshes and skin are needed in the stairwell.
    /// The actor owns the trigger and interaction.
    /// </summary>
    public static class StairwellCatFactory
    {
        public const string ModelInstanceName = "Cat Model";

        public static StairwellCatRigAnchors CreateVisual(
            Transform parent)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            // The front paws extend 124 mm and the haunches 48 mm in the
            // other direction. Centre the complete footprint on the cap.
            var seat = new GameObject(ModelInstanceName).transform;
            seat.SetParent(parent, false);
            seat.SetLocalPositionAndRotation(new Vector3(0, 0, .038f), Quaternion.Euler(0, 180, 0));
            var anchors = seat.gameObject.AddComponent<StairwellCatRigAnchors>();
            var instance = anchors.CreateSeatedFaust();
            ValidatePassivePresentation(instance.gameObject);
            Transform Joint(string name) => NewYearArt.CatJoint(instance, name, seat);
            anchors.ConfigureFaust(instance.GetComponentsInChildren<Renderer>(true),
                Joint("Body"), Joint("Head"), Joint("Tail"));
            return anchors;
        }

        public static StairwellCatRigAnchors CreateVisual(
            Transform parent,
            StairwellCatProvider provider)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (provider == null || provider.CatPrefab == null)
            {
                // Unlike the ambient city extras, the cat carries a
                // quest: a missing provider is a broken build, not a
                // quieter city.
                throw new InvalidOperationException(
                    "The stairwell cat provider or its prefab is " +
                    "missing; run the Stairwell Cat 3D asset build.");
            }

            GameObject instance = UnityEngine.Object.Instantiate(
                provider.CatPrefab,
                parent);
            instance.name = ModelInstanceName;
            instance.transform.localPosition = Vector3.zero;
            // The imported model faces prefab +Z; the cat must face
            // the landing (local -Z), back to the MiddleFlight shot.
            instance.transform.localRotation =
                Quaternion.Euler(0f, 180f, 0f);
            instance.transform.localScale = Vector3.one;

            var anchors = instance
                .GetComponentInChildren<StairwellCatRigAnchors>(true);
            if (anchors == null || !anchors.IsBound)
            {
                UnityEngine.Object.Destroy(instance);
                throw new InvalidOperationException(
                    "The stairwell cat prefab requires fully bound " +
                    nameof(StairwellCatRigAnchors) + ".");
            }

            ValidatePassivePresentation(instance);

            GameLog.Info(
                "stairwell",
                "stairwell_cat_spawned",
                GameLog.Field("design_id", anchors.DesignId),
                GameLog.Field(
                    "triangles",
                    anchors.SourceTriangleCount));
            return anchors;
        }

        /// <summary>
        /// The staged prefab is authored passive on purpose.
        /// Instantiating it must not smuggle in physics, audio,
        /// light or interaction - the trigger lives on the actor.
        /// </summary>
        private static void ValidatePassivePresentation(
            GameObject instance)
        {
            if (instance.GetComponentInChildren<Collider>(true) != null ||
                instance.GetComponentInChildren<Rigidbody>(true) != null ||
                instance.GetComponentInChildren<AudioSource>(true) != null ||
                instance.GetComponentInChildren<Light>(true) != null ||
                instance.GetComponentInChildren<Camera>(true) != null)
            {
                throw new InvalidOperationException(
                    "The stairwell cat presentation must stay passive.");
            }
        }
    }
}

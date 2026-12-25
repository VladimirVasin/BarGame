using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BarPromenade
{
    /// <summary>
    /// MournerWalk carries the flowers in, MournerStreetWalk takes
    /// her out empty-handed. In between is one playback of the
    /// MournerMourn rite (lay, sob, wipe) while she stands at the
    /// grave — through a small manual PlayableGraph exactly like the
    /// drying-yard babushkas. The body ships empty-handed; Initialize
    /// attaches the funeral bouquet hand prop to her right grip, and
    /// the controller releases it at the lay cue and places the same
    /// prop prefab on the grave. The presentation stays passive: the
    /// mourner controller owns spawning, movement and despawn.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CemeteryMournerPresentation : MonoBehaviour
    {
        private CityPedestrianHandPropRegistry heldBouquet;

        private PlayableGraph graph;
        private AnimationClipPlayable playable;
        private AnimationPlayableOutput output;
        private bool hasGraph;
        private Shape blink, grief, lip, press, fall, wipe, rightGrip, leftGrip;

        private readonly struct Shape
        {
            private readonly SkinnedMeshRenderer mesh;
            private readonly int index;

            internal Shape(SkinnedMeshRenderer renderer, string name)
            {
                mesh = renderer;
                index = CharacterJointDeformation.FindShape(mesh.sharedMesh, name);
                if (index < 0) throw new InvalidOperationException("Missing mourner shape " + name);
            }

            internal void Set(float weight) => mesh.SetBlendShapeWeight(index, 100f * Mathf.Clamp01(weight));
        }

        private SkinnedMeshRenderer Surface(string name)
        {
            for (int i = 0; i < Registry.Renderers.Count; ++i)
                if (Registry.Renderers[i] is SkinnedMeshRenderer skin && skin.name == name)
                    return skin;
            throw new InvalidOperationException("Missing mourner surface " + name);
        }

        public bool IsInitialized { get; private set; }
        public CityPedestrianAssetRegistry Registry { get; private set; }
        public AnimationClip ActiveClip { get; private set; }

        /// <summary>The bouquet in her hands: attached by
        /// <see cref="Initialize"/>, null after
        /// <see cref="ReleaseHeldBouquet"/>.</summary>
        public CityPedestrianHandPropRegistry HeldBouquet => heldBouquet;

        public void Initialize(
            CityPedestrianAssetRegistry registry,
            int paletteVariant)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            if (registry.Animator == null)
            {
                throw new InvalidOperationException(
                    "The mourner prefab has no Animator.");
            }

            // Walk slot carries the grieving gait, idle slot the whole
            // graveside rite — the same mapping the art build declares.
            if (registry.WalkClip == null || registry.IdleClip == null)
            {
                throw new InvalidOperationException(
                    "The mourner prefab is missing its authored loops.");
            }

            Registry = registry;
            registry.ApplyPaletteVariant(paletteVariant);
            var face = Surface("GEO_FaceSurface");
            var veil = Surface("CLO_FaceVeil");
            blink = new Shape(face, "Face.Blink");
            grief = new Shape(face, "Face.Frown");
            lip = new Shape(face, "Grief.Lip");
            press = new Shape(veil, "Veil.Press");
            fall = new Shape(veil, "Veil.Fall");
            wipe = new Shape(veil, "Veil.Wipe");
            rightGrip = new Shape(Surface("GEO_Hand.R"), "Grief.Grip");
            leftGrip = new Shape(Surface("GEO_Hand.L"), "Grief.Grip");

            // After the palette so the bouquet copies the visit's
            // variant; replaced rather than stacked on a re-Initialize.
            CityPedestrianHandProps.Detach(ref heldBouquet);
            heldBouquet = CityPedestrianHandProps.Attach(
                registry,
                CityPedestrianHandPropId.FuneralBouquet,
                paletteVariant);

            graph = PlayableGraph.Create("Cemetery Mourner");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            output = AnimationPlayableOutput.Create(
                graph,
                "Cemetery Mourner Pose",
                registry.Animator);
            graph.Play();
            hasGraph = true;
            Play(registry.WalkClip);
            Sample(0f);
            IsInitialized = true;
        }

        public void PlayWalk()
        {
            Play(Registry.AmbientWalkClip);
        }

        /// <summary>Starts the single graveside playback: lay the
        /// flowers, thirty seconds of sobbing, wipe the tears.</summary>
        public void PlayMournRite()
        {
            Play(Registry.IdleClip);
        }

        /// <summary>The bouquet has left her hands: the attached prop is
        /// destroyed, and from here on she walks and grieves
        /// empty-handed. Safe to call twice.</summary>
        public void ReleaseHeldBouquet()
        {
            CityPedestrianHandProps.Detach(ref heldBouquet);
        }

        private void Play(AnimationClip clip)
        {
            if (!hasGraph || clip == null || ActiveClip == clip)
            {
                return;
            }

            if (playable.IsValid())
            {
                playable.Destroy();
            }

            playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            playable.SetTime(0.0);
            output.SetSourcePlayable(playable);
            ActiveClip = clip;
        }

        // Sample the director's clock, including carried time across phase
        // boundaries. Never let the loop return to the opening bouquet pose.
        internal void Sample(float seconds)
        {
            bool rite = ActiveClip == Registry.IdleClip;
            float t = rite ? Mathf.Min(seconds, 36.32f) : seconds;
            playable.SetTime(t);
            graph.Evaluate(0f);
            float close = rite ? Window(t, 8.6f, 10, 27, 29) + Window(t, 30.6f, 31.3f, 34.9f, 35.4f) : 0;
            float cover = rite ? Window(t, 13.9f, 14.5f, 27.6f, 28.7f) : 0;
            float dab = rite ? Window(t, 33.84f, 34.42f, 34.85f, 35.21f) : 0;
            float bow = rite ? Window(t, .52f, 1.9f, 2.47f, 3.5f) : 0;
            float grip = heldBouquet != null ? 1 : 0;
            blink.Set(Mathf.Max(.17f + close * .8f, Window(t % 4.7f, 3.7f, 3.79f, 3.86f, 4f)));
            grief.Set(.23f + .44f * close);
            lip.Set((.56f + .34f * Mathf.Sin(32 * t) + .1f * Mathf.Sin(51 * t)) * (rite ? 1 : .16f));
            press.Set(cover);
            wipe.Set(dab);
            fall.Set(.065f + .05f * Mathf.Sin(t * (rite ? 3.1f : 8.38f) - .7f) + .90f * bow);
            rightGrip.Set(.09f + .87f * grip + .60f * dab);
            leftGrip.Set(.08f + grip * (.81f + .08f * Mathf.Sin(4.2f*t)));
        }

        private static float Window(float t, float start, float peak, float end, float rest) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, peak, t)) *
            (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(end, rest, t)));

        private void OnDestroy()
        {
            if (hasGraph && graph.IsValid())
            {
                graph.Destroy();
            }

            hasGraph = false;
            ReleaseHeldBouquet();
        }
    }
}

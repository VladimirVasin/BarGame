using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BarPromenade
{
    /// <summary>
    /// Share the unblended, imported walking cycle before individual grounding,
    /// attention and hand layers. Cache native sample times, never a person's
    /// corrected pose or route phase. Idle, actions and contacts stay live.
    /// </summary>
    internal sealed class CityStreetGait : IDisposable
    {
        private readonly struct Joint
        {
            internal readonly Vector3 Position, Scale;
            internal readonly Quaternion Rotation;

            internal Joint(Transform bone)
            {
                bone.GetLocalPositionAndRotation(out Position, out Rotation);
                Scale = bone.localScale;
            }
        }

        private sealed class Cycle
        {
            internal readonly Joint[][] Frames;
            internal readonly string[] Names;
            internal int Users;

            internal Cycle(int frames, string[] names)
            {
                Frames = new Joint[frames][];
                Names = names;
            }
        }

        private static readonly Dictionary<(AnimationClip, string), Cycle> Cycles = new();
        private readonly (AnimationClip, string) key;
        private readonly Transform[] joints;
        private Cycle cycle;
        private static int sampleFrame = -1;
        private static int hits, misses;
        internal static int Hits => Time.frameCount == sampleFrame ? hits : 0;
        internal static int Misses => Time.frameCount == sampleFrame ? misses : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Cycles.Clear();
            sampleFrame = -1;
            hits = misses = 0;
        }

        internal CityStreetGait(CityPedestrianAssetRegistry registry, AnimationClip clip)
        {
            if (!clip || clip.humanMotion || clip.legacy || !clip.isLooping || clip.events.Length != 0) return;
            int frames = Mathf.RoundToInt(clip.length * clip.frameRate);
            if (frames < 2 || frames > 120) return;
            key = (clip, registry.DesignId);
            var root = registry.Animator.transform;
            var rig = new SortedDictionary<string, Transform>(StringComparer.Ordinal);
            var seen = new HashSet<Transform>();
            foreach (var renderer in registry.Renderers)
            {
                if (renderer is not SkinnedMeshRenderer part) continue;
                foreach (var bone in part.bones)
                    for (var node = bone; node && node != root && seen.Add(node); node = node.parent)
                    {
                        string name = node.name;
                        if (!node.IsChildOf(root) || rig.ContainsKey(name)) return;
                        rig.Add(name, node);
                    }
            }
            if (rig.Count == 0 || rig.Count > 160) return;
            if (!Cycles.TryGetValue(key, out var shared))
            {
                var names = new string[rig.Count];
                rig.Keys.CopyTo(names, 0);
                Cycles.Add(key, shared = new Cycle(frames, names));
            }
            if (rig.Count != shared.Names.Length) return;
            joints = new Transform[rig.Count];
            for (int i = 0; i < joints.Length; i++)
                if (!rig.TryGetValue(shared.Names[i], out joints[i])) return;
            cycle = shared;
            cycle.Users++;
        }

        internal bool Sample(PlayableGraph graph, AnimationClipPlayable walk)
        {
            if (cycle == null) return false;
            if (sampleFrame != Time.frameCount)
            {
                sampleFrame = Time.frameCount;
                hits = misses = 0;
            }

            // Keep the unwrapped clock that the travelled-distance owner wrote.
            // The two cached neighbours are interpolated at this exact phase.
            double time = walk.GetTime();
            double phase = time / key.Item1.length;
            double sample = (phase - Math.Floor(phase)) * cycle.Frames.Length;
            int first = Math.Min(cycle.Frames.Length - 1, (int)sample);
            int second = (first + 1) % cycle.Frames.Length;
            float fraction = (float)(sample - first);
            Joint[] a = Read(first);
            Joint[] b = Read(second);
            walk.SetTime(time);
            for (int i = 0; i < joints.Length; i++)
            {
                Transform joint = joints[i];
                joint.SetLocalPositionAndRotation(
                    Vector3.LerpUnclamped(a[i].Position, b[i].Position, fraction),
                    Quaternion.SlerpUnclamped(a[i].Rotation, b[i].Rotation, fraction));
                Vector3 scale = Vector3.LerpUnclamped(a[i].Scale, b[i].Scale, fraction);
                if (!joint.localScale.Equals(scale)) joint.localScale = scale;
            }
            return true;

            Joint[] Read(int frame)
            {
                var cached = cycle.Frames[frame];
                if (cached != null)
                {
                    hits++;
                    return cached;
                }
                misses++;
                walk.SetTime((double)key.Item1.length * frame / cycle.Frames.Length);
                graph.Evaluate(0f);
                cached = new Joint[joints.Length];
                for (int i = 0; i < joints.Length; i++) cached[i] = new Joint(joints[i]);
                cycle.Frames[frame] = cached;
                return cached;
            }
        }

        public void Dispose()
        {
            if (cycle == null) return;
            if (--cycle.Users == 0) Cycles.Remove(key);
            cycle = null;
        }
    }
}

using System;
using UnityEngine;

namespace BarPromenade
{
    // Baked by build-player-locomotion-3d-model.py against the production
    // armature. All positions and derivatives are in actor space, SI units.
    [Serializable]
    internal sealed class PlayerLocomotionDatabase
    {
        internal enum Family { Rest, Start, Travel, Stop, Pivot, Arc, Run, Surge, Ease, HardStop, Reverse, Recover, Launch, StairUp, StairDown }
#pragma warning disable CS0649
        [Serializable] internal struct Key
        {
            public Vector3 left, right, hip, leftVelocity, rightVelocity, hipVelocity;
            public float phase, run, stance, distance, rotation;
        }

        [Serializable] internal sealed class Track
        {
            public string name;
            public int foot;
            public Family family;
            public float seconds, speed, yaw;
            public bool loop;
            public Key[] frames;
            [NonSerialized] internal AnimationClip Clip;
            internal ref readonly Key At(float t) => ref frames[Mathf.RoundToInt(Mathf.Clamp01(t)*(frames.Length-1))];

            internal float PhaseAt(float t)
            {
                float frame = t * (frames.Length - 1);
                int i = Mathf.Min((int)frame, frames.Length - 2);
                float start = frames[i].phase;
                return start + (frame - i) * Mathf.Repeat(frames[i + 1].phase - start, 1f);
            }
        }

        public Track[] tracks;
        public int version;
#pragma warning restore CS0649
        private static PlayerLocomotionDatabase shared;
        private const string Path = "Player/StreetMotion";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => shared=null;

        internal static PlayerLocomotionDatabase Load()
        {
            if (shared != null && shared.tracks[0].Clip) return shared;
            var data=Resources.Load<TextAsset>(Path+"Features");
            if (!data) throw new InvalidOperationException("Missing Hero V2 motion features");
            var bank=JsonUtility.FromJson<PlayerLocomotionDatabase>(data.text);
            if (bank?.version!=3 || bank.tracks?.Length!=47)
                throw new InvalidOperationException("Incomplete Hero V2 motion catalogue");
            var clips=Resources.LoadAll<AnimationClip>(Path);
            foreach (var track in bank.tracks)
            {
                foreach (var clip in clips)
                    if (clip.name==track.name || clip.name.EndsWith("|"+track.name,StringComparison.Ordinal))
                    {
                        track.Clip=clip;
                        break;
                    }
                if (!track.Clip || track.frames.Length<2 || Mathf.Abs(track.Clip.length-track.seconds)>.045f)
                    throw new InvalidOperationException("Invalid locomotion take "+track.name);
            }
            return shared=bank;
        }
    }
}

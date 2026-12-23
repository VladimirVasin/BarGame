using System;
using System.Threading;
using UnityEngine;
using Mix = BarPromenade.BlackoutHearing.Mix;

namespace BarPromenade
{
    [DisallowMultipleComponent]
    internal sealed class BlackoutStereoField : MonoBehaviour
    {
        private BlackoutAudioFilter filter;
        private Mix target, current;
        private int version, epoch, audioEpoch;
        private volatile bool bypassed = true;

        private void Awake() => filter = new BlackoutAudioFilter(Math.Max(8000, AudioSettings.outputSampleRate));

        internal static BlackoutStereoField Attach(PlayerCameraFollow follow)
        {
            var view = follow != null ? follow.Camera : null;
            if (!view || !view.TryGetComponent<AudioListener>(out _)) return null;
            return view.TryGetComponent<BlackoutStereoField>(out var field)
                ? field : view.gameObject.AddComponent<BlackoutStereoField>();
        }

        private void OnDisable() => Bypass();

        private void LateUpdate()
        {
            bool blackout = AlcoholBlackout.InProgress;
            var state = GameSessionState.PerceivedHangover;
            if (!blackout && !state.Present)
            {
                Bypass();
                Destroy(this);
                return;
            }
            if (AudioListener.pause || AudioListener.volume <= 0f || GameTimeScaleRuntime.IsPaused ||
                PauseMenuController.IsAnyPaused || SceneTransitionService.IsTransitioning ||
                SessionCheckpointService.IsRestoring)
            {
                Bypass();
                return;
            }
            var mix = blackout ? AlcoholBlackout.Hearing : BlackoutHearing.Spasm(state);
            // Publish a coherent control frame. The audio callback never
            // waits for a writer or touches a Unity object.
            Interlocked.Increment(ref version);
            target = mix;
            Interlocked.Increment(ref version);
            bypassed = false;
        }

        internal void ForgetPlace() => Interlocked.Increment(ref epoch);

        internal void Bypass()
        {
            if (bypassed) return;
            bypassed = true;
            ForgetPlace();
        }

        private void OnAudioFilterRead(float[] samples, int channels)
        {
            if (filter == null) return;
            int place = Volatile.Read(ref epoch);
            if (place != audioEpoch)
            {
                filter.ForgetPlace();
                audioEpoch = place;
            }
            if (bypassed) { filter.Reset(); current = default; return; }
            int before = Volatile.Read(ref version);
            Mix next = target;
            Thread.MemoryBarrier();
            if ((before & 1) == 0 && before == Volatile.Read(ref version)) current = next;
            filter.Process(samples, channels, current);
        }
    }

    // Per episode, with storage allocated once on the main thread. History
    // contains only the room. The internal tones never feed back into it.
    internal sealed class BlackoutAudioFilter
    {
        private const int TableSize = 2048;
        private readonly float[] sine = new float[TableSize + 1];
        private readonly float[] history;
        private readonly int shortLoop, longLoop, seam, leftDelay, rightDelay, capacity;
        private readonly float step, phaseScale;
        private int write, filled, loop;
        private bool reverse;
        private float play, speed, wet, pitch, split, phaseL, phaseR, phaseMid, bassPhase, metalPhase;
        private float width = 1f, resonance, leftGain = 1f, rightGain = 1f, gate = 1f;
        private float ring, pan, bass, impact, distortion, flutterPhase, buzzPhase;
        private readonly bool allowThirdHarmonic;

        internal BlackoutAudioFilter(int rate)
        {
            allowThirdHarmonic = rate >= 24000;
            step = 1f / (rate * .014f);
            phaseScale = (float)TableSize / rate;
            shortLoop = (int)(rate * .103f);
            longLoop = (int)(rate * .31f);
            seam = (int)(rate * .010f);
            leftDelay = (int)(rate * .029f);
            rightDelay = (int)(rate * .037f);
            capacity = longLoop + seam;
            history = new float[2 * capacity];
            for (int i = 0; i <= TableSize; i++) sine[i] = (float)Math.Sin(2.0 * Math.PI * i / TableSize);
        }

        internal void ForgetPlace()
        {
            filled = write = loop = 0;
            wet = 0f;
        }

        internal void Reset()
        {
            ForgetPlace();
            gate = leftGain = rightGain = width = 1f;
            ring = bass = impact = resonance = pan = pitch = split = distortion = 0f;
        }

        private float Glide(float value, float goal) => value + Math.Max(-step, Math.Min(step, goal - value));

        private float Tone(ref float phase, float hz)
        {
            phase += hz * phaseScale;
            if (phase >= TableSize) phase -= TableSize;
            int i = (int)phase;
            return sine[i] + (phase - i) * (sine[i + 1] - sine[i]);
        }

        internal void Process(float[] samples, int channels, in Mix mix)
        {
            if (channels < 1) return;
            // Between attacks the listener is transparent. Let the final
            // audio ramp finish first, including a sip in mid-attack.
            if (mix.Idle && ring == 0f && bass == 0f && impact == 0f && gate == 1f && width == 1f)
            {
                ForgetPlace();
                pitch = split = distortion = 0f;
                return;
            }
            float frequency = mix.Pitch > 0f ? mix.Pitch + mix.Sweep : pitch;
            if (pitch == 0f) pitch = frequency;
            float world = 1f - mix.Duck;
            float targetL = world * (1f - .985f * mix.DeafLeft);
            float targetR = world * (1f - .985f * mix.DeafRight);
            float targetWidth = 1f - .97f * mix.Closure;
            float targetWet = Math.Max(mix.Reverse, mix.Repeat);
            float level = Math.Min(1.15f, mix.Ring);
            for (int i = 0; i <= samples.Length - channels; i += channels)
            {
                float left = samples[i], right = channels > 1 ? samples[i + 1] : left;
                width = Glide(width, targetWidth);
                resonance = Glide(resonance, mix.Resonance);
                if (loop == 0 && targetWet > 0f && filled == capacity)
                {
                    reverse = mix.Reverse > mix.Repeat;
                    loop = reverse ? longLoop : shortLoop;
                    play = 0f;
                    speed = 1f;
                }
                if (loop != 0)
                {
                    wet = Glide(wet, targetWet);
                    ReadLoop(out float heldLeft, out float heldRight);
                    left += wet * (heldLeft - left);
                    right += wet * (heldRight - right);
                    if (wet == 0f) ForgetPlace();
                }
                else
                {
                    // Inverted reflections hollow out the actual street sounds.
                    if (filled >= rightDelay)
                    {
                        int l = write - leftDelay, r = write - rightDelay;
                        if (l < 0) l += capacity;
                        if (r < 0) r += capacity;
                        left -= resonance * (.24f * left + .44f * history[l * 2]);
                        right -= resonance * (.24f * right + .44f * history[r * 2 + 1]);
                    }
                    history[write * 2] = left;
                    history[write * 2 + 1] = right;
                    if (++write == capacity) write = 0;
                    if (filled < capacity) filled++;
                }

                float mid = (left + right) * .5f;
                float difference = (left - right) * (.5f * width);
                leftGain = Glide(leftGain, targetL);
                rightGain = Glide(rightGain, targetR);
                gate = Glide(gate, 1f - mix.Silence);
                left = (mid + difference) * leftGain;
                right = (mid - difference) * rightGain;

                // Generate after narrowing, so the ears keep distinct pitches
                // even when the room has collapsed to a single point.
                ring = Glide(ring, level);
                bass = Glide(bass, mix.Bass);
                impact = Glide(impact, mix.Impact);
                pan = Glide(pan, mix.Pan);
                if (ring + bass + impact > 0f)
                {
                    pitch += step * (frequency - pitch);
                    split += step * (mix.Split - split);
                    float side = Math.Min(1f, split * .25f);
                    float centre = Tone(ref phaseMid, pitch);
                    distortion = Glide(distortion, mix.Distortion);
                    float bend = 0f;
                    if (distortion > 0f)
                    {
                        // Two off-ratio modulators pull the ears apart. The
                        // upper sidebands grow denser as each attack peaks.
                        float flutter = Tone(ref flutterPhase, 23f + 19f * distortion);
                        float buzz = Tone(ref buzzPhase, 107f + 31f * distortion);
                        bend = distortion * (84f * flutter + 154f * distortion * buzz);
                    }
                    float a = Tone(ref phaseL, pitch - split * .5f + bend);
                    float b = Tone(ref phaseR, pitch + split * .5f - .81f * bend);
                    if (distortion > 0f && allowThirdHarmonic)
                    {
                        // Cubic soft saturation adds a bounded third harmonic
                        // to the ringing alone, leaving the room and pulse dry.
                        a += distortion * a * (1f - a * a);
                        b += distortion * b * (1f - b * b);
                    }
                    float low = Tone(ref bassPhase, 62f + 11f * bass + 32f * impact);
                    float common = low * (.029f * bass + .061f * impact) +
                                   Tone(ref metalPhase, 831f + 43f * impact) * (.013f * impact);
                    left += common + .024f * ring * (1f - pan) * (centre + side * (a - centre));
                    right += common + .024f * ring * (1f + pan) * (centre + side * (b - centre));
                }
                samples[i] = Limit(channels == 1 ? (left + right) * .5f : left) * gate;
                if (channels > 1) samples[i + 1] = Limit(right) * gate;
                for (int c = 2; c < channels; ++c) samples[i + c] *= gate * (leftGain + rightGain) * .5f;
            }
        }

        private static float Limit(float x)
        {
            float excess = Math.Abs(x) - .88f;
            return excess <= 0f ? x : Math.Sign(x) * (.88f + .12f * excess / (.12f + excess));
        }

        private void ReadLoop(out float left, out float right)
        {
            // Walk the latest slice in either direction, crossfading its ends.
            int frame = (int)play;
            int head = reverse ? write + capacity - 1 - frame : write + capacity - loop - seam + frame;
            if (head >= capacity) head -= capacity;
            Read(head, play - frame, out left, out right);
            if (frame < seam)
            {
                int tail = head + (reverse ? -loop : loop);
                if (tail < 0) tail += capacity;
                if (tail >= capacity) tail -= capacity;
                Read(tail, play - frame, out float l, out float r);
                float blend = play / seam;
                left = l + blend * (left - l);
                right = r + blend * (right - r);
            }
            speed = Math.Max(.48f, speed - step * .008f);
            play += speed;
            if (play >= loop) play -= loop;
        }

        private void Read(int frame, float fraction, out float left, out float right)
        {
            int next = frame + (reverse ? -1 : 1);
            if (next < 0) next += capacity;
            if (next >= capacity) next -= capacity;
            int i = frame * 2, j = next * 2;
            left = history[i] + fraction * (history[j] - history[i]);
            right = history[i + 1] + fraction * (history[j + 1] - history[i + 1]);
        }
    }
}

using System;
using UnityEngine;

namespace BarPromenade
{
    /// <summary>Narrow the stereo field and briefly catch the last fraction of the sound before a cut.</summary>
    [DisallowMultipleComponent]
    internal sealed class BlackoutStereoField : MonoBehaviour
    {
        private volatile float targetWidth = 1f, targetRepeat, targetResonance;
        private volatile int epoch;
        private volatile bool bypassed;
        private float width = 1f, repeat, resonance, step;
        private float[] history;
        private int loopFrames, seamFrames, leftDelay, rightDelay, capacity, write, filled, play, previousEpoch;
        private bool holding;

        private void Awake()
        {
            int rate = Mathf.Max(8000, AudioSettings.outputSampleRate);
            step = 1f / (rate * .018f);
            loopFrames = Mathf.RoundToInt(rate * .103f);
            seamFrames = Mathf.RoundToInt(rate * .010f);
            leftDelay = Mathf.RoundToInt(rate * .029f);
            rightDelay = Mathf.RoundToInt(rate * .037f);
            capacity = loopFrames + seamFrames;
            history = new float[2 * capacity];
        }

        internal void SetClosure(float amount)
        {
            targetWidth = 1f - .97f * Mathf.Clamp01(amount);
            bypassed = false;
        }

        internal void SetRepeat(float amount) => targetRepeat = Mathf.Clamp01(amount);
        internal void SetResonance(float amount) => targetResonance = Mathf.Clamp01(amount);
        internal void ForgetPlace() { targetRepeat = 0f; epoch++; }

        internal void Bypass()
        {
            if (bypassed) return;
            bypassed = true;
            ForgetPlace();
        }

        private void OnAudioFilterRead(float[] samples, int channels)
        {
            if (channels != 2 || history == null) return;
            int currentEpoch = epoch;
            if (previousEpoch != currentEpoch)
            {
                filled = write = play = 0;
                holding = false;
                repeat = 0f;
                previousEpoch = currentEpoch;
            }
            if (bypassed) { width = 1f; resonance = 0f; return; }
            float goalWidth = targetWidth, goalRepeat = targetRepeat, goalResonance = targetResonance;
            for (int i = 0; i < samples.Length; i += 2)
            {
                float left = samples[i], right = samples[i + 1];
                if (!holding && goalRepeat > 0f && filled == capacity)
                {
                    holding = true;
                    play = 0;
                }
                width += Math.Max(-step, Math.Min(step, goalWidth - width));
                repeat += Math.Max(-step, Math.Min(step, (holding ? goalRepeat : 0f) - repeat));
                if (holding)
                {
                    int head = (write + play) % capacity;
                    float heldLeft = history[head * 2], heldRight = history[head * 2 + 1];
                    if (play < seamFrames)
                    {
                        int tail = (head + loopFrames) % capacity;
                        float blend = (float)play / seamFrames;
                        heldLeft = history[tail * 2] + blend * (heldLeft - history[tail * 2]);
                        heldRight = history[tail * 2 + 1] + blend * (heldRight - history[tail * 2 + 1]);
                    }
                    left += repeat * (heldLeft - left);
                    right += repeat * (heldRight - right);
                    if (++play == loopFrames) play = 0;
                    if (repeat == 0f && goalRepeat == 0f) { holding = false; filled = 0; }
                }
                else
                {
                    // Two short, inverted reflections hollow out the actual street
                    // sounds. A cut invalidates the delay taps with the repeat buffer.
                    resonance += Math.Max(-step, Math.Min(step, goalResonance - resonance));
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
                samples[i] = mid + difference;
                samples[i + 1] = mid - difference;
            }
        }
    }
}

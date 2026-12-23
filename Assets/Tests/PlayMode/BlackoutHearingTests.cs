using System;
using NUnit.Framework;
using UnityEngine;
using Mix = BarPromenade.BlackoutHearing.Mix;

namespace BarPromenade.Tests.PlayMode
{
    // Render offline: a muted listener must stay muted throughout automation.
    [Category("BlackoutHearing")]
    public sealed class BlackoutHearingTests
    {
        [Test]
        public void MovingStereoToneMasksRoomThenFallsSilentWithoutDream()
        {
            var filter = new BlackoutAudioFilter(48000);
            var hearing = new BlackoutHearing(21);
            var block = new float[9600];
            float early = 0f, late = 0f, separation = 0f;
            for (int leg = 0; leg < 3; leg++)
            {
                var mix = hearing.Evaluate(leg, 22f * leg, .95f, .45f, 0f, 0f, false, false, false);
                Array.Clear(block, 0, block.Length);
                filter.Process(block, 2, mix);
                float power = 0f;
                for (int i = block.Length / 2; i < block.Length; i += 2)
                {
                    power += block[i] * block[i];
                    separation += Mathf.Abs(block[i] - block[i + 1]);
                }
                if (leg == 0) early = power;
                if (leg == 2) late = power;
            }
            Assert.That(early, Is.Positive);
            Assert.That(late, Is.GreaterThan(early * 3f));
            Assert.That(separation, Is.GreaterThan(1f));
            var crest = hearing.Evaluate(2, 54f, 1f, .01f, 0f, 0f, false, false, false);
            Array.Fill(block, .8f);
            filter.Process(block, 2, crest);
            Assert.That(Peak(block), Is.InRange(.01f, .12f), "Loud room gives way to internal sound");
            Array.Fill(block, .8f);
            filter.Process(block, 2, hearing.Evaluate(2, 55f, 1f, 0f, 0f, 0f, false, false, true));
            Assert.That(Peak(block), Is.Zero);
            Array.Fill(block, .25f);
            filter.Process(block, 2, hearing.Evaluate(3, 56f, 0f, 9f, 0f, 0f, false, true, false));
            Assert.That(Peak(block), Is.EqualTo(.25f).Within(.0001f));
        }

        [Test]
        public void BlackoutLeavesLongGapsBetweenSwells()
        {
            foreach (int seed in new[] { 7, 87, 335, 491, 8675 })
            {
                var hearing = new BlackoutHearing(seed);
                float clock = 0f;
                for (int leg = 0; leg < 3; leg++)
                {
                    int frames = (20 + leg * 15) * 30;
                    int quiet = 0, gap = 0, longest = 0;
                    bool rose = false, faded = false;
                    for (int i = 0; i < frames; i++)
                    {
                        float stumble = Mathf.Clamp01(1f - Mathf.Abs(i - frames / 2) / 30f);
                        var mix = hearing.Evaluate(leg, clock, .9f * i / frames, (frames - i) / 30f + .85f,
                            0f, stumble, true, false, false);
                        if (mix.Ring > .09f) rose = true;
                        if (mix.Ring == 0f)
                        {
                            quiet++;
                            longest = Math.Max(longest, ++gap);
                            faded |= rose;
                        }
                        else gap = 0;
                        clock += 1f / 30f;
                    }
                    Assert.That(quiet, Is.GreaterThan(frames * .70f));
                    Assert.That(longest, Is.GreaterThan(60));
                    Assert.That(faded, Is.True);
                    var rest = hearing.Evaluate(leg + 1, clock + 1f, .6f, 1f, 0f, 0f, false, true, false);
                    Assert.That(rest.Ring, Is.Zero);
                    clock += 5f;
                }
            }
        }

        [Test]
        public void EchoReadsTheRoomInBothDirectionsAndCannotFollowACut()
        {
            foreach (bool backwards in new[] { false, true })
            {
                var filter = new BlackoutAudioFilter(44100);
                var room = new float[44100];
                for (int i = 0; i < room.Length; i += 2) room[i] = (float)i / room.Length * .5f;
                filter.Process(room, 2, default);
                var echo = backwards ? new Mix { Reverse = 1f } : new Mix { Repeat = 1f };
                var tail = new float[6000];
                filter.Process(tail, 2, echo);
                Assert.That(tail[2000], Is.Positive);
                Assert.That(tail[2001], Is.Zero);
                Assert.That(tail[4000] < tail[2000], Is.EqualTo(backwards));
                filter.ForgetPlace();
                Array.Clear(tail, 0, tail.Length);
                filter.Process(tail, 2, echo);
                Assert.That(tail, Is.All.Zero);
            }
        }

        [Test]
        public void SpasmPeaksWithTempleContactAndStopsOnRelief()
        {
            var state = HangoverState.AfterRise();
            var filter = new BlackoutAudioFilter(48000);
            var block = new float[4800];
            Assert.That(BlackoutHearing.Spasm(state).Idle, Is.True);
            bool lead = false, hit = false, tail = false;
            for (int i = 0; i < 900; i++)
            {
                state.Advance(.01f, false, true, out bool contact);
                var mix = BlackoutHearing.Spasm(state);
                if (!hit && mix.Ring > 0f && state.MigraineAmount == 0f) lead = true;
                if (contact)
                {
                    hit = true;
                    Assert.That(mix.Ring, Is.GreaterThan(.75f));
                    Assert.That(mix.Impact, Is.GreaterThan(.5f));
                    Assert.That(state.SecondsSinceHeartbeat, Is.LessThan(.02f));
                    filter.Process(block, 2, mix);
                    Assert.That(Peak(block), Is.Positive);
                    var relieved = state;
                    Assert.That(relieved.Swallow(), Is.True);
                    Array.Clear(block, 0, block.Length);
                    filter.Process(block, 2, BlackoutHearing.Spasm(relieved));
                    Assert.That(Peak(block), Is.Zero);
                }
                if (hit && mix.Ring > 0f && state.MigraineAmount == 0f) tail = true;
            }
            Assert.That(lead && hit && tail, Is.True);
            Assert.That(BlackoutHearing.Spasm(state).Idle, Is.True);
        }

        [Test]
        public void RepeatedSpasmsDistortTheToneUntilTheFifthContact()
        {
            var state = HangoverState.AfterRise();
            state.Advance(60f, false, false);
            Assert.That(state.SpasmCount, Is.Zero);
            var block = new float[9600];
            float last = 0f;
            for (int i = 0; i < 10000 && state.SpasmCount < 6; i++)
            {
                state.Advance(.01f, false, true, out bool contact);
                if (!contact) continue;
                var mix = BlackoutHearing.Spasm(state);
                if (state.SpasmCount <= 5) Assert.That(mix.Distortion, Is.GreaterThan(last + .14f));
                else Assert.That(mix.Distortion, Is.EqualTo(last).Within(.001f));
                last = mix.Distortion;
                Array.Clear(block, 0, block.Length);
                new BlackoutAudioFilter(48000).Process(block, 2, mix);
                Assert.That(Peak(block), Is.InRange(.01f, .13f));
                if (state.SpasmCount != 5) continue;
                // Same amplitude, pitch and split. Distortion must change
                // the rendered waveform independently of the gain controls.
                var clean = new float[block.Length];
                mix.Distortion = 0f;
                new BlackoutAudioFilter(48000).Process(clean, 2, mix);
                float difference = 0f;
                for (int j = 0; j < block.Length; j++) difference += Mathf.Abs(clean[j] - block[j]);
                Assert.That(difference / block.Length, Is.GreaterThan(.008f));
            }
            Assert.That(state.SpasmCount, Is.EqualTo(6));
            Assert.That(state.Swallow(), Is.True);
            Assert.That(BlackoutHearing.Spasm(state).Idle, Is.True);
            Assert.That(HangoverState.AfterRise().SpasmCount, Is.Zero);
        }

        [Test]
        public void LongWalkCyclesThroughEveryInterruptionAndKeepsHeadroom()
        {
            var hearing = new BlackoutHearing(387);
            var filter = new BlackoutAudioFilter(48000);
            var block = new float[3200];
            int heard = 0;
            for (int i = 0; i < 54 * 30; i++)
            {
                float t = i / 30f;
                var mix = hearing.Evaluate(2, t, t / 54f, 54.85f - t, 0f, 0f, true, false, false);
                if (mix.Bass > .8f && mix.Duck > .25f && t < 46f) heard |= 1;
                if (mix.Duck > .9f && t < 46f) heard |= 2;
                if (mix.Split > 20f) heard |= 4;
                if (mix.DeafLeft + mix.DeafRight > .5f) heard |= 8;
                if (mix.Reverse > .5f) heard |= 16;
                if (mix.Repeat > .5f) heard |= 32;
                if (Mathf.Abs(mix.Sweep) > 100f) heard |= 64;
                if (mix.Silence > .8f) heard |= 128;
                if (mix.Impact > .3f) heard |= 256;
                Array.Fill(block, i % 2 == 0 ? .99f : -.99f);
                filter.Process(block, 2, mix);
                Assert.That(Peak(block), Is.LessThanOrEqualTo(1f));
            }
            Assert.That(heard, Is.EqualTo(511));
            filter.Reset();
            Array.Clear(block, 0, block.Length);
            filter.Process(block, 2, default);
            Assert.That(block, Is.All.Zero);
        }

        private static float Peak(float[] block)
        {
            float peak = 0f;
            for (int i = block.Length / 2; i < block.Length; i++)
                peak = Mathf.Max(peak, Mathf.Abs(block[i]));
            return peak;
        }
    }
}

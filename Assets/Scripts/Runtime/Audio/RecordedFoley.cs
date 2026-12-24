using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Shared field recordings for direct playback and PCM clip bank construction.
    /// Each mono WAV packs equal-length takes in variant order. The existing
    /// owners still own their runtime clips, never the imported master.
    /// </summary>
    internal static class RecordedFoley
    {
        internal const string Folder = "Audio/Foley/";

        internal static float[] Read(string key, int variant = 0, int count = 1,
            int frames = 0, int rate = RetroSfxLibrary.SampleRate)
        {
            if (variant < 0 || variant >= count) return null;
            AudioClip master = Master(key, frames, rate, count);
            if (master == null || master.loadType != AudioClipLoadType.DecompressOnLoad) return null;
            int length = master.samples / count;
            var samples = new float[length];
            return master.GetData(samples, variant * length) ? samples : null;
        }

        // A scene that normally borrows a single imported clip may play it directly.
        internal static AudioClip Master(string key, int frames = 0,
            int rate = RetroSfxLibrary.SampleRate, int count = 1)
        {
            if (key == null || count < 1) return null;
            AudioClip master = Resources.Load<AudioClip>(Folder + key);
            if (master == null || master.channels != 1 || master.frequency != rate ||
                master.loadState != AudioDataLoadState.Loaded || master.samples <= 0 ||
                master.samples % count != 0 || (frames != 0 && master.samples / count != frames))
                return null;
            return master;
        }

        // Long beds are borrowed directly. Only short, decoded banks go through Read.
        internal static AudioClip Bed(string key)
        {
            AudioClip clip = Master(key);
            return clip && clip.length >= 30f ? clip : null;
        }

        internal static AudioSource Room(Transform parent, string key, Vector3? fixture = null)
        {
            AudioClip clip = fixture.HasValue ? Master(key) : Bed(key);
            if (!clip) return null;
            var host = new GameObject(key);
            host.SetActive(false);
            host.transform.SetParent(parent, false);
            host.transform.localPosition = fixture ?? Vector3.zero;
            var source = host.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.dopplerLevel = 0f;
            source.priority = 160;
            source.volume = fixture.HasValue ? 0f : .032f;
            source.spatialBlend = fixture.HasValue ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1.5f;
            source.maxDistance = 8f;
            GameAudioMixer.Route(source, fixture.HasValue ? GameAudioGroup.AmbienceDetails : GameAudioGroup.AmbienceBeds);
            // Play on activation also covers a resident interior coming back from dormancy.
            source.playOnAwake = true;
            host.SetActive(true);
            return source;
        }

        internal static float[] Shared(RetroSfxDefinition cue, int variant)
        {
            // Skip resource lookups for deliberately synthesized cues.
            RetroSfxId id = cue.Id;
            if (!RetroSfxLibrary.RecordingOnly(id) && !RetroSfxLibrary.IsGroundStep(id) && id is not (
                RetroSfxId.JacketStep or RetroSfxId.BodyDrop or RetroSfxId.GetUp or
                RetroSfxId.JukeboxSwitch or RetroSfxId.InventoryOpen or RetroSfxId.ItemStow or
                RetroSfxId.WrappedPurchase or RetroSfxId.Till or RetroSfxId.LiftGrille or
                RetroSfxId.LiftWeights or RetroSfxId.LiftSpring or RetroSfxId.WingBeat or RetroSfxId.FurBrush or
                RetroSfxId.UiMove or RetroSfxId.UiConfirm or RetroSfxId.UiCancel or
                RetroSfxId.PayphoneKey or RetroSfxId.PawnshopWatchTick or
                RetroSfxId.PieBite or RetroSfxId.PieBurp or RetroSfxId.TeethBrushScrub or
                RetroSfxId.ToiletFlush or RetroSfxId.Hiccup or RetroSfxId.HangoverHeartbeat or
                RetroSfxId.Retch or RetroSfxId.VomitGush or RetroSfxId.VomitSplat or
                RetroSfxId.BalconyLighterIgnite or RetroSfxId.ColdExhale or RetroSfxId.RunBreath or
                RetroSfxId.SpadeBite or RetroSfxId.SpadeGlance or RetroSfxId.SpadeToss or
                RetroSfxId.RopeCreak or RetroSfxId.CoffinSettle or RetroSfxId.StoneTamp or
                RetroSfxId.RainOnGlass or RetroSfxId.RainOnCanvas or RetroSfxId.RainOnSheet or RetroSfxId.RainOnStone or
                RetroSfxId.MapOpen or RetroSfxId.Payment or RetroSfxId.Door or RetroSfxId.DoorCreak or
                RetroSfxId.Pour or RetroSfxId.Clink or RetroSfxId.Shake or RetroSfxId.ShotSwap or
                RetroSfxId.DrinkGulp or RetroSfxId.HangoverDrySwallow or RetroSfxId.VomitCough or
                RetroSfxId.RefrigeratorHinge or RetroSfxId.RefrigeratorThunk or RetroSfxId.RefrigeratorSeal or
                RetroSfxId.BoardPiecePlace or RetroSfxId.BoardPieceTake or
                RetroSfxId.HandsetLift or RetroSfxId.HandsetSeat or RetroSfxId.HomeBedSettle or
                RetroSfxId.HomeBedCloth or RetroSfxId.HomeBedCreak or RetroSfxId.HomeBedGasp or
                RetroSfxId.HomeBedInhale or RetroSfxId.HomeBedExhale or
                RetroSfxId.BinLidLift or RetroSfxId.BinLidShut or RetroSfxId.BinPaperRustle or
                RetroSfxId.BinFoundGlass or RetroSfxId.BinFoundMetal or RetroSfxId.BinLastSipSlosh or
                RetroSfxId.BoothUnlatch or RetroSfxId.BoothLatch or RetroSfxId.BottleOnWood or
                RetroSfxId.BottleInTray or RetroSfxId.AwlInLeather or RetroSfxId.BalconyPackDraw or
                RetroSfxId.BalconyCigaretteDraw or RetroSfxId.BalconyLighterStrike))
                return null;
            return Read(id.ToString(), variant, cue.VariantCount,
                Mathf.CeilToInt(cue.Duration * RetroSfxLibrary.SampleRate));
        }

        // Bake the texture into one owned voice, retaining the motor harmonics
        // or the seeded hearth transients without another source or timer.
        internal static void Blend(float[] samples, string key, float weight,
            int rate = RetroSfxLibrary.SampleRate, int variant = 0, int count = 1) =>
            Blend(samples, Read(key, variant, count, samples.Length, rate), weight);

        internal static void Blend(float[] samples, float[] take, float weight)
        {
            if (take == null || samples.Length != take.Length) return;
            for (int i = 0; i < samples.Length; i++)
                samples[i] += (take[i] - samples[i]) * weight;
        }

        internal static float[] Ventilation() =>
            Read("Fan", frames: Mathf.RoundToInt(StairwellSoundscapeSynthesis.SampleRate *
                StairwellSoundscapeSynthesis.LoopDuration)) ??
            StairwellSoundscapeSynthesis.GenerateVentilationLoopSamples();
    }
}

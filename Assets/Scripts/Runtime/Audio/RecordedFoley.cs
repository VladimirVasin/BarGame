using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Private PCM masters, read only when constructing or repairing a clip bank.
    /// Each mono WAV packs equal-length takes in variant order. The existing
    /// owners still own their runtime clips, never the imported master.
    /// </summary>
    internal static class RecordedFoley
    {
        internal const string Folder = "Audio/Foley/";

        internal static float[] Read(string key, int variant = 0, int count = 1,
            int frames = 0, int rate = RetroSfxLibrary.SampleRate)
        {
            if (key == null || count < 1 || variant < 0 || variant >= count) return null;
            AudioClip master = Resources.Load<AudioClip>(Folder + key);
            if (master == null || master.channels != 1 || master.frequency != rate ||
                master.loadState != AudioDataLoadState.Loaded || master.samples % count != 0)
                return null;

            int length = master.samples / count;
            if (length <= 0 || (frames != 0 && length != frames)) return null;
            var samples = new float[length];
            return master.GetData(samples, variant * length) ? samples : null;
        }

        internal static float[] Shared(RetroSfxDefinition cue, int variant)
        {
            // Skip resource lookups for deliberately synthesized cues.
            RetroSfxId id = cue.Id;
            if (!RetroSfxLibrary.IsGroundStep(id) && id is not (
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
        internal static void Blend(float[] samples, string key, float weight, int rate = RetroSfxLibrary.SampleRate)
        {
            float[] take = Read(key, frames: samples.Length, rate: rate);
            if (take == null) return;
            for (int i = 0; i < samples.Length; i++)
                samples[i] += (take[i] - samples[i]) * weight;
        }

        internal static float[] Ventilation() =>
            Read("Fan", frames: Mathf.RoundToInt(StairwellSoundscapeSynthesis.SampleRate *
                StairwellSoundscapeSynthesis.LoopDuration)) ??
            StairwellSoundscapeSynthesis.GenerateVentilationLoopSamples();
    }
}

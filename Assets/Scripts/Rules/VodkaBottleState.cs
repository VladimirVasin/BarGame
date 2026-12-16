using System;

namespace BarPromenade
{
    public readonly struct VodkaBottleSipResult
    {
        public VodkaBottleSipResult(int bottleId, int beforeMl, int remainingMl,
            int alcoholDose, int stressRelief, int servings, bool storedEmpty = false)
        {
            BottleId = bottleId; BeforeMl = beforeMl; RemainingMl = remainingMl;
            AlcoholDose = alcoholDose; StressRelief = stressRelief; Servings = servings;
            StoredEmpty = storedEmpty;
        }

        public int BottleId { get; }
        public int BeforeMl { get; }
        public int RemainingMl { get; }
        public bool Emptied => BottleId != 0 && RemainingMl == 0;
        public int AlcoholDose { get; }
        public int StressRelief { get; }
        public int Servings { get; }
        public bool StoredEmpty { get; }

        public VodkaBottleSipResult WithStoredEmpty() =>
            new VodkaBottleSipResult(BottleId, BeforeMl, RemainingMl, AlcoholDose, StressRelief, Servings, true);
    }

    /// <summary>Finite bottle identities and exact cumulative dose accounting; no scene or presentation state.</summary>
    public sealed class VodkaBottleState
    {
        public const int Capacity = 9;
        public const int FullMl = 500;
        public const int FullBottleSipCount = 15;
        public const int RefrigeratorMl = 100;
        private readonly int fullMl, sipCount;
        private readonly int[] ids = new int[Capacity];
        private readonly int[] remaining = new int[Capacity];
        private readonly int[] sipPhases = new int[Capacity];
        private readonly bool[] opened = new bool[Capacity];
        private int nextId, activeId, alcoholRemainder, stressRemainder, servingRemainder;
        public int Count { get; private set; }
        public int ActiveId => activeId;
        public int ActiveRemainingMl => GetRemainingMl(activeId);
        public int PreviewRemainingMl => Count == 0 ? 0 : remaining[SelectionIndex()];
        public bool ActiveOpened => Find(activeId) >= 0 && opened[Find(activeId)];
        public bool PreviewOpened => Count > 0 && opened[SelectionIndex()];

        public VodkaBottleState(int fullVolumeMl = FullMl, int fullSipCount = FullBottleSipCount)
        {
            if (fullVolumeMl <= 0 || fullSipCount <= 0 || fullSipCount > fullVolumeMl)
                throw new ArgumentOutOfRangeException(nameof(fullVolumeMl));
            fullMl = fullVolumeMl; sipCount = fullSipCount;
        }

        public sealed class Checkpoint
        {
            internal readonly int[] Ids, Remaining, Phases;
            internal readonly bool[] Opened;
            internal readonly int NextId, ActiveId, Count, AlcoholRemainder, StressRemainder, ServingRemainder;
            internal Checkpoint(VodkaBottleState state)
            {
                Ids = (int[])state.ids.Clone(); Remaining = (int[])state.remaining.Clone();
                Phases = (int[])state.sipPhases.Clone(); Opened = (bool[])state.opened.Clone();
                NextId = state.nextId; ActiveId = state.activeId; Count = state.Count;
                AlcoholRemainder = state.alcoholRemainder; StressRemainder = state.stressRemainder;
                ServingRemainder = state.servingRemainder;
            }
        }
        public Checkpoint CaptureCheckpoint() => new Checkpoint(this);
        public void RestoreCheckpoint(Checkpoint saved)
        {
            if (saved == null) throw new ArgumentNullException(nameof(saved));
            saved.Ids.CopyTo(ids, 0); saved.Remaining.CopyTo(remaining, 0);
            saved.Phases.CopyTo(sipPhases, 0); saved.Opened.CopyTo(opened, 0);
            nextId = saved.NextId; activeId = saved.ActiveId; Count = saved.Count;
            alcoholRemainder = saved.AlcoholRemainder; stressRemainder = saved.StressRemainder;
            servingRemainder = saved.ServingRemainder;
        }

        public bool SetOpened(int expectedId, bool value)
        {
            int index = Find(expectedId);
            if (index < 0 || expectedId != activeId) return false;
            opened[index] = value; return true;
        }

        public int GetRemainingMl(int id)
        {
            int index = Find(id);
            return index >= 0 ? remaining[index] : 0;
        }

        public int FindSealedFull(int exceptId = 0)
        {
            for (int index = 0; index < Count; index++)
                if (ids[index] != exceptId && !opened[index] && remaining[index] == fullMl)
                    return ids[index];
            return 0;
        }

        public bool IsSealedFull(int id)
        {
            int index = Find(id);
            return index >= 0 && !opened[index] && remaining[index] == fullMl;
        }

        public bool TryRemoveSealedFull(int firstId, int secondId = 0)
        {
            if (!IsSealedFull(firstId) ||
                secondId != 0 && (firstId == secondId || !IsSealedFull(secondId))) return false;
            RemoveAt(Find(firstId));
            if (secondId != 0) RemoveAt(Find(secondId));
            return true;
        }

        public void Clear()
        {
            Array.Clear(ids, 0, ids.Length); Array.Clear(remaining, 0, remaining.Length);
            Array.Clear(sipPhases, 0, sipPhases.Length);
            Array.Clear(opened, 0, opened.Length);
            Count = 0; activeId = 0;
            alcoholRemainder = stressRemainder = servingRemainder = 0;
            // IDs are not reused on an inventory reset: stale prepared swallows remain invalid.
        }

        public bool TryAdd(int count, int initialMl = -1, bool initiallyOpened = false)
        {
            if (initialMl == -1) initialMl = fullMl;
            if (count <= 0 || count > Capacity - Count || initialMl <= 0 || initialMl > fullMl) return false;
            for (int i = 0; i < count; i++)
            {
                nextId = nextId == int.MaxValue ? 1 : nextId + 1;
                ids[Count] = nextId;
                remaining[Count] = initialMl;
                opened[Count] = initiallyOpened;
                sipPhases[Count++] = 0;
            }
            return true;
        }

        public bool SelectBottle()
        {
            if (Find(activeId) >= 0) return true;
            if (Count == 0) return false;
            activeId = ids[SelectionIndex()];
            return true;
        }

        // The missing interval after confession ends with one full bottle.
        // Prefer an existing full one. If all are partial, refill only the selected
        // bottle, keeping its identity and the dose already credited for past sips.
        public bool SelectOrRefillFullBottle()
        {
            if (Count == 0) return false;
            int index = SelectionIndex();
            if (remaining[index] < fullMl)
            {
                for (int i = 0; i < Count; i++)
                    if (remaining[i] == fullMl) { index = i; break; }
            }
            activeId = ids[index];
            remaining[index] = fullMl;
            sipPhases[index] = 0;
            return true;
        }

        public bool TryRemoveActive(int expectedId)
        {
            int index = Find(expectedId);
            if (index < 0 || activeId != expectedId) return false;
            RemoveAt(index);
            return true;
        }

        public bool TryRemove(int count)
        {
            if (count <= 0 || count > Count) return false;
            for (int i = 0; i < count; i++)
            {
                int index = Count - 1;
                if (ids[index] == activeId && Count > 1) index--;
                RemoveAt(index);
            }
            return true;
        }

        public bool TryPreviewFinalDose(int expectedBottleId, int fullAlcoholDose, out int dose)
        {
            dose = 0;
            int index = Find(expectedBottleId);
            if (index < 0 || expectedBottleId != activeId || remaining[index] > NominalSipVolume(index))
                return false;
            dose = (int)((alcoholRemainder + (long)remaining[index] * fullAlcoholDose) / fullMl);
            return true;
        }

        private int NominalSipVolume(int index)
        {
            int phase = sipPhases[index];
            return (phase + 1) * fullMl / sipCount - phase * fullMl / sipCount;
        }

        public bool TrySip(int expectedBottleId, int fullAlcoholDose, int fullStressRelief, int fullServings,
            out VodkaBottleSipResult result)
        {
            result = default;
            int index = Find(expectedBottleId);
            if (expectedBottleId == 0 || expectedBottleId != activeId || index < 0 ||
                fullAlcoholDose < 0 || fullStressRelief < 0 || fullServings < 0) return false;
            int before = remaining[index];
            // Consecutive integer boundaries give 33, 33, 34 ml: fifteen sips
            // finish 500 ml exactly, and a 100 ml source finishes in three.
            // Keep each bottle's phase through stow/switch rather than restarting its rounding.
            int volume = Math.Min(NominalSipVolume(index), before);
            int after = before - volume;
            int alcohol = TakeDose(ref alcoholRemainder, volume, fullAlcoholDose);
            int stress = TakeDose(ref stressRemainder, volume, fullStressRelief);
            int servings = TakeDose(ref servingRemainder, volume, fullServings);
            remaining[index] = after;
            sipPhases[index]++;
            result = new VodkaBottleSipResult(expectedBottleId, before, after, alcohol, stress, servings);
            if (after == 0) RemoveAt(index);
            return true;
        }

        private int TakeDose(ref int remainder, int volume, int fullDose)
        {
            long numerator = remainder + (long)volume * fullDose;
            remainder = (int)(numerator % fullMl);
            return (int)(numerator / fullMl);
        }

        private int Find(int id)
        {
            if (id == 0) return -1;
            for (int i = 0; i < Count; i++) if (ids[i] == id) return i;
            return -1;
        }

        private int SelectionIndex()
        {
            int active = Find(activeId);
            if (active >= 0) return active;
            for (int i = 0; i < Count; i++) if (opened[i] || remaining[i] < fullMl) return i;
            return 0;
        }

        private void RemoveAt(int index)
        {
            if (ids[index] == activeId) activeId = 0;
            for (int i = index; i < Count - 1; i++)
            { ids[i] = ids[i + 1]; remaining[i] = remaining[i + 1]; sipPhases[i] = sipPhases[i + 1]; opened[i] = opened[i + 1]; }
            Count--; ids[Count] = 0; remaining[Count] = 0; sipPhases[Count] = 0; opened[Count] = false;
        }
    }
}

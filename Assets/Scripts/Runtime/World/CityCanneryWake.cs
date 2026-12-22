using UnityEngine;

namespace BarPromenade
{
    /// <summary>Prepare a manual animation graph per frame on approach. No
    /// partially assembled crew is ever exposed to the gameplay camera.</summary>
    internal sealed class CityCanneryWake
    {
        internal const int Driver = 4;
        private readonly VillageResidentPresentation[] actors;
        private readonly WorldDistancePresentation[] covers;
        private readonly NpcWardrobe[] wardrobes;
        private int previousFrame = -1;

        internal CityCanneryWake(VillageResidentPresentation[] actors)
        {
            this.actors = actors;
            covers = new WorldDistancePresentation[actors.Length];
            wardrobes = new NpcWardrobe[actors.Length];
        }

        internal void Bind(int index)
        {
            var actor = actors[index];
            covers[index] = new WorldDistancePresentation(actor.transform);
            if (actor.TryGetComponent(out NpcWardrobe wardrobe) && wardrobe.IsModular)
                wardrobes[index] = wardrobe;
        }

        internal bool Preparing(int index) => !covers[index].IsVisible;

        // A direct seek, paused inspection or teleport always has complete
        // poses in its first visible frame, even if there was no lead time.
        internal void Apply(int frame, bool factory, bool truck, bool approachFactory, bool approachTruck,
            Vector3 factoryPosition, Vector3 truckPosition)
        {
            // The driver has a separate seat contact search after graph creation.
            for (int i = actors.Length - 1; i >= 0; i--)
            {
                var actor = actors[i];
                bool visible = i == Driver ? truck : factory;
                bool near = i == Driver ? approachTruck : approachFactory;
                if (visible)
                {
                    if (!actor.gameObject.activeSelf) actor.gameObject.SetActive(true);
                    if (!Preparing(i)) continue;
                    covers[i].SetVisible(true);
                    if (Application.isPlaying && wardrobes[i]) wardrobes[i].Street.Register();
                    continue;
                }

                if (!near)
                {
                    if (actor.gameObject.activeSelf) actor.gameObject.SetActive(false);
                    if (Preparing(i)) covers[i].SetVisible(true);
                    continue;
                }
                if (Preparing(i)) continue;
                if (frame == previousFrame)
                {
                    // A handoff ending at the same time as another role
                    // starts warming must not leave the old role visible.
                    if (actor.gameObject.activeSelf) actor.gameObject.SetActive(false);
                    continue;
                }
                previousFrame = frame;
                // Park at the owner, not the district origin. No proximity
                // effects or footstep listeners should see a rig across town.
                actor.transform.position = i == Driver ? truckPosition : factoryPosition;
                actor.gameObject.SetActive(true);
                if (Application.isPlaying && wardrobes[i]) wardrobes[i].Street.Unregister();
                covers[i].SetVisible(false);
                actor.Initialize();
            }
        }

        internal void CancelPreparation()
        {
            for (int i = 0; i < actors.Length; i++)
            {
                if (covers[i] == null || !Preparing(i)) continue;
                if (actors[i] && actors[i].gameObject.activeSelf) actors[i].gameObject.SetActive(false);
                covers[i].SetVisible(true);
            }
        }
    }

    public sealed partial class CityCanneryController
    {
        private void UpdateCrewVisibility(bool live)
        {
            bool factory = FactoryPresentationActive, truck = TruckPresentationActive;
            bool approachFactory = false, approachTruck = false;
            if (live && !ForcePresentation && hero && (!factory || !truck))
            {
                Vector3 eye = hero.position;
                // Keep the preparation band within the existing hysteresis
                // interval so an exiting group goes straight to sleep.
                const float edge = WorldDistancePresentation.ExitDistance - 2f;
                approachFactory = !factory && FactoryPresentationBounds.SqrDistance(eye) <= edge * edge;
                approachTruck = !truck && HasSpawnedTruck && TruckPresentationBounds.SqrDistance(eye) <= edge * edge;
                if (Snapshot.Stage is CityFishSupplyStage.UnloadFish or CityFishSupplyStage.LoadFinished)
                    approachFactory = approachTruck = approachFactory || approachTruck;
            }
            crewWake.Apply(Time.frameCount, factory, truck, approachFactory, approachTruck,
                approachFactory ? Plan.Origin : default, approachTruck ? Truck.position : default);
            if (crewWake.Preparing(CityCanneryWake.Driver))
                EnsureDriverSeatFit(preparing: true);
        }
    }
}

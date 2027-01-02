using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    internal sealed partial class ApartmentPassage
    {
        // Outside sill is the street face of a 16 cm slab. The inside grip
        // datum is 22.5 mm behind the centre of the 8 cm panelled lining.
        private const float BarDepth = .16f + .04f - .0225f;
        private static Vector3 BarSill => Vector3.forward *
            (BarInteriorLayoutPlanner.EntranceDoorColliderCenter.z - .0225f);
        private bool barDoor;
        private BarEntrance barEntrance;
        private BarInteriorRoot barSource;
        private BarInteriorLayoutPlan barLayout;
        private Transform barRoom;
        private BarInteriorAtmosphere barAtmosphere;
        private Volume barMood;
        private float[] barLightLevels;
        private readonly List<Mount> barParts = new();

        private BarCrowdController barCrowd;
        private BarBartenderPresentation bartender;
        private Transform guestOwner, bartenderOwner;
        private Vector3 musicDock;

        // An inactive parent tears down the bartender graph and resets the
        // guests' poses. Keep the cast live across both scene handoffs.
        private void MoveBarCast(Transform parent)
        {
            barCrowd.GuestRoot.SetParent(parent, false);
            if (bartender) bartender.transform.SetParent(parent, false);
        }

        private void RefreshBarContacts()
        {
            if (bartender)
                bartender.Registry.ConfigureWipeSurface(barRoom.Find("Counter Top").GetComponent<Renderer>());
            foreach (var guest in barCrowd.Patrons)
                if (guest.Drinking) guest.Drinking.RefreshSurfaceContacts();
        }

        private void ReturnBarCast()
        {
            if (guestOwner) barCrowd.GuestRoot.SetParent(guestOwner, false);
            if (bartenderOwner) bartender.transform.SetParent(bartenderOwner, false);
        }

        internal BarCrowdController TakeCrowd(Transform owner)
        {
            barCrowd.transform.SetParent(owner, false);
            barCrowd.GuestRoot.SetParent(owner, false);
            barCrowd.AutoAdvance = true;
            return barCrowd;
        }

        internal BarBartenderPresentation TakeBartender(Transform owner, Transform hero)
        {
            if (!bartender) return null;
            bartender.transform.SetParent(owner, false);
            BarBartenderWorldBuilder.AttachHeroAttention(bartender, bartender.Registry, hero);
            return bartender;
        }

        internal void BindBar(BarEntrance entrance, BarInteriorRoot interior)
        {
            barEntrance = entrance;
            if (!interior)
            {
                // Sample the first poses at the authored origin immediately
                // before moving them to the street, in the same frame.
                var host = Pivot(transform, "Bar guests", Vector3.zero);
                barCrowd = host.gameObject.AddComponent<BarCrowdController>();
                barCrowd.AutoAdvance = false;
                barCrowd.Initialize(barRoom, barLayout, unchecked((int)barLayout.StableSeed));
                bartender = BarBartenderWorldBuilder.TryBuild(host, barLayout, null,
                    barRoom.Find("Counter Top").GetComponent<Renderer>());
                return;
            }
            barLayout = interior.Layout;
            barRoom = interior.Room;
            barAtmosphere = interior.Atmosphere;
            barCrowd = interior.Crowd;
            bartender = interior.Bartender;
            guestOwner = barCrowd.GuestRoot.parent;
            bartenderOwner = bartender ? bartender.transform.parent : null;
            if (!enteringStreetDoor) MoveBarCast(transform);
            else
            {
                interior.Ambience.transform.SetParent(transform, false);
                ReceiveBed(interior.Ambience);
            }
        }

        private void JoinBar(DoorShot spec)
        {
            if (enteringStreetDoor && !incomingBed)
                ReceiveBed(Pivot(transform, "Bar Ambience", Vector3.zero).gameObject.AddComponent<BarAmbiencePlayer>());

            MoveBarCast(room);
            RefreshBarContacts();

            // Borrow only the practicals and grade. The reflection controller
            // and its native-space bounds stay asleep until normal play.
            var lights = barAtmosphere.PracticalLights;
            barLightLevels = new float[lights.Count];
            for (int i = 0; i < lights.Count; i++)
            {
                barLightLevels[i] = lights[i].intensity;
                lights[i].transform.SetParent(room, false);
            }
            barMood = barAtmosphere.PostProcessVolume;
            barMood.transform.SetParent(room, false);

            // Keep both authored finishes, with their real hardware on opposite
            // faces of one leaf. Only the fitting under the hand turns.
            var frame = Pivot(room, "Bar door axis", Vector3.zero);
            frame.SetPositionAndRotation(sill, Basis);
            float middle = enteringStreetDoor ? -.12f : .12f - BarDepth;
            hinge = Pivot(frame, "Bar hinge", new Vector3(spec.hinge, 0f, middle));
            lever = Pivot(hinge, "Bar spindle", new Vector3(spec.spindle - spec.hinge, spec.grip.y, spec.grip.z - middle));
            gripPoint = Pivot(lever, "Press", Vector3.right * (spec.grip.x - spec.spindle));
            var other = DoorShot.Get(enteringStreetDoor ? DoorView.BarOut : DoorView.BarIn);
            reverseGrip = Pivot(hinge, "Reverse grip", new Vector3(-other.grip.x - spec.hinge,
                other.grip.y, -BarDepth - other.grip.z - middle));
            freeEdge = Pivot(hinge, "Latch edge", new Vector3(-2f * spec.hinge, spec.grip.y, 0f));

            var facade = barEntrance.transform.parent;
            MovingLeaf = MountPart(facade, "Bar Door", hinge);
            MountPart(facade, "Bar Door Panels", hinge);
            MountPart(facade, "Bar Door Transom Glass", hinge);
            MountPart(facade, "Bar Door Furniture", enteringStreetDoor ? lever : hinge);
            var leaf = barCrowd.EntranceHinge;
            MountPart(leaf, "Entrance Door", hinge);
            MountPart(leaf, "Entrance Door Panels", hinge);
            MountPart(leaf, "Entrance Door Transom Glass", hinge);
            MountPart(leaf, "Entrance Door Furniture", enteringStreetDoor ? hinge : lever);
            Hide(leaf.Find("Entrance Door Collision"));
        }

        private Transform MountPart(Transform owner, string name, Transform pivot)
        {
            var part = owner.Find(name);
            if (!part) throw new InvalidOperationException("Missing bar door part: " + name);
            barParts.Add(new Mount(part, pivot));
            return part;
        }

        private void SetBarLight(float gain)
        {
            var lights = barAtmosphere.PracticalLights;
            for (int i = 0; i < lights.Count; ++i)
                lights[i].intensity = barLightLevels[i] * gain;
        }

        private void RestoreBar()
        {
            foreach (var part in barParts) part.Restore();
            if (enteringStreetDoor) MoveBarCast(guestOwner ? transform : barCrowd.transform);
            else ReturnBarCast();
            barRoom.SetParent(worldOwner, false);
            RefreshBarContacts();
            if (barMood)
            {
                barMood.weight = 1f;
                barMood.transform.SetParent(barAtmosphere.transform, false);
                SetBarLight(1f);
                foreach (var light in barAtmosphere.PracticalLights)
                    light.transform.SetParent(barAtmosphere.transform, false);
            }
            if (barSource)
            {
                barSource.Music.RestoreAfterPassage(musicDock);
                // The parked bar will be woken on a subsequent visit.
                var camera = sourceFollow.Camera;
                camera.tag = "MainCamera";
                camera.depth = sourceDepth;
                if (landingListener) landingListener.enabled = true;
                if (sourceSun) sourceSun.enabled = true;
            }
            else if (incomingBed && worldOwner.TryGetComponent<BarInteriorRoot>(out _))
                incomingBed.transform.SetParent(worldOwner, false);
        }

        private void CancelBarCast()
        {
            if (guestOwner) ReturnBarCast();
            else if (barCrowd && barCrowd.transform.parent == transform)
                Destroy(barCrowd.gameObject);
        }

        internal Transform TakeBarRoom(Transform owner)
        {
            barRoom.SetParent(owner, false);
            return barRoom;
        }

        internal BarInteriorAtmosphere TakeBarAtmosphere(Transform owner)
        {
            barAtmosphere.transform.SetParent(owner, false);
            Destroy(worldOwner.gameObject);
            return barAtmosphere;
        }

        internal BarAmbiencePlayer TakeBarAmbience(Transform owner)
        {
            incomingBed.transform.SetParent(owner, false);
            return (BarAmbiencePlayer)incomingBed;
        }
    }
}

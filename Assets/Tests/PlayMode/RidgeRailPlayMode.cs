using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BarPromenade.Tests.PlayMode
{
    internal static class RidgeRailPlayMode
    {
        internal static IEnumerator Verify(CityGameRoot city, InputTestFixture input = null,
            Keyboard keyboard = null, Mouse mouse = null)
        {
            var player = city.Player;
            var motor = player.Motor;
            var hero = player.GameObject.transform;
            var rig = hero.GetComponent<PlayerAnimatedInteractionController>();
            var body = ((Player3DCharacterPresentation)player.Visual).Registry;
            var hands = body.GetComponent<NpcHandPose>();
            var follow = city.Camera.GetComponent<PlayerCameraFollow>();
            var bridge = CityHillsideQuarterPlan.ForLayout(city.Layout).Bridges.Single(b => b.Id == "summit");
            city.EnsureDistrictAt(bridge.DeckCenterWorld);
            var sites = Object.FindObjectsByType<RidgeRailInteraction>(FindObjectsInactive.Include)
                .OrderBy(site => site.Rest.Feet.x).ToArray();
            Assert.That(sites.Length, Is.EqualTo(3), "Garage, upper bridge and east gallery");
            Assert.That(RidgePassagePlan.EastRest(city.Layout, out var bay, out _, out _), Is.True);
            Assert.That(Vector3.Distance(sites[2].Rest.Feet, bay), Is.LessThan(.01f));
            Assert.That(sites[0].Rest.Feet.y, Is.EqualTo(RidgeGaragePlan.ForLayout(city.Layout).RoofArrival.y).Within(.01f));
            var passing = bridge.NorthFootTraffic().Where(p => Mathf.Abs(p.x - bridge.DeckCenterWorld.x) < 2f);
            Assert.That(passing.Count(), Is.EqualTo(2));
            foreach (var p in passing)
                Assert.That(sites[1].Rest.Feet.z - p.z, Is.GreaterThan(
                    hero.GetComponent<CharacterController>().radius + CityPedestrianPlanner.AgentRadius));

            var probe = hero.gameObject.AddComponent<StreetUtilityContactProbe>();
            bool owned = input == null, focused = GameInput.MovementFocused, orbit = follow.OrbitInputEnabled;
            float frame = Time.captureDeltaTime;
            var start = new Pose(hero.position, hero.rotation);
            if (owned)
            {
                input = new InputTestFixture();
                input.Setup();
            }
            try
            {
                Time.captureDeltaTime = .075f;
                keyboard ??= InputSystem.AddDevice<Keyboard>();
                mouse ??= InputSystem.AddDevice<Mouse>();
                GameInput.HandleApplicationFocus(true);
                follow.SetOrbitInputEnabled(true);
                foreach (var site in sites)
                {
                    var rest = site.Rest;
                    string label = site.transform.parent.name;
                    Debug.Log("Ridge rail approach: " + label);
                    city.PrepareBankArrival(rest.Feet);
                    Vector3 root = rest.Feet + Vector3.up * PlayerFactory.GroundedRootOffset;
                    var dock = RidgeRailInteraction.Dock(rest);
                    foreach (var endpoint in new[] { dock.Entry, dock.Exit })
                    {
                        Assert.That(Vector3.Distance(endpoint.RootPosition, root), Is.LessThan(.001f));
                        Assert.That(Vector3.Angle(endpoint.RootRotation * Vector3.forward, rest.Facing), Is.LessThan(.1f));
                        Assert.That(Vector3.Dot(dock.ActionHip - endpoint.HipPosition, rest.Facing), Is.GreaterThan(.08f));
                        Assert.That(dock.ActionHip.y, Is.LessThan(endpoint.HipPosition.y));
                    }
                    motor.Teleport(root - rest.Facing * .64f);
                    hero.rotation = Quaternion.LookRotation(rest.Facing);
                    Physics.SyncTransforms();
                    follow.Snap();
                    for (int i = 0; i < 70 && !ReferenceEquals(player.Interactor.ActiveInteractable, site); i++) yield return null;
                    Assert.That(player.Interactor.ActiveInteractable, Is.SameAs(site),
                        $"{label} at {hero.position}, target {root}, grounded {motor.IsGrounded}, enabled {site.isActiveAndEnabled}");
                    Assert.That(site.PromptKey, Is.EqualTo("interaction.ridge_rail_lean"));
                    if (site == sites[1])
                    {
                        var occupied = new GameObject("Occupied rail") { layer = CityPedestrianCollision.LayerIndex };
                        occupied.transform.position = rest.Feet + Vector3.up;
                        occupied.AddComponent<SphereCollider>().radius = .22f;
                        Physics.SyncTransforms();
                        bool offered = site.CanInteract(player.Interactor);
                        occupied.SetActive(false);
                        Object.Destroy(occupied);
                        Assert.That(offered, Is.False, "A resident already at the rail excludes the hero");
                    }

                    yield return PressE();
                    for (int i = 0; i < 100 && rig.Phase != PlayerAnimatedInteractionPhase.Looping; i++) yield return null;
                    Assert.That(rig.Phase, Is.EqualTo(PlayerAnimatedInteractionPhase.Looping), label + " " + hero.position);
                    foreach (var name in new[] { PlayerDialogueActions.EnterClip, PlayerDialogueActions.ListenClip, PlayerDialogueActions.ExitClip })
                    {
                        Assert.That(body.TryGetAnimation(name, out var binding), Is.True, name);
                        Assert.That(binding.Looping, Is.EqualTo(name == PlayerDialogueActions.ListenClip), name);
                    }
                    Assert.That(Vector3.Distance(hero.position, root), Is.LessThan(.04f));
                    Assert.That(Vector3.Distance(body.Anchors.Pelvis.position, dock.ActionHip), Is.LessThan(.015f));
                    Assert.That(motor.InputEnabled, Is.False);
                    Assert.That(site.PromptKey, Is.EqualTo("interaction.ridge_rail_leave"));
                    float maxError = 0f, maxTravel = 0f;
                    int samples = 0;
                    Vector3 left = default, right = default;
                    probe.Sample = () =>
                    {
                        if (rig.Phase != PlayerAnimatedInteractionPhase.Looping) return;
                        if (samples++ == 0)
                        {
                            left = body.Anchors.LeftFoot.position;
                            right = body.Anchors.RightFoot.position;
                        }
                        maxTravel = Mathf.Max(maxTravel, Vector3.Distance(left, body.Anchors.LeftFoot.position),
                            Vector3.Distance(right, body.Anchors.RightFoot.position));
                        foreach (var binding in hands.Hands)
                        {
                            var palm = hands.GetAnatomicalFrame(binding.IsLeft);
                            Vector3 centre = binding.Hand.position + binding.Hand.rotation * palm.PalmCentreInHand;
                            var target = rest.RailTop + rest.RailRight * (binding.IsLeft ? -.27f : .27f);
                            maxError = Mathf.Max(maxError, Vector3.Distance(centre, target));
                        }
                    };
                    yield return null;
                    yield return null;
                    Assert.That(follow.FixedPoseActive, Is.True);
                    Assert.That(Vector3.Distance(city.Camera.transform.position, rest.RailTop), Is.LessThan(1.4f));
                    if (site == sites[1])
                    {
                        Quaternion before = city.Camera.transform.rotation;
                        mouse.MakeCurrent();
                        input.Set(mouse.delta, new Vector2(90f, -40f), queueEventOnly: true);
                        yield return null;
                        yield return null;
                        Assert.That(Quaternion.Angle(before, city.Camera.transform.rotation), Is.GreaterThan(2f));
                        using (GameTimeScaleRuntime.AcquirePause())
                        {
                            float frozen = rig.ClipProgress;
                            input.Set(mouse.delta, new Vector2(-70f, 30f), queueEventOnly: true);
                            Quaternion hold = city.Camera.transform.rotation;
                            yield return null;
                            yield return null;
                            Assert.That(rig.ClipProgress, Is.EqualTo(frozen).Within(.001f));
                            Assert.That(Quaternion.Angle(hold, city.Camera.transform.rotation), Is.LessThan(.1f));
                            Assert.That(site.CanInteract(player.Interactor), Is.False);
                        }
                        yield return null;
                    }
                    probe.Sample = null;
                    Assert.That(samples, Is.GreaterThan(0));
                    Assert.That(maxError, Is.LessThan(.033f), label + " both palms on cap");
                    Assert.That(maxTravel, Is.LessThan(.015f), label + " planted boots");
                    if (site == sites[2])
                    {
                        site.enabled = false;
                        site.enabled = true;
                    }
                    else
                    {
                        yield return PressE();
                        for (int i = 0; i < 60 && rig.IsActive; i++) yield return null;
                    }
                    Assert.That(rig.IsActive || follow.FixedPoseActive, Is.False, label + " cleanup");
                    Assert.That(player.Interactor.InputEnabled && motor.InputEnabled, Is.True, label);
                    Assert.That(Vector3.Distance(hero.position, root), Is.LessThan(.06f), label);
                }
            }
            finally
            {
                probe.Sample = null;
                Object.Destroy(probe);
                if (rig.IsActive) rig.CancelActiveInteraction();
                if (owned) input.TearDown();
                GameInput.HandleApplicationFocus(focused);
                Time.captureDeltaTime = frame;
                follow.SetOrbitInputEnabled(orbit);
                city.EnsureDistrictAt(start.position);
                motor.Teleport(start.position);
                hero.rotation = start.rotation;
                follow.Snap();
            }

            IEnumerator PressE()
            {
                keyboard.MakeCurrent();
                input.Press(keyboard.eKey, queueEventOnly: true);
                yield return null;
                input.Release(keyboard.eKey, queueEventOnly: true);
                yield return null;
            }
        }
    }
}

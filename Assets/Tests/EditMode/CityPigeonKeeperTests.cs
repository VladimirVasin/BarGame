using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityPigeonKeeperTests
    {
        [Test]
        public void Loft_YardRoundKeepsHandsAndBirdOnTheirActualSupports()
        {
            var root = new GameObject("Keeper and six loft birds");
            try
            {
                GameSessionState.BeginNewGame();
                Assert.That(GameSessionState.TryPrepareGameTimeAt(720), Is.True);
                var layout = CityLayoutGenerator.Generate(CityBlueprintCatalog.Default,
                    CityGenerationSettings.Default, GameSessionState.DefaultCitySeed);
                var loft = CityPigeonLoftWorld.Build(root.transform, layout);
                var keeper = loft.GetComponent<CityPigeonKeeper>();
                var flock = loft.GetComponentInChildren<CityPigeonFlock>();
                var actor = keeper.Worker;
                keeper.AutoAdvance = false;
                actor.GetComponent<DefaultNpcBodyShape>().ValidateBindings();
                var parts = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                SkinnedMeshRenderer Part(string name) => parts.Single(p => p.name == name);
                var face = Part("GEO_FaceSurface");
                float Weight(SkinnedMeshRenderer part, string key)
                {
                    int index = CharacterJointDeformation.FindShape(part.sharedMesh, key);
                    Assert.That(index, Is.GreaterThanOrEqualTo(0), key);
                    return part.GetBlendShapeWeight(index);
                }
                foreach (string item in new[] { "CLO_Hat_everydayPeak", "GEO_HandFinger2.R",
                    "CLO_Outer_workBody", "CLO_Boot_workShoe.L", "GEO_FaceSurface" })
                    Assert.That(Part(item).enabled && !Part(item).forceRenderingOff, Is.True, item);
                Assert.That(Part("GEO_HandFinger2.R").sharedMesh.vertexCount,
                    Is.GreaterThan(Part("GEO_HandFinger2.L").sharedMesh.vertexCount));
                var observer = new GameObject("Observer").transform;
                observer.SetParent(root.transform);
                keeper.PresentationObserver = observer;
                observer.position = loft.position + Vector3.left * 21f;
                double dawn = 360d / GameTimeState.GameMinutesPerRealSecond;
                keeper.ApplyAt(dawn + 11d);
                Assert.That(keeper.HandContactError, Is.LessThan(.035f), "scoop");
                keeper.ApplyAt(dawn + 24d + 11d*25d/33d);
                Assert.That(keeper.HandContactError, Is.LessThan(.035f), "bowl");
                double noon = 720d / GameTimeState.GameMinutesPerRealSecond;
                keeper.ApplyAt(noon);
                var fingers = actor.GetComponent<NpcHandPose>();
                var vice = keeper.DayViceContact;
                var lid = keeper.DayGrainContact;
                var viceRest = vice.rotation;
                Vector3 lidRest = lid.position;
                bool crying = false, recovered = false, adjusted = false, landed = false, departed = false;
                bool turned = false, lifted = false, approaching = false, secondVisit = false;
                float bestSmile = 0f;
                const float step = .1f;
                for (int i = 0; i < (keeper.NominalDayCycleSeconds*2+60f)/step; i++)
                {
                    keeper.AdvanceAt(noon,step);
                    if (keeper.IsCrying && keeper.CryWeight > .999f)
                    {
                        Assert.That(keeper.CryContactError, Is.LessThan(.045f));
                        crying |= Weight(face, "Tears") > 90f && Weight(face, "Strain") > 90f;
                    }
                    if (crying && !keeper.IsCrying) recovered |= Weight(face,"Tears") == 0f;
                    adjusted |= Weight(Part("GEO_HandThumb.R"), "TurnBand") > 70f;
                    if ((lid.position-lidRest).sqrMagnitude > .04f*.04f)
                        lifted |= Vector3.Distance(lid.position, fingers.CylinderCentre(false)) < .035f;
                    if (Quaternion.Angle(viceRest,vice.rotation) > 5f)
                        turned |= Vector3.Distance(vice.position, fingers.CylinderCentre(false)) < .035f;
                    if (keeper.CurrentDayTask != CityPigeonKeeperDayTask.Sweep) continue;
                    Physics.SyncTransforms();
                    flock.Advance(step);
                    Assert.That(flock.BirdCount, Is.EqualTo(6));
                    Assert.That(flock.FlyingCount, Is.InRange(0,2));
                    int bird = flock.ShoulderBird;
                    if (bird >= 0 && flock.IsFlying(bird)) approaching = true;
                    if (bird >= 0 && !flock.IsFlying(bird))
                    {
                        landed = true;
                        Assert.That(keeper.OfferingGrain, Is.True);
                        Assert.That(Vector3.Distance(flock.GetBirdTransform(bird).position, keeper.ShoulderPoint),
                            Is.LessThan(.003f));
                        var head = actor.Head.position;
                        Assert.That(Vector3.Dot(keeper.ShoulderPoint-head,actor.transform.right), Is.InRange(.14f,.32f));
                        bestSmile = Mathf.Max(bestSmile,Weight(face,"Tender"));
                        Assert.That(fingers.LeftGripWeight, Is.GreaterThan(.8f));
                    }
                    if (landed && bird < 0) departed = true;
                    if (departed && flock.ShoulderLandings >= 2 && bird >= 0 && !flock.IsFlying(bird))
                    {
                        secondVisit = true;
                        int flying = flock.FlyingCount;
                        keeper.ApplyAt(noon);
                        Assert.That(flock.ShoulderBird, Is.EqualTo(-1));
                        Assert.That(flock.FlyingCount, Is.EqualTo(flying));
                        Assert.That(keeper.OfferingGrain, Is.False);
                        break;
                    }
                }
                Assert.That(approaching && landed && departed, Is.True,
                    $"Approach {approaching}, landing {landed}, departure {departed}. " + flock.DescribeRoutes());
                Assert.That(secondVisit, Is.True, flock.DescribeRoutes());
                Assert.That(bestSmile, Is.GreaterThan(85f));
                Assert.That(crying && recovered && adjusted, Is.True, "Grief, recovery and ring gesture");
                Assert.That(lifted && turned, Is.True, $"Lid {lifted}, vice {turned}");
            }
            finally
            {
                Object.DestroyImmediate(root);
                GameSessionState.BeginNewGame();
            }
        }
    }
}

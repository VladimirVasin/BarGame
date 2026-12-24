using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests.EditMode
{
    public sealed class CityCobblerMasterTests
    {
        [Test]
        public void Boots_OnePaymentChangesThePairAndSurvivesWardrobeAndCheckpoint()
        {
            GameSessionState.BeginNewGame();
            var root = new GameObject("Footwear fitting");
            try
            {
                var hero = Player3DResources.Instantiate(root.transform);
                var clothes = hero.GetComponent<PlayerWardrobe>();
                var foot = (SkinnedMeshRenderer)hero.MeshBindings.Single(b=>b.MeshName=="CLO_Boot.R").Renderer;
                var leather = foot.sharedMesh;
                clothes.BindSession();
                Assert.That(clothes.InSneakers,Is.True);
                Assert.That(clothes.GetEquippedItem("boots"),Is.EqualTo(HeroOutfit.Sneakers));
                Assert.That(clothes.IsEquipped(HeroOutfit.Martens),Is.False);
                Assert.That(clothes.IsRendererWorn(foot),Is.True);
                var canvas = foot.sharedMesh;
                Assert.That(canvas,Is.Not.SameAs(leather));
                Assert.That(canvas.vertexCount,Is.GreaterThan(leather.vertexCount));
                hero.GetComponent<PlayerBootDeformation>().ApplyPose();
                var pair = InventoryItemModelFactory.BuildPreviewModel(InventoryItemId.CobblerBoots,root.transform);
                var uppers = pair.GetComponentsInChildren<MeshRenderer>(true);
                Assert.That(uppers.Length,Is.EqualTo(4));
                Assert.That(uppers.Single(p=>p.name=="PairCLO_Boot.R").sharedMaterial,Is.SameAs(foot.sharedMaterial));
                GameSessionState.TrySetDebugCash(99);
                Assert.That(GameSessionState.TryBuyMartens(),Is.False);
                Assert.That(GameSessionState.CashBalance,Is.EqualTo(99));
                GameSessionState.TrySetDebugCash(200);
                var before = GameSessionState.CaptureCheckpoint();
                Assert.That(GameSessionState.TryBuyMartens(),Is.True);
                Assert.That(GameSessionState.TryBuyMartens(),Is.False);
                Assert.That(GameSessionState.CashBalance,Is.EqualTo(100));
                clothes.RestoreSessionWhenAvailable();
                Assert.That(foot.sharedMesh,Is.SameAs(leather));
                var after = GameSessionState.CaptureCheckpoint();
                clothes.Wear(HeroOutfit.Workwear);
                Assert.That(foot.sharedMesh,Is.SameAs(canvas));
                GameSessionState.RestoreCheckpoint(before);
                Assert.That(GameSessionState.OwnsMartens,Is.False);
                GameSessionState.RestoreCheckpoint(after);
                Assert.That(GameSessionState.OwnsMartens,Is.True);
                Assert.That(GameSessionState.Outfit.Boots,Is.EqualTo(HeroOutfit.Martens));
                Assert.That(GameSessionState.CashBalance,Is.EqualTo(100));
            }
            finally
            {
                Object.DestroyImmediate(root);
                GameSessionState.BeginNewGame();
            }
        }

        [Test]
        public void Workday_KeepsTheFamilyPairSeparateAndTheStitchInReach()
        {
            var root = new GameObject("Cobbler workday");
            try
            {
                GameSessionState.BeginNewGame();
                Assert.That(GameSessionState.TryPrepareGameTimeAt(720),Is.True);
                var layout = CityLayoutGenerator.Generate(CityBlueprintCatalog.Default,
                    CityGenerationSettings.Default,GameSessionState.DefaultCitySeed);
                var site = CityCobblerSitePlan.ForLayout(layout);
                var shop = CityCobblerWorld.Build(root.transform,site,true,out _);
                var worker = shop.GetComponent<CityCobblerWorker>();
                worker.AutoAdvance = false;
                var actor = worker.Worker;
                var offer = actor.GetComponent<CobblerBootSale>();
                var visitor = new GameObject("Visitor").AddComponent<PlayerInteractor>();
                visitor.transform.SetParent(shop, false);
                visitor.transform.localPosition = new Vector3(.32f,.48f,2.35f);
                Physics.SyncTransforms();
                Assert.That(PlayerInteractor.InteractionLayerMask & (1 << actor.gameObject.layer), Is.Not.Zero);
                Assert.That(offer.CanInteract(visitor), Is.True, "Offer from the aisle");
                visitor.transform.localPosition = new Vector3(-1.34f,.48f,2.35f);
                Assert.That(offer.CanInteract(visitor), Is.False, "No purchase through the window");
                var body = actor.GetComponent<DefaultNpcBodyShape>();
                body.ValidateBindings();
                Assert.That(body.HeightCm,Is.EqualTo(169));
                var hands = actor.GetComponent<NpcHandPose>();
                var parts = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                SkinnedMeshRenderer Skin(string key) => parts.Single(p=>p.name==key);
                foreach (var name in new[] {"GEO_FaceSurface","CobblerHorn","CobblerLenses",
                    "CLO_Outer_cardiganBody","CLO_ApronPanel","GEO_HandFinger0.L"})
                    Assert.That(Skin(name).enabled && !Skin(name).forceRenderingOff,Is.True,name);
                var pivot = Skin("CobblerHorn").bones.Single(b=>b.name=="Cobbler spectacles pivot");
                Assert.That(Skin("CobblerLenses").bones.Contains(pivot),Is.True);
                Transform Find(string key) => CityCobblerWorkerPlan.Anchor(shop,"ANCHOR_"+key);
                var left = Find("KeptBootLeft");
                var right = Find("KeptBootRight");
                var kept = left.position;
                var tip = Find("AwlTip");
                var welt = Find("Welt");
                double open = CityCobblerWorker.ShiftStartMinute / GameTimeState.GameMinutesPerRealSecond;
                double close = CityCobblerWorker.ShiftEndMinute / GameTimeState.GameMinutesPerRealSecond;
                float railError = 0, reach = 0, near = 10f, far = 0f;
                foreach (bool morning in new[] {true,false})
                {
                    bool held = false;
                    for (int frame=0; frame<=120; frame++)
                    {
                        double dt = frame*.075;
                        worker.ApplyAt(morning ? open-dt : close+dt);
                        if (worker.RailWeight<.999f) continue;
                        held = true;
                        railError = Mathf.Max(railError,worker.RailError);
                    }
                    Assert.That(held,Is.True,"Step rail "+morning);
                    worker.ApplyAt(morning ? open-1 : close+1);
                    Assert.That(worker.LampSwitchContactError,Is.LessThan(.025f),"Desk switch");
                }
                for (int i=0; i<=32; i++)
                {
                    worker.ApplyAt(open+240+i*.1d);
                    reach = Mathf.Max(reach,worker.HandContactError);
                    Assert.That(hands.LeftGripWeight,Is.GreaterThan(.99f));
                    Assert.That(hands.RightGripWeight,Is.GreaterThan(.99f));
                    Assert.That(worker.SoleContactError,Is.LessThan(.025f));
                    float gap = Vector3.Distance(tip.position,welt.position);
                    near = Mathf.Min(near,gap);
                    far = Mathf.Max(far,gap);
                }
                worker.ApplyAt(open+50);
                Assert.That(worker.Listening,Is.GreaterThan(.9f));
                worker.ApplyAt(open+57);
                Assert.That(worker.Customer.Present,Is.True);
                var pair = worker.Customer.Load;
                float inspect = Vector3.Distance(pair.position,actor.Head.position);
                Assert.That(left.position.y,Is.GreaterThan(pair.position.y+.25f));
                Assert.That(Vector3.Distance(left.position,right.position),Is.InRange(.075f,.09f));
                worker.ApplyAt(open+100);
                Assert.That(pair.localPosition.y,Is.EqualTo(1.192f).Within(.003f));
                worker.ApplyAt(open+165);
                Assert.That(worker.GlassesOff,Is.GreaterThan(.99f));
                Assert.That(Vector3.Distance(actor.Head.position,pivot.position),Is.GreaterThan(.14f));
                worker.ApplyAt(open+175);
                Assert.That(Vector3.Distance(actor.Head.position,pivot.position),Is.LessThan(.001f));
                worker.ApplyAt(open+360);
                Assert.That(pair.gameObject.activeSelf,Is.False);
                Assert.That(left.position,Is.EqualTo(kept));
                Assert.That(near,Is.LessThan(.002f));
                Assert.That(far,Is.InRange(.053f,.057f));
                string errors = $"Stitch {reach}, handrail {railError}, inspection {inspect}";
                Assert.That(reach,Is.LessThan(.025f),errors);
                Assert.That(railError,Is.LessThan(.035f),errors);
                Assert.That(inspect,Is.LessThan(.40f),errors);
            }
            finally
            {
                Object.DestroyImmediate(root);
                GameSessionState.BeginNewGame();
            }
        }
    }
}

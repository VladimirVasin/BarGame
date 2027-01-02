using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    // Coroutine assertions run before the interaction clip and IK have both sampled.
    [DefaultExecutionOrder(500)]
    internal sealed class HallButtonProbe : MonoBehaviour
    {
        internal CityHallDesk Desk;
        internal System.Action Sample;
        private void LateUpdate()
        {
            if (!Desk || !Desk.ButtonDown) return;
            Sample();
            Desk = null;
            Sample = null;
        }
    }

    public sealed partial class CityHallInquiryPlayModeTests
    {
        [UnityTest]
        public IEnumerator Insurance_PublicWindowFiveOfficesAndCollection() => Visit(false);

        [UnityTest]
        public IEnumerator Insurance_MisdirectionsKeepReferral() => Visit(true);

        private static IEnumerator EnterOffices()
        {
            yield return SceneManager.LoadSceneAsync(SceneIds.MainMenu, LoadSceneMode.Single);
            Assert.That(NewGameStartService.TryStart(NewGameLocation.CityHall,13*60));
            var deadline = Time.realtimeSinceStartup+60;
            CityHallInteriorRoot room;
            do
            {
                yield return null;
                room = Object.FindAnyObjectByType<CityHallInteriorRoot>();
                Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline));
            } while (!room || SceneTransitionService.IsTransitioning);
            Assert.That(AudioListener.volume, Is.Zero);
        }

        private static IEnumerator Visit(bool detours)
        {
            yield return EnterOffices();
            var room = Object.FindAnyObjectByType<CityHallInteriorRoot>();
            var hero = room.Player.GameObject.transform;
            var capsule = hero.GetComponent<CharacterController>();
            var camera = room.Camera;
            var follow = camera.GetComponent<PlayerCameraFollow>();
            var floorPlan = JsonUtility.FromJson<CityHallOffices.Plan>(Resources.Load<TextAsset>(CityHallOffices.PlanPath).text).floors;
            var probe = room.gameObject.AddComponent<HallButtonProbe>();
            var desks = room.GetComponentsInChildren<CityHallDesk>(true).ToDictionary(x => x.Id);
            Assert.That(desks.Count,Is.EqualTo(32));
            Assert.That(CityHallInquiry.Step,Is.EqualTo(-1));
            var folder = System.Environment.GetEnvironmentVariable("BP_HALL_CAPTURE");
            void Capture(string frame)
            {
                if (!string.IsNullOrEmpty(folder))
                    AreaCaptureFixture.CaptureCurrentCamera(camera,folder,frame,1024,576);
            }
            void Walk(float x,float z)
            {
                Vector3 end = new(x,hero.position.y,z);
                var motor = room.Player.Motor;
                try
                {
                    for (int i=0;i<260;i++)
                    {
                        // The motor checks the walkable area before the capsule sweep.
                        // Supply gravity on the simulated ticks between rendered frames.
                        if (motor.MoveTowardsApproachWaypoint(end,.028f,.033f)) return;
                        capsule.Move(Vector3.down*.072f);
                    }
                    Assert.Fail($"Obstruction at {hero.position} while heading to {end}");
                }
                finally { motor.CancelInteractionPoseMove(); }
            }

            IEnumerator CrossLanding()
            {
                // Face the reception from the head of the stairs. The original seam
                // stopped W at x=.88 even though the entire landing was unobstructed.
                bool focused = GameInput.MovementFocused;
                bool cursorFocused = GameCursor.ApplicationFocused;
                var input = new InputTestFixture();
                input.Setup();
                try
                {
                    // In batch mode the Game view has no OS keyboard focus.
                    InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
                    InputSystem.settings.editorInputBehaviorInPlayMode =
                        InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
                    var keys = InputSystem.AddDevice<Keyboard>();
                    GameInput.HandleApplicationFocus(true);
                    GameInput.ReadMovement(); // Clear the neutral-input latch after focus returns.
                    hero.rotation = Quaternion.Euler(0,90,0);
                    follow.RotateYaw(Mathf.DeltaAngle(follow.WalkingYaw,90));
                    follow.Snap();
                    yield return null;
                    Capture("landing");
                    var motor = room.Player.Motor;
                    input.Press(keys.wKey, queueEventOnly: true);
                    InputSystem.Update();
                    Assert.That(GameInput.ReadMovement(),Is.EqualTo(Vector2.up),
                        $"W={keys.wKey.isPressed}, focused={GameInput.MovementFocused}, allowed={GameInput.CanRead(GameInputContext.Movement)}");
                    float stop = Time.realtimeSinceStartup+6f;
                    while (hero.position.x < 1.78f)
                    {
                        if (Time.realtimeSinceStartup >= stop)
                            Assert.Fail($"W blocked at {hero.position}, input={GameInput.ReadMovement()}, enabled={motor.InputEnabled}, " +
                                $"grounded={motor.IsGrounded}, request={motor.RequestedPlanarVelocity}, yaw={follow.WalkingYaw}");
                        yield return null;
                    }
                    input.Release(keys.wKey, queueEventOnly: true);
                    InputSystem.Update();
                    yield return null;
                    yield return null;
                    Assert.That(hero.position.z,Is.EqualTo(10.82f).Within(.2f));
                    Capture("landing-crossed");
                }
                finally
                {
                    input.TearDown();
                    GameInput.HandleApplicationFocus(focused);
                    GameCursor.SetApplicationFocused(cursorFocused);
                }
                Walk(0,10.82f);
            }

            IEnumerator Talk(int id,int expected)
            {
                var desk = desks[id];
                yield return null;
                yield return null;
                Physics.SyncTransforms();
                Assert.That(desk.isActiveAndEnabled,"Floor for "+desk.name);
                Assert.That(room.Player.Interactor.ActiveInteractable,Is.SameAs(desk),desk.name+" at "+hero.position);
                Debug.Log("Insurance visit "+desk.name);
                desk.Interact(room.Player.Interactor);
                var session = desk.Session;
                Assert.That(session.IsActive,desk.name+" "+session.LastEndReason);
                var end = Time.realtimeSinceStartup + 55;
                bool shown = false;
                float contact = float.PositiveInfinity;
                if (id < 0)
                {
                    probe.Desk = desk;
                    probe.Sample = () =>
                    {
                        contact = desk.ContactError;
                        Capture("press"+id);
                    };
                }
                while (session.IsActive)
                {
                    yield return null;
                    if (!shown && session.Phase == DialoguePhase.Speaking && session.CurrentNode.Speaker == DialogueSpeaker.Npc)
                    {
                        Capture("speech"+id);
                        shown = true;
                    }
                    Assert.That(Time.realtimeSinceStartup,Is.LessThan(end),desk.name+" "+session.Phase);
                }
                Assert.That(shown,desk.name+" "+session.LastEndReason);
                if (id < 0) Assert.That(contact,Is.LessThan(.022f),"Finger to key");
                Assert.That(CityHallInquiry.Step,Is.EqualTo(expected),desk.name+" "+session.LastEndReason);
                yield return null;
            }

            yield return null;
            Physics.SyncTransforms();
            for (int i=1;i<=5;i++)
            {
                Walk(0,10.82f);
                var level = floorPlan[i];
                Assert.That(hero.position.y,Is.EqualTo(level.y).Within(.12f),"landing "+i);
                yield return null;
                yield return null;
                if (i==1 && detours) yield return CrossLanding();
                Walk(2.24f,10.82f);
                if (i==1 && detours)
                {
                    CityHallInquiry.Heard(6,-1);
                    Assert.That(CityHallInquiry.Step,Is.EqualTo(-1),"A desk cannot start the inquiry");
                    CityHallInquiry.Heard(CityHallInquiry.Information,-1);
                }
                else if (i==1)
                {
                    Walk(2.24f,8.69f);
                    Walk(4.2f,8.69f);
                    Vector3 eye = new(3.78f,level.y+1.65f,7.34f);
                    follow.SetFixedPose(eye,Quaternion.LookRotation(new Vector3(5.0f,level.y+1.43f,10.37f)-eye),61);
                    yield return null;
                    Capture("reception");
                    Walk(4.2f,9.436f);
                    yield return Talk(-1,0);
                    Walk(4.2f,8.69f);
                    Walk(2.24f,8.69f);
                    Walk(2.24f,10.82f);
                }
                if (detours && i is 2 or 3)
                {
                    int other = i==2 ? 8 : 14;
                    var wrongOffice = Path(level,desks[other].Mark);
                    foreach (var point in wrongOffice) Walk(point.x,point.y);
                    yield return Talk(other,i-1);
                    for (int k=wrongOffice.Count-1;k>=0;k--) Walk(wrongOffice[k].x,wrongOffice[k].y);
                }
                int id = new[]{6,13,20,23,29}[i-1];
                var path = Path(level, desks[id].Mark);
                for (int k=0;k<path.Count;k++)
                {
                    var p = path[k];
                    Walk(p.x,p.y);
                    if (k == path.Count/2 && !string.IsNullOrEmpty(folder))
                    {
                        follow.ClearFixedPose();
                        var direction = path[Mathf.Min(path.Count-1,k+9)]-p;
                        float yaw = Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg;
                        follow.RotateYaw(Mathf.DeltaAngle(follow.WalkingYaw,yaw));
                        for (int frame=0;frame<16;frame++) yield return null;
                        Capture("route"+i);
                    }
                }
                if (detours && i != 4)
                {
                    // Seed only the referrals outside the two misleading offices and
                    // the receiving archivist. The full test hears the entire journey.
                    CityHallInquiry.Heard(id,i-1);
                    Assert.That(CityHallInquiry.Step,Is.EqualTo(i));
                }
                else yield return Talk(id,i);
                for (int k=path.Count-1;k>=0;k--) Walk(path[k].x,path[k].y);
                Walk(2.24f,10.82f);
                if (i==5) break;
                Walk(2.24f,1.51f);
                Walk(0,1.51f);
            }
            if (detours)
            {
                CityHallInquiry.Heard(CityHallInquiry.Information,5);
                Assert.That(CityHallInquiry.Step,Is.EqualTo(5),"Only Collection may close the inquiry");
                GameSessionState.BeginNewGame();
                yield break;
            }
            for (int i=5;i>0;i--)
            {
                if (i==1)
                {
                    Walk(2.24f,8.69f);
                    Walk(4.2f,8.69f);
                    Walk(4.2f,9.436f);
                    yield return Talk(-1,5);
                    Walk(5.8f,9.436f);
                    yield return Talk(-2,6);
                    Walk(5.8f,8.69f);
                    Walk(2.24f,8.69f);
                    Walk(2.24f,10.82f);
                }
                Walk(0,10.82f);
                Walk(0,1.51f);
                yield return null;
                Assert.That(hero.position.y,Is.EqualTo(floorPlan[i-1].y).Within(.12f));
                if (i==1) break;
                Walk(2.24f,1.51f);
                Walk(2.24f,10.82f);
                yield return null;
            }
            Assert.That(GameSessionState.GetQuestStatus(QuestId.MedicalInsurance),Is.EqualTo(QuestStatus.Completed));
            Assert.That(GameSessionState.Quests.Count(x=>x.Id==QuestId.MedicalInsurance),Is.EqualTo(1));
            Walk(.19f,.85f);
            follow.SetFixedPose(hero.position+new Vector3(0,1.54f,.25f),Quaternion.LookRotation(new(0,-.44f,-1)),65);
            yield return null;
            yield return null;
            Assert.That(room.Player.Interactor.ActiveInteractable,Is.SameAs(room.Exit));
            room.Exit.Interact(room.Player.Interactor);
            var deadline = Time.realtimeSinceStartup+75;
            while (SceneManager.GetActiveScene().name!=SceneIds.City || SceneTransitionService.IsTransitioning)
            {
                yield return null;
                Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline));
            }
            Assert.That(CityHallInquiry.Step,Is.EqualTo(6));
            GameSessionState.BeginNewGame();
            Assert.That(CityHallInquiry.Step,Is.EqualTo(-1));
        }

        // Search only the horizontal plan. Walk the resulting path with the actual controller.
        private static List<Vector2> Path(CityHallOffices.Level floor,Vector3 mark)
        {
            var start = new Vector2Int(22,108);
            var end = new Vector2Int(Mathf.RoundToInt(mark.x*10),Mathf.RoundToInt(mark.z*10));
            var queue = new Queue<Vector2Int>();
            var parent = new Dictionary<Vector2Int,Vector2Int> { [start] = start };
            var blocked = new HashSet<Vector2Int>();
            foreach (var b in floor.solids)
            {
                if (b.y+b.h/2 < .06f || b.y-b.h/2 > 1.9f) continue;
                for (int x=Mathf.CeilToInt(10*(b.x-b.w/2-.36f));x<=10*(b.x+b.w/2+.36f);x++)
                    for (int z=Mathf.CeilToInt(10*(b.z-b.d/2-.36f));z<=10*(b.z+b.d/2+.36f);z++)
                        blocked.Add(new(x,z));
            }
            var dirs = new[]{Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left};
            queue.Enqueue(start);
            while (queue.Count>0 && !parent.ContainsKey(end))
            {
                var p = queue.Dequeue();
                foreach (var dir in dirs)
                {
                    var q = p+dir;
                    if (q.x<16 || q.x>155 || q.y< -58 || q.y>120 || blocked.Contains(q) || parent.ContainsKey(q)) continue;
                    queue.Enqueue(q);
                    parent.Add(q,p);
                }
            }
            Assert.That(parent.ContainsKey(end),"No route to "+mark);
            var path = new List<Vector2>();
            for (var q=end;q!=start;q=parent[q]) path.Add((Vector2)q*.1f);
            path.Add((Vector2)start*.1f);
            path.Reverse();
            return path;
        }
    }
}

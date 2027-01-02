using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class CityHallInquiryPlayModeTests
    {
        [UnityTest]
        public IEnumerator HallFixtures_LetteringAndHandContacts()
        {
            yield return EnterOffices();
            var room = Object.FindAnyObjectByType<CityHallInteriorRoot>();
            var plan = JsonUtility.FromJson<CityHallOffices.Plan>(Resources.Load<TextAsset>(CityHallOffices.PlanPath).text);
            var camera = room.Camera;
            room.enabled = false; // Drive the same office clock once per sampled frame.
            var folder = System.Environment.GetEnvironmentVariable("BP_HALL_CAPTURE");
            var seen = new HashSet<string>();
            var errors = new List<string>();
            var baked = new Mesh();
            var points = new List<Vector3>();
            var mounts = new List<MeshCollider>();
            var lights = room.GetComponentsInChildren<Light>(true);
            var crew = new HashSet<string>();
            void View(string name, Vector3 eye, Vector3 target, float fov)
            {
                if (string.IsNullOrEmpty(folder) || !seen.Add(name)) return;
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target-eye));
                camera.fieldOfView = fov;
                AreaCaptureFixture.CaptureCurrentCamera(camera, folder, name, 800, 500);
            }
            try
            {
                // Trace the imported finish. Gameplay boxes deliberately omit the
                // thin enamel and paper layers and cannot prove a readable mount.
                foreach (var part in room.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (part.name.Split('_')[0] is not ("Enamel" or "Paper" or "Ivory" or "Cream" or "Strips" or "Boards" or "Green" or "Linoleum")) continue;
                    var surface = part.gameObject.AddComponent<MeshCollider>();
                    surface.sharedMesh = part.sharedMesh;
                    mounts.Add(surface);
                }
                for (int floor = 0; floor < plan.floors.Length; floor++)
                {
                    var level = plan.floors[floor];
                    var root = room.transform.Find(level.name);
                    if (floor + 1 < plan.floors.Length) CheckFlight(floor);
                    var location = root.position + new Vector3(0,.04f,1.58f);
                    room.Player.Motor.Teleport(location);
                    room.Offices.Refresh(location);
                    Physics.SyncTransforms();
                    if (floor == 1) CheckLanding(root.position);
                    var labels = root.Find("Plates").GetComponentsInChildren<TextMeshPro>();
                    Assert.That(labels.Length, Is.EqualTo(level.signs.Length));
                    foreach (var label in labels)
                    {
                        label.ForceMeshUpdate();
                        var face = label.transform;
                        Vector2 size = label.rectTransform.rect.size;
                        if (label.isTextOverflowing || label.textBounds.size.x > size.x + .002f ||
                            label.textBounds.size.y > size.y + .002f || label.textBounds.size.x <= 0)
                            errors.Add("Text bounds " + label.text);
                        foreach (float sample in new[] { -.44f, 0f, .44f })
                        {
                            var ray = new Ray(face.position + sample * size.x * face.right - face.forward * .04f, face.forward);
                            float depth = float.PositiveInfinity;
                            foreach (var part in mounts)
                                if (part.gameObject.activeInHierarchy && part.Raycast(ray, out var hit, .08f))
                                    depth = Mathf.Min(depth, hit.distance);
                            if (Mathf.Abs(depth - .043f) > .001f)
                                errors.Add($"{floor} {label.text} at {sample} depth {depth:F4}");
                        }
                        if (label.text.StartsWith("ВЫХОД") && floor == 4)
                            View("exit", face.position - face.forward*1.52f + face.right*.65f, face.position, 47);
                        if (label.text is "301" or "204а" or "А – Г" or "1   СПРАВКИ" or "505" or "СРОКИ")
                            View(label.text, face.position - face.forward * Mathf.Max(.55f,size.x) - face.up*.16f, face.position, 49);
                    }
                    var workers = room.Offices.Workers(floor);
                    var skins = workers.ToDictionary(w => w, w => w.Actor.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                        .Where(r => r.name.StartsWith("GEO_Hand") || r.name == "GEO_Ear.R").ToArray());
                    foreach (var worker in workers) Assert.That(crew.Add(worker.Root.name));
                    float[] phases = { .12f, .81f, .875f, .97f };
                    for (int step = 0; step < phases.Length; step++)
                    {
                        foreach (var worker in workers)
                        {
                            worker.Talking = step == 3 && worker.Task != CityHallWorker.Job.Waiting;
                            worker.Sample(.86f + 1.75f*step, phases[step]);
                        }
                        // Skinned geometry uploads once per frame even if several cameras render.
                        yield return null;
                        foreach (var worker in workers)
                        {
                            int id = int.Parse(worker.Root.name.Substring(DefaultNpcPopulation.HallPrefix.Length));
                            string kind = worker.Task + (DefaultNpcPopulation.HallWoman(id) ? "-F" : "-M");
                            var grip = worker.Prop;
                            var centre = grip.position;
                            if (worker.Task == CityHallWorker.Job.Writing) centre += grip.up*.067f;
                            Vector3 angle = worker.Task == CityHallWorker.Job.Calling ? new(-.54f,.08f,-.36f) :
                                worker.Task == CityHallWorker.Job.Waiting ? new(.24f,.28f,-.68f) : new(-.26f,.38f,-.48f);
                            if (step == 0 || step == 2)
                            {
                                View(kind+step, centre+angle, centre, 35);
                                if (worker.Task == CityHallWorker.Job.Writing)
                                    View(kind+"side"+step, centre+new Vector3(.25f,.13f,-.21f), centre, 38);
                            }
                            if (worker.Task == CityHallWorker.Job.Calling && step is 0 or 3)
                            {
                                var chest = worker.Root.position + new Vector3(-.1f, 1.05f, -.15f);
                                View(kind+"front"+step, chest+new Vector3(-.06f,.22f,-1.36f), chest, 40);
                                View(kind+"profile"+step, chest+new Vector3(-1.08f,.13f,-.48f), chest, 46);
                            }
                            CheckHands(worker, skins[worker], step, kind);
                            worker.Talking = false;
                        }
                    }
                    if (floor != 1) continue;
                    var clerk = room.GetComponentsInChildren<CityHallClerk>(true).Single();
                    var hand = clerk.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == "Skin");
                    foreach (float window in new[] { 4.2f, 5.8f })
                    {
                        clerk.Serve(window);
                        float deadline = Time.realtimeSinceStartup + 8;
                        int send = hand.sharedMesh.GetBlendShapeIndex("Transmit");
                        while (!clerk.AtWindow || hand.GetBlendShapeWeight(send) < 99.99f)
                        {
                            Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline));
                            yield return null;
                        }
                        Vector3 key = root.position + new Vector3(window+.216f, 1.10f, 10.61f);
                        hand.BakeMesh(baked);
                        baked.GetVertices(points);
                        float gap = float.PositiveInfinity;
                        foreach (Vector3 v in points) gap = Mathf.Min(gap, Vector3.Distance(hand.transform.TransformPoint(v),key));
                        if (gap > .012f) errors.Add($"Button {window} gap {gap}");
                        View("intercom" + window, key + new Vector3(.41f,.17f,.15f), key, 48);
                        clerk.HangUp();
                    }
                }
                Assert.That(crew.Count, Is.EqualTo(41));
                Assert.That(errors, Is.Empty, string.Join("\n", errors.Take(18)));
            }
            finally
            {
                room.enabled = true;
                foreach (var mount in mounts) if (mount) Object.Destroy(mount);
                Object.Destroy(baked);
                GameSessionState.BeginNewGame();
            }

            void CheckLanding(Vector3 origin)
            {
                foreach (float x in new[] { -.84f, 0, .84f })
                foreach (float z in new[] { .82f, 1.65f, 2.28f })
                {
                    var ray = new Ray(origin + new Vector3(x, .1f, z), Vector3.down);
                    // A single nearest raycast can miss a second coplanar finish.
                    var faces = mounts.Where(m => m.gameObject.activeInHierarchy &&
                        m.Raycast(ray, out var hit, .12f) && Mathf.Abs(hit.distance - .1f) < .002f).ToArray();
                    if (faces.Length != 1 || !faces[0].name.StartsWith("Linoleum"))
                        errors.Add($"Landing ({x}, {z}) surfaces: {string.Join(", ", faces.Select(m => m.name))}");
                }
                View("landing", origin + new Vector3(2.2f,1.63f,1.8f), origin + new Vector3(0, .26f, 1.49f), 55);
            }

            void CheckFlight(int floor)
            {
                var bottom = plan.floors[floor];
                var top = plan.floors[floor + 1];
                Light At(CityHallOffices.Level level, bool upper)
                {
                    var fixture = level.lights.Single(m => m.x == 0 && (m.z > 9.4f) == upper);
                    var position = fixture.Position + Vector3.up * level.y;
                    return lights.Single(l => (l.transform.position - position).sqrMagnitude < .0001f);
                }
                var foot = At(bottom, false);
                var landing = At(top, true);
                var start = new Vector3(0, bottom.y, 2.5f);
                var end = new Vector3(0, top.y, 9.4f);
                var middle = Vector3.Lerp(start, end, .5f);
                Assert.That(Vector3.Distance(landing.transform.position, middle), Is.LessThan(landing.range));
                room.Offices.Refresh(start);
                Physics.SyncTransforms();
                // From the first step the next landing already needs a ceiling.
                var up = new Ray(end + new Vector3(.55f, 1, 1.9f), Vector3.up);
                Assert.That(mounts.Any(m => m.gameObject.activeInHierarchy && m.Raycast(up, out var hit, 2f) &&
                    Mathf.Abs(hit.point.y - landing.transform.position.y - .17f) < .002f),
                    $"Missing ceiling over landing {floor + 1}");
                foreach (float t in new[] { 0f, .275f, .49f, .51f, .97f, 1f, .51f, .49f, 0f })
                {
                    var step = Vector3.Lerp(start, end, t);
                    room.Offices.Refresh(step);
                    if (!foot.isActiveAndEnabled || !landing.isActiveAndEnabled || foot.intensity <= 0 || landing.intensity <= 0)
                        errors.Add($"Unlit stair {floor} at {t}");
                    if (t == .275f || t == .51f)
                        View($"flight{floor}-{t}", step + new Vector3(.30f,1.59f,-.36f), end + Vector3.up*.95f, 57);
                }
            }

            void CheckHands(CityHallWorker worker, SkinnedMeshRenderer[] skin, int step, string kind)
            {
                var task = worker.Task;
                var prop = worker.Prop;
                float desk = worker.Root.position.y + .796f;
                float left = 1, right = 1, thumb = 1, index = 1, middle = 1, rest = 1, writing = 1, ear = 1;
                Vector3 thumbPad = default, indexPad = default, support = default;
                foreach (var part in skin)
                {
                    bool other = part.name.EndsWith(".L");
                    part.BakeMesh(baked, true);
                    baked.GetVertices(points);
                    foreach (var vertex in points)
                    {
                        var world = part.transform.TransformPoint(vertex);
                        var p = prop.InverseTransformPoint(world);
                        if (part.name == "GEO_Ear.R")
                        {
                            ear = Mathf.Min(ear, Vector3.Distance(p,new(.0535f,.085f,0)));
                            continue;
                        }
                        if (other && task != CityHallWorker.Job.Waiting)
                        {
                            rest = Mathf.Min(rest,world.y - desk);
                            continue;
                        }
                        float gap;
                        if (task == CityHallWorker.Job.Waiting)
                            gap = Mathf.Max(Mathf.Abs(p.x)-.1175f, Mathf.Max(Mathf.Abs(p.z)-.0125f, Mathf.Abs(p.y)-.157f));
                        else
                        {
                            bool pen = task == CityHallWorker.Job.Writing;
                            if (pen) writing = Mathf.Min(writing, world.y - desk);
                            if (pen ? p.y < .014f || p.y > .155f : Mathf.Abs(p.y) > .05f) continue;
                            gap = Mathf.Sqrt(p.x*p.x + p.z*p.z) - (pen ? .0075f : .022f);
                        }
                        if (other) left = Mathf.Min(left, gap);
                        else
                        {
                            right = Mathf.Min(right, gap);
                            if (part.name == "GEO_HandThumb.R" && gap < thumb) { thumb = gap; thumbPad = p; }
                            if (part.name == "GEO_HandFinger0.R" && gap < index) { index = gap; indexPad = p; }
                            if (part.name == "GEO_HandFinger1.R" && gap < middle) { middle = gap; support = p; }
                        }
                    }
                }
                float baseGap = prop.position.y - desk - (task == CityHallWorker.Job.Stamping ? .0555f : 0);
                bool valid = right is > -.006f and < .008f &&
                    (task == CityHallWorker.Job.Waiting ? left is > -.006f and < .008f : rest is > -.006f and < .008f);
                if (task == CityHallWorker.Job.Writing)
                {
                    // All three pads must pinch the same short section of the pen.
                    // Touching opposite ends of the barrel still looks unheld.
                    Vector2 Radial(Vector3 pad) => new Vector2(pad.x, pad.z).normalized;
                    float opposed = Vector2.Dot(Radial(thumbPad), Radial(indexPad));
                    float pinch = (thumbPad.y + indexPad.y) * .5f;
                    if (thumb > .002f || index > .002f || middle > .003f || writing < -.004f ||
                        opposed > -.35f || pinch is < .028f or > .065f ||
                        Mathf.Abs(thumbPad.y - indexPad.y) > .015f || Mathf.Abs(support.y - pinch) > .02f)
                        errors.Add($"{worker.Root.name} {kind} {step} pen (mm) thumb {thumbPad*1000:F1} index {indexPad*1000:F1} middle {support*1000:F1} sheet {writing*1000:F1} opposed {opposed:F2}");
                }
                if (task == CityHallWorker.Job.Calling)
                {
                    valid &= ear < .008f;
                    Vector3 Joint(string name) => CityPedestrianHandProps.FindSocket(worker.Actor.ModelRoot, name).position;
                    var shoulder = Joint("upper_arm.R");
                    var elbow = Joint("forearm.R");
                    var wrist = Joint("hand.R");
                    var hand = worker.Actor.GetComponent<NpcHandPose>();
                    var distal = Vector3.ProjectOnPlane(hand.CylinderCentre(false) - wrist, hand.PalmNormal(false));
                    float fold = Vector3.Angle(shoulder - elbow, wrist - elbow);
                    float bend = Vector3.Angle(wrist - elbow, distal);
                    if (elbow.y > shoulder.y - .15f || elbow.x > shoulder.x || fold < 30 || bend > 50)
                        errors.Add($"{worker.Root.name} {kind} {step} elbow {elbow-shoulder:F3}, wrist {wrist-shoulder:F3}, fold {fold:F1}, bend {bend:F1}");
                }
                if (task is CityHallWorker.Job.Writing or CityHallWorker.Job.Stamping)
                    valid &= step is 0 or 3 ? Mathf.Abs(baseGap) < .002f : baseGap > .005f;
                if (!valid) errors.Add($"{worker.Root.name} {kind} {step}: right {right:F3}, left {left:F3}, rest {rest:F3}, thumb {thumb:F3}, index {index:F3}, ear {ear:F3}");
            }
        }
    }
}

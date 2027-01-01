using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace BarPromenade.Tests
{
    public sealed class SleepWorldWearTests
    {
        [Test]
        public void ApartmentPresetsScaleWearAndRestoreOriginalFinish()
        {
            var root = new GameObject("Sleep wear");
            try
            {
                var room = HomeInteriorWorldBuilder.Build(root.transform, HomeInteriorLayoutPlanner.Generate());
                var dressing = room.GetComponent<HomeApartmentDressing>();
                var wall = room.GetComponentsInChildren<Renderer>().First(r => r.name == "Home Back Wall");
                var block = new MaterialPropertyBlock();
                float Wear()
                {
                    wall.GetPropertyBlock(block);
                    return block.GetVector("_SurfaceDamageMode").x;
                }
                dressing.ApplyDay(1);
                var original = wall.sharedMaterial;
                float previous = Wear();
                Assert.That(previous, Is.Zero);
                for (int level = 2; level <= 7; level++)
                {
                    dressing.ApplyDay(level);
                    float current = Wear();
                    Assert.That(current, Is.GreaterThan(previous));
                    Assert.That(dressing.AppliedDayNumber, Is.EqualTo(level));
                    previous = current;
                }
                Assert.That(previous, Is.EqualTo(1f));
                var chart = block.GetVector("_SurfaceDamageRect");
                dressing.ApplyDay(1);
                Assert.That(Wear(), Is.Zero);
                Assert.That(wall.sharedMaterial, Is.SameAs(original));
                dressing.ApplyDay(4);
                Assert.That(Wear(), Is.InRange(.4f, .5f));
                dressing.ApplyDay(7);
                Assert.That(Wear(), Is.EqualTo(1f));
                Assert.That(block.GetVector("_SurfaceDamageRect"), Is.EqualTo(chart));
                dressing.ApplyDay(1);
                Assert.That(Wear(), Is.Zero);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void AllPuzzleStagesHaveWeatheredFramesAndKeepPuzzleSignalsSeparate()
        {
            var model = Object.Instantiate(Resources.Load<GameObject>("Stairwell/Labyrinth/Labyrinth3D"));
            try
            {
                var wear = new NightmareWear();
                var data = JsonUtility.FromJson<StairwellLabyrinthManifest>(
                    Resources.Load<TextAsset>("Stairwell/Labyrinth/Labyrinth3D").text);
                var renderers = model.GetComponentsInChildren<MeshRenderer>(true).ToDictionary(r => r.name);
                var stages = new System.Collections.Generic.HashSet<int>();
                var block = new MaterialPropertyBlock();
                foreach (var part in data.parts)
                {
                    var renderer = renderers[part.name];
                    bool bound = wear.DressLabyrinth(renderer, part.role, part.stage);
                    if (part.role is "Weave" or "Thread" or "Cloth" or "Lens" or "Abyss")
                        Assert.That(bound, Is.False, part.name);
                    if (!bound) continue;
                    if (part.name.Contains("__PuzzleFrame__")) stages.Add(part.stage);
                    renderer.GetPropertyBlock(block);
                    Assert.That(block.GetTexture("_SceneMaterialResponse"), Is.Not.Null, part.name);
                }
                Assert.That(stages, Is.EquivalentTo(new[] { 1, 2, 3 }));
            }
            finally { Object.DestroyImmediate(model); }
        }
    }
}

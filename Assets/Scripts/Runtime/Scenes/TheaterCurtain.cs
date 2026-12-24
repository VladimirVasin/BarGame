using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    // A coarse spring lattice carries the fine pleats. The shader samples the
    // displacements in the original cloth coordinates, including the lettering.
    internal sealed class TheaterCurtain
    {
        private const int Columns = 11, Rows = 13, Count = Columns * Rows;
        private const float Step = 1f / 120f;
        private static readonly int ClothId = Shader.PropertyToID("_Cloth");
        private readonly Vector4[] offsets = new Vector4[Count];
        private readonly Vector3[] velocity = new Vector3[Count];
        private readonly MaterialPropertyBlock block = new();
        private readonly Renderer fabric;
        private readonly float side, travel;
        private int ticks;

        internal TheaterCurtain(Transform parent, Camera camera, Material velvet, float side)
        {
            this.side = side;
            travel = Mathf.Max(1.85f, camera.aspect * .84f);
            var model = Object.Instantiate(Resources.Load<GameObject>("City/Theater/TheaterCurtain"), parent);
            model.transform.localPosition = new Vector3(0, .85f, 13.22f + side * .006f);
            fabric = model.GetComponentInChildren<MeshRenderer>();
            fabric.sharedMaterial = velvet;
            fabric.shadowCastingMode = ShadowCastingMode.Off;
            fabric.receiveShadows = false;
            fabric.enabled = false;
            block.SetFloat("_Side", side);
            for (int i = 0; i < Count; i++) offsets[i].x = travel;
        }

        internal float Progress { get; private set; }
        internal float HemLag => offsets[Count-Columns].x - offsets[0].x;

        internal void Draw(float elapsed)
        {
            if (elapsed <= 0 || ticks >= 8 / Step) return;
            fabric.enabled = true;
            int end = Mathf.FloorToInt(Mathf.Min(8, elapsed) / Step);
            float previous = Progress;
            while (ticks < end) Simulate(++ticks * Step);
            if ((int)(previous * 12f) != (int)(Progress * 12f))
            {
                var point = fabric.transform.parent.TransformPoint(new Vector3(side * offsets[0].x, 2.45f, 13.05f));
                LocalAir.Scatter(point, new Vector3(-side * .25f, -.22f, 0f), LocalAir.Lint, 5, .029f, .26f, 1.45f, .43f);
            }
            block.SetVectorArray(ClothId, offsets);
            fabric.SetPropertyBlock(block);
        }

        private void Simulate(float time)
        {
            // Pinned runners stop first. Only the top edge follows the motor.
            Progress = TheaterEnding.Ease(0, 4.3f + side * .08f, time);
            float runner = Mathf.Lerp(travel, -.009f, Progress);
            for (int i = 0; i < Columns; i++) offsets[i].x = runner;
            for (int i = Columns; i < Count; i++)
            {
                int column = i % Columns;
                Vector3 p = offsets[i];
                Vector3 along = offsets[i-Columns] - offsets[i];
                if (i + Columns < Count) along += (Vector3)(offsets[i+Columns] - offsets[i]);
                Vector3 across = Vector3.zero;
                if (column > 0) across += (Vector3)(offsets[i-1] - offsets[i]);
                if (column + 1 < Columns) across += (Vector3)(offsets[i+1] - offsets[i]);

                // Linearised stretch and shear around the pleated rest shape.
                // The doubled leading hem carries more mass and catches more air.
                float mass = column == 0 ? 1.4f : 1;
                Vector3 force = along * 1420 + across * 580;
                force.y += along.y * 1650;
                force.z += velocity[i].x * (column == 0 ? 2.4f : .6f) - p.z * 20;
                velocity[i] += Step * (force / mass + Physics.gravity - 4.3f * velocity[i]);
            }
            for (int i = Columns; i < Count; i++)
            {
                Vector3 next = (Vector3)offsets[i] + velocity[i] * Step;
                if (next.x < -.014f)
                {
                    next.x = -.014f;
                    velocity[i].x *= -.16f;
                }
                // Stage boards limit the drop of the hem.
                if (i >= Count - Columns && next.y < -.047f)
                {
                    next.y = -.047f;
                    velocity[i].y = 0;
                }
                offsets[i] = next;
            }
        }
    }
}

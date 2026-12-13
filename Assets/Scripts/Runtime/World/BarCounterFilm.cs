using UnityEngine;

namespace BarPromenade
{
    // Only a glass seated on the real polished slab can deposit a ring.
    // Keep the wetness on that renderer so another loaded room cannot inherit it.
    internal sealed class BarCounterFilm : MonoBehaviour
    {
        private static readonly int Rings = Shader.PropertyToID("_CounterRings");
        private static readonly int Finish = Shader.PropertyToID("_FacadeFinish");
        private readonly Vector4[] marks = new Vector4[4];
        private MaterialPropertyBlock block;
        private Renderer slab;
        private float elapsed;
        private int next;
        private bool dirty;
        internal float Height => slab.bounds.max.y;
        internal int Count { get; private set; }

        private void Awake()
        {
            slab = GetComponent<Renderer>();
            block = new MaterialPropertyBlock();
        }

        internal bool Deposit(Vector3 basePoint, float radius)
        {
            if (!slab || !isActiveAndEnabled) return false;
            Bounds b = slab.bounds;
            if (Mathf.Abs(b.max.y - basePoint.y) > .021f || basePoint.x < b.min.x || basePoint.x > b.max.x ||
                basePoint.z < b.min.z || basePoint.z > b.max.z) return false;
            int slot = -1;
            for (int i = 0; i < marks.Length; ++i)
            {
                Vector4 m = marks[i];
                if (m.w <= 0) continue;
                if (Mathf.Abs(m.x - basePoint.x) < .018f && Mathf.Abs(m.y - basePoint.z) < .018f)
                { slot = i; break; }
            }
            if (slot < 0) { slot = next; next = (next + 1) % marks.Length; }
            marks[slot] = new Vector4(basePoint.x, basePoint.z, Mathf.Clamp(radius, .018f, .049f), 1);
            Publish();
            return true;
        }

        internal void Wipe(Bounds cloth)
        {
            if (Count == 0 || !slab || Mathf.Abs(cloth.min.y - slab.bounds.max.y) > .012f) return;
            for (int i = 0; i < marks.Length; ++i)
            {
                Vector4 m = marks[i];
                if (m.w <= 0 || cloth.SqrDistance(new Vector3(m.x, cloth.min.y, m.y)) > m.z * m.z) continue;
                marks[i] = default;
                dirty = true;
            }
            if (dirty) Publish();
        }

        private void Update()
        {
            if (Count == 0) return;
            elapsed += Time.deltaTime;
            if (elapsed < .15f) return;
            for (int i = 0; i < marks.Length; i++)
                marks[i].w = Mathf.Max(0, marks[i].w - elapsed / 64f);
            elapsed = 0;
            Publish();
        }

        private void Publish()
        {
            dirty = false;
            Count = 0;
            for (int i = 0; i < marks.Length; ++i) if (marks[i].w > 0) Count++;
            slab.GetPropertyBlock(block);
            block.SetVector(Finish, new Vector4(0, 0, 0, Count > 0 ? 10 : 0));
            block.SetVectorArray(Rings, marks);
            slab.SetPropertyBlock(block);
        }

        private void OnDisable()
        {
            System.Array.Clear(marks, 0, marks.Length);
            elapsed = 0;
            if (slab) Publish();
        }
    }
}

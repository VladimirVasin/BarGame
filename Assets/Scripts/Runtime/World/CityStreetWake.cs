using UnityEngine;

namespace BarPromenade
{
    // Only the four visible spray pairs can move roadside litter or startle a walker.
    // The observers run before the rain draw and read the previous completed frame.
    internal static class CityStreetWake
    {
        private struct Axle
        {
            internal Vector3 Centre, Side;
            internal float HalfWidth, Speed;
            internal bool Left, Right;
        }

        private static readonly Axle[] Axles = new Axle[4];
        private static int frame, count;
        private static CityRainContactField source;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { source = null; count = 0; }

        internal static void Begin(CityRainContactField field)
        {
            source = field;
            frame = Time.frameCount;
            count = 0;
        }

        internal static void End(CityRainContactField field)
        {
            if (source == field) Reset();
        }

        internal static void Record(Vector3 left, Vector3 right, float speed, bool wetLeft, bool wetRight)
        {
            if (count == Axles.Length || speed < 2f) return;
            Axles[count++] = new Axle
            {
                Centre = (left + right) * .5f, Side = (right - left).normalized,
                HalfWidth = (right - left).magnitude * .5f, Speed = Mathf.InverseLerp(2f, 7f, speed),
                Left = wetLeft, Right = wetRight
            };
        }

        internal static bool Near(Vector3 point)
        {
            if (Time.frameCount - frame > 1) return false;
            for (int i = 0; i < count; i++)
                if ((Axles[i].Centre - point).sqrMagnitude < 144f) return true;
            return false;
        }

        internal static bool Sample(Vector3 point, out Vector3 push) => Sample(point, out push, false);

        internal static bool Sample(Vector3 point, out Vector3 push, bool looseLeaf)
        {
            push = default;
            if (Time.frameCount - frame > 1 || count == 0 || !source || !source.isActiveAndEnabled) return false;
            for (int i = 0; i < count; i++)
            {
                ref Axle axle = ref Axles[i];
                Vector3 delta = point - axle.Centre;
                if (delta.sqrMagnitude > 30f || Mathf.Abs(delta.y) > 1.7f) continue;
                float side = Vector3.Dot(delta, axle.Side);
                bool splash = side > 0f ? axle.Right : axle.Left;
                float lateral = Mathf.Abs(side) - axle.HalfWidth;
                if (lateral < -.15f || lateral > (splash ? 2.4f : 1.55f)) continue;
                Vector3 forward = Vector3.Cross(axle.Side, Vector3.up);
                float along = Vector3.Dot(delta, forward);
                if (along > .35f || along < -2.7f) continue;
                float strength = axle.Speed * (splash ? 1f : .48f) * (1f - .24f * lateral);
                if (strength < (looseLeaf ? .16f : .24f)) continue;
                push = strength * (Mathf.Sign(side) * axle.Side + forward * .36f);
                return true;
            }
            return false;
        }
    }
}

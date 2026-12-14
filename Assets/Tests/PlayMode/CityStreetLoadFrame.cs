using System;
using System.Linq;
using UnityEngine;

namespace BarPromenade.Tests.PlayMode
{
    // Match CityAmbientPedestrians. A UnityTest coroutine resumes before the
    // walker pass, when Unity can still display the idle clip from Update.
    [DefaultExecutionOrder(320)]
    public sealed class CityStreetLoadFrame : MonoBehaviour
    {
        internal CityPedestrianPresentation Walker;
        private void LateUpdate() => Walker.Advance(Time.deltaTime, false);

        internal float MeasureGrip()
        {
            if (Walker.StreetCargo is not (CityWalkerLoad.Board or CityWalkerLoad.Umbrella)) return 0f;
            var fingers = Walker.GetComponentInChildren<NpcHandPose>(true);
            var right = fingers.Hands.First(h => !h.IsLeft);
            var frame = fingers.GetAnatomicalFrame(false);
            var skin = right.Renderers.First(part => part.name.StartsWith("GEO_HandPalm.", StringComparison.Ordinal)
                || part.name.StartsWith("GEO_Hand.", StringComparison.Ordinal));
            var vertices = new Mesh();
            try
            {
                skin.BakeMesh(vertices, true);
                Vector3 centre = Vector3.zero;
                foreach (Vector3 point in vertices.vertices) centre += skin.transform.TransformPoint(point);
                centre /= vertices.vertexCount;
                var load = Walker.transform.Find(Walker.StreetCargo.ToString());
                var target = Walker.StreetCargo == CityWalkerLoad.Board
                    ? load.TransformPoint(new Vector3(.021f, -.023f, .09f))
                    : load.position + right.Hand.rotation * (frame.PalmCentreInHand - frame.CylinderCentreInHand);
                float error = Vector3.Distance(centre, target);
                Debug.Log($"Street proof {Walker.StreetCargo} palm={centre:F3} target={target:F3} error={error:F4}m");
                return error;
            }
            finally { Destroy(vertices); }
        }
    }
}

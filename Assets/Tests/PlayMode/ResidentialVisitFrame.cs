using UnityEngine;

namespace BarPromenade.Tests.PlayMode
{
    // Sample at the same point of the frame as CityStreetErrands. The render
    // must see both the sampled skeleton and the matching prop transforms.
    [DefaultExecutionOrder(342)]
    public sealed class ResidentialVisitFrame : MonoBehaviour
    {
        internal CityStreetVisit Visit;
        internal Pose Place;
        internal float Seconds;
        private void LateUpdate() => Visit?.Sample(Place,Seconds,Seconds);
    }
}

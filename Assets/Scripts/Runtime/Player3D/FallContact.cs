using UnityEngine;

namespace BarPromenade
{
    // Wired once to the hero only. Use the impact at the actual floor, not the
    // orientation in which the body happened to come to rest afterwards.
    internal sealed class FallContact : MonoBehaviour
    {
        internal Player3DRagdollController Owner;
        internal Player3DAnatomicalPart Part;

        private void OnCollisionEnter(Collision hit)
        {
            if (!Owner || !Owner.IsSimulating || hit.contactCount == 0 ||
                hit.transform.IsChildOf(Owner.transform)) return;
            ContactPoint contact = hit.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(contact.normal, hit.relativeVelocity));
            if (speed > 1.1f) Owner.RecordLanding(Part, speed);
        }
    }
}

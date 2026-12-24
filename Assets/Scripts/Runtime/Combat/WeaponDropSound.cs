using UnityEngine;

namespace BarPromenade
{
    internal sealed class WeaponDropSound : MonoBehaviour
    {
        private Rigidbody released;
        internal void Arm(Rigidbody body) => released = body;

        private void OnCollisionEnter(Collision hit)
        {
            if (!released || released.isKinematic || hit.contactCount == 0 ||
                hit.relativeVelocity.sqrMagnitude < .25f || hit.collider.GetComponentInParent<CombatActor>()) return;
            released = null;
            RetroAudio.PlayAt(RetroSfxId.WeaponDrop, hit.GetContact(0).point,
                Mathf.Clamp(hit.relativeVelocity.magnitude * .26f, .35f, 1f));
        }
    }
}

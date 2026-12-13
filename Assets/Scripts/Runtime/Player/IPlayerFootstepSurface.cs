using UnityEngine;

namespace BarPromenade
{
    /// <summary>
    /// Something the hero can walk on that has its own opinion about a step.
    ///
    /// The motor forwards the moving rig's planted step, with a distance
    /// fallback for presentations without a shared cycle. The receiver owns
    /// the whole step, sound and effect together, so a surface and the
    /// default can never both fire and double the sound.
    /// </summary>
    public interface IPlayerFootstepSurface
    {
        /// <summary>
        /// Plays this step if the surface claims it. Returns `false` to let
        /// the motor fall back to the ordinary footstep.
        /// </summary>
        bool TryPlayFootstep(Vector3 position, float runBlend);
    }
}

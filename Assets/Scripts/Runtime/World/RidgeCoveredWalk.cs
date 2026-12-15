using System.Collections.Generic;
using UnityEngine;

namespace BarPromenade
{
    // At most four loaded stair covers. Never keep the passive balcony copy in this list.
    internal sealed class RidgeCoveredWalk : MonoBehaviour
    {
        private static readonly List<RidgeCoveredWalk> Active = new(4);
        private BoxCollider cover;
        private bool enclosed;

        internal void Bind(BoxCollider volume, bool house)
        {
            cover = volume;
            enclosed = house;
        }

        private void OnEnable() => Active.Add(this);
        private void OnDisable() => Active.Remove(this);

        internal static bool Near(Vector3 foot, float range)
        {
            foreach (var walk in Active)
                if (walk.cover && walk.cover.bounds.SqrDistance(foot) < range * range) return true;
            return false;
        }

        internal static bool Contains(Vector3 foot, bool indoorsOnly = false)
        {
            foreach (var walk in Active)
                if ((!indoorsOnly || walk.enclosed) && walk.cover && walk.cover.bounds.Contains(foot)) return true;
            return false;
        }
    }
}

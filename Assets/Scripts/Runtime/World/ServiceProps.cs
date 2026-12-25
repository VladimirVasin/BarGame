using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // Bottom-centred, metre-scale scenery. Existing benches and rails own collision.
    internal static class ServiceProps
    {
        internal static void Place(Transform parent, string key, Vector3 foot, float yaw)
        {
            var template = Resources.Load<GameObject>("ServiceProps/" + key);
            var finish = Resources.Load<Material>("ServiceProps/Patina");
            if (!template || !finish) throw new InvalidOperationException("Missing service prop " + key);
            var model = Object.Instantiate(template, parent, false);
            model.name = "Service " + key;
            var facing = Quaternion.Euler(0f, yaw, 0f);
            model.transform.SetLocalPositionAndRotation(foot, facing * template.transform.localRotation);
            model.GetComponent<MeshRenderer>().sharedMaterial = finish;
        }
    }
}

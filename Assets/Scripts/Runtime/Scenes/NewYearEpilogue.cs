using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using static BarPromenade.NewYearEpilogueTiming;
using static BarPromenade.NewYearCut;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    // The apartment is outside the recording. The same lens starts flush with
    // the raster, backs past the chair, then cuts to the other side of the room.
    internal sealed class NewYearEpilogue : System.IDisposable
    {
        private readonly Camera lens;
        private readonly UniversalAdditionalCameraData data;
        private readonly NewYearStudio studio;
        private readonly NewYearTape tape;
        private readonly Transform room;
        private readonly List<GameObject> stored = new();
        private Transform receiver;
        private Light spill;
        private int roomMask;
        private NewYearApartment apartment;
        private NewYearRoomAudio ambience;
        private bool playing, fog, post;
        private int mask;
        private Color ambient, background;
        private float farPlane;
        internal NewYearViewer Viewer { get; private set; }

        internal NewYearEpilogue(Camera camera, NewYearStudio studio, NewYearTape tape)
        {
            lens = camera;
            data = lens.GetUniversalAdditionalCameraData();
            this.studio = studio;
            this.tape = tape;
            room = new GameObject("Epilogue").transform;
            room.SetParent(camera.transform.parent, false);
        }

        internal IEnumerator Prepare(NewYearArt art, AudioSource sound)
        {
            // Prepare under the loading black. The rig and bottle bind while
            // active. All geometry and lights sleep for the duration of the tape.
            apartment = new NewYearApartment(room);
            receiver = art.Place("Receiver",room,new Vector3(0,1.02f,2.72f));
            yield return null;
            Viewer = new NewYearViewer(room);
            spill = Lamp("CRT", new Vector3(0,1.02f,2.60f), new Color(.51f,.67f,1f), 8f, 5.8f);
            spill.type = LightType.Spot;
            spill.transform.LookAt(new Vector3(0,.93f,-.4f));
            spill.spotAngle = 105;
            spill.innerSpotAngle = 63;
            spill.shadows = LightShadows.Soft;
            spill.shadowBias = .018f;
            spill.shadowNormalBias = .09f;
            Lamp("Window", new Vector3(-1.95f,1.55f,.05f), new Color(.63f,.76f,.72f), 2.45f, 4.7f);
            Lamp("Phosphor bounce", new Vector3(.15f,1.02f,2.37f), new Color(.45f,.61f,1f), .36f, 1.55f);
            // A separate camera mask also excludes resident meshes from the
            // previous shot before the GPU has consumed their removal.
            int roomLayer = LayerMask.NameToLayer("TransparentFX");
            foreach (var part in room.GetComponentsInChildren<Renderer>(true))
                part.gameObject.layer = roomLayer;
            roomMask = (1 << roomLayer) | (1 << LayerMask.NameToLayer("UI"));
            room.gameObject.SetActive(false);
            stored.Capacity = room.parent.childCount;
            yield return null;
            ambience = new NewYearRoomAudio(sound);
        }

        private Light Lamp(string name, Vector3 at, Color tint, float power, float range)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(room,false);
            light.transform.localPosition = at;
            light.type = LightType.Point;
            light.color = tint;
            light.intensity = power;
            light.range = range;
            return light;
        }

        private void Enter()
        {
            tape.Stop();
            playing = true;
            fog = RenderSettings.fog;
            ambient = RenderSettings.ambientLight;
            mask = lens.cullingMask;
            background = lens.backgroundColor;
            farPlane = lens.farClipPlane;
            post = data.renderPostProcessing;
            // Retain the exact active set for scrubbing back to the village.
            // Never stop the clock, camera, or audio during the change of set.
            var film = room.parent;
            for (int i = 0; i < film.childCount; i++)
            {
                var child = film.GetChild(i);
                if (child == room || child == lens.transform || !child.gameObject.activeSelf ||
                    child.TryGetComponent<AudioSource>(out _)) continue;
                stored.Add(child.gameObject);
                child.gameObject.SetActive(false);
            }
            lens.GetComponent<NpcSpeechBubbleView>().DismissAll();
            RenderSettings.fog = false;
            RenderSettings.ambientLight = new Color(.205f,.215f,.26f);
            lens.backgroundColor = Color.black;
            lens.farClipPlane = 9;
        }

        internal void Frame(float t)
        {
            if (t < 0)
            {
                if (playing) Hide();
                ambience.Frame(t);
                return;
            }
            ambience.Frame(t);
            if (!playing) Enter();
            bool black = t >= Black;
            if (t >= Reverse)
            {
                tape.Stop();
                lens.ResetProjectionMatrix();
            }
            if (room.gameObject.activeSelf == black) room.gameObject.SetActive(!black);
            if (black)
            {
                // Only the lens cuts out. The last two swallows and their
                // returns play on the same clock until the room falls silent.
                data.renderPostProcessing = false;
                lens.cullingMask = 0;
                return;
            }
            data.renderPostProcessing = post;
            lens.cullingMask = roomMask;
            Viewer.Pose(t);
            spill.intensity = 8.6f + .26f*Sin(21*t) + .14f*Sin(43*t) +
                1.45f*Smooth(Raise,Black,t);
            if (t < Reverse)
            {
                studio.RoomFocus(0,true);
                // Shift the lens as the shoulder enters from the right. A level
                // optical axis keeps the projected CRT raster rectangular.
                lens.fieldOfView = 34f;
                float close = .2325f / (Tan(.5f*Deg2Rad*lens.fieldOfView) * Min(1,lens.aspect*.75f));
                float pull = Smooth(0,Reverse,t);
                float distance = Lerp(close,3.89f,pull * (.54f + .46f*pull));
                float track = Smooth(1.52f,4.22f,t);
                lens.transform.SetPositionAndRotation(receiver.position+new Vector3(-.68f*track,0,-distance),
                    Quaternion.identity);
                var projection = Matrix4x4.Perspective(lens.fieldOfView,lens.aspect,lens.nearClipPlane,lens.farClipPlane);
                projection.m02 = .68f*track*projection.m00/distance + .31f*Smooth(2.1f,5.4f,t);
                lens.projectionMatrix = projection;
                tape.Receiver(receiver,t);
            }
            else if (t < Portrait)
            {
                // Locked wide shot. Leave the stained wall and empty floor in
                // frame long enough for the breathing to become audible.
                studio.RoomFocus(0,true);
                Aim(new Vector3(-.75f,1.16f,2.38f), new Vector3(.12f,.755f,0), 46f);
            }
            else Face(t);
        }

        private void Face(float t)
        {
            float lift = Smooth(Raise,FirstGulp,t);
            float settle = Smooth(Portrait,Raise,t);
            var camera = Vector3.Lerp(new Vector3(-.295f,1.236f,1.12f),new Vector3(-.52f,1.265f,.89f),lift);
            // Keep the tear in frame until the lift. Pick up the neck only
            // once it clears the lap, and hold the lip seam through each cut.
            var portrait = Vector3.Lerp(Viewer.Eyes,Viewer.Mouth,.52f);
            var contact = Vector3.Lerp(Viewer.Mouth, Viewer.BottleNeck, .65f);
            var centre = Vector3.Lerp(portrait, Viewer.Mouth, lift);
            centre = Vector3.Lerp(centre, contact, Smooth(FirstGulp - .72f, FirstGulp - .12f, t));
            float punches = 0;
            for (int i = 0; i < VisibleGulps; ++i)
            {
                float age = t-At(i);
                // A short mechanical overrun on each step. Keep the tighter
                // crop between swallows instead of bouncing back out.
                punches += 1.10f*Smooth(-.048f,.067f,age) - .10f*Smooth(.067f,.24f,age);
            }
            float fov = Lerp(26.5f,21f,settle) * Pow(.79f,punches);
            Aim(camera,centre,fov);
            studio.RoomFocus(Vector3.Distance(camera,centre),true,lift);
        }

        private void Aim(Vector3 from, Vector3 to, float angle)
        {
            lens.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from));
            lens.fieldOfView = angle;
        }

        internal void Hide()
        {
            ambience?.Stop();
            if (!playing) return;
            playing = false;
            tape.Stop();
            room.gameObject.SetActive(false);
            foreach (var item in stored) item.SetActive(true);
            stored.Clear();
            RenderSettings.fog = fog;
            RenderSettings.ambientLight = ambient;
            lens.backgroundColor = background;
            lens.cullingMask = mask;
            lens.farClipPlane = farPlane;
            lens.ResetProjectionMatrix();
            data.renderPostProcessing = post;
            studio.RoomFocus(0,false);
        }

        public void Dispose()
        {
            ambience?.Dispose();
            Viewer?.Dispose();
            apartment?.Dispose();
            if (playing)
            {
                RenderSettings.fog = fog;
                RenderSettings.ambientLight = ambient;
            }
            if (room) Object.Destroy(room.gameObject);
        }
    }
}

using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // Camera-only ink on the wallpaper. Its geometry never enters the room's physics or mirror copy.
    internal sealed class OpeningWakeWriting : System.IDisposable
    {
        private const float Width = 4.25f;
        private static readonly int RunTime = Shader.PropertyToID("_RunTime");
        private readonly Mesh mesh;
        private readonly Material material;
        private readonly Camera playerCamera;
        private readonly MeshRenderer ink;
        private float clock = -1f, lastArrival;
        private bool paused;
        internal bool Scattering => clock >= 0f;
        internal AudioSource Strike { get; }

        internal OpeningWakeWriting(HomeInteriorRoot home)
        {
            var room = home.Layout.InnerRoomBounds;
            Vector3 centre = new(room.xMin+.016f,2.04f,home.BedInteractionPlan.SeatHipPosition.z+.14f);
            playerCamera = home.CameraFollow.Camera;
            var wall = new GameObject("Day one writing");
            wall.transform.SetParent(home.Room, false);
            wall.transform.SetLocalPositionAndRotation(centre, Quaternion.Euler(0,-90,0));
            material = new Material(Resources.Load<Shader>("Shaders/OpeningWakeWriting"))
            {
                mainTexture = Resources.Load<Texture2D>("Home/OpeningWakeWriting"),
                hideFlags = HideFlags.DontSave
            };
            mesh = BuildMesh(centre,room,home.Layout.RoomHeight);
            wall.AddComponent<MeshFilter>().sharedMesh = mesh;
            ink = wall.AddComponent<MeshRenderer>();
            ink.enabled = false;
            ink.sharedMaterial = material;
            ink.shadowCastingMode = ShadowCastingMode.Off;
            ink.receiveShadows = false;
            ink.lightProbeUsage = LightProbeUsage.Off;
            ink.reflectionProbeUsage = ReflectionProbeUsage.Off;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            Strike = ChapterTitleOverlay.CreateStrike(wall);
            Strike.Play();
        }

        private Mesh BuildMesh(Vector3 centre, Rect room, float ceilingHeight)
        {
            using var data = new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("Home/OpeningWakeWritingCells").bytes));
            int cells = (int)data.BaseStream.Length/8;
            var vertices = new Vector3[cells*8];
            var uv = new Vector2[vertices.Length];
            var origins = new Vector4[vertices.Length];
            var routes = new Vector4[vertices.Length];
            var indices = new int[cells*12];
            var random = new System.Random(305);
            float Range(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
            Vector2 OnWall(float x,float y) => new((x-512)*Width/1024,(128-y)*Width/1024);

            for (int cell = 0; cell < cells; ++cell)
            {
                int left = data.ReadUInt16(), top = data.ReadUInt16();
                Vector2 start = OnWall(data.ReadUInt16()/16f,data.ReadUInt16()/16f);
                float delay = Range(0,.34f);
                float run = Range(1.15f,2.45f);
                float length = Range(.085f,.145f);
                float sign = random.Next(2) == 0 ? -1f : 1f;
                // Some reach the skirting, others the cornice, others a vertical wallpaper seam.
                int edge = random.Next(3);
                float endX = Mathf.Clamp(start.x+sign*Range(.7f,2.4f),room.yMin-centre.z+.09f,room.yMax-centre.z-.09f);
                float endY = edge == 0 ? .11f : edge == 1 ? ceilingHeight-.11f : centre.y+Range(-.9f,.58f);
                if (edge == 2) endX = Mathf.Round(endX/.56f)*.56f;
                var route = new Vector4(endX,endY-centre.y,run,length);
                lastArrival = Mathf.Max(lastArrival,delay+run);
                for (int card = 0; card < 2; ++card)
                {
                    int a = (2*cell+card)*4, index = (2*cell+card)*6;
                    for (int k = 0; k < 4; ++k)
                    {
                        int x = k == 1 || k == 2 ? 1 : 0, y = k >= 2 ? 1 : 0;
                        int px = left+32*x, py = top+32*(1-y);
                        vertices[a+k] = card == 0 ? OnWall(px,py) : start;
                        uv[a+k] = card == 0 ? new Vector2(px/1024f,1f-py/512f) : new Vector2(x,y);
                        origins[a+k] = new Vector4(start.x,start.y,delay,card);
                        routes[a+k] = route;
                    }
                    indices[index] = a; indices[index+1] = a+1; indices[index+2] = a+2;
                    indices[index+3] = a; indices[index+4] = a+2; indices[index+5] = a+3;
                }
            }
            var result = new Mesh { name = "Day one writing and wall insects" };
            result.vertices = vertices;
            result.uv = uv;
            result.SetUVs(1,origins);
            result.SetUVs(2,routes);
            result.triangles = indices;
            result.bounds = new Bounds(Vector3.zero,new Vector3(room.height*2,ceilingHeight*2,.04f));
            result.UploadMeshData(true);
            return result;
        }

        internal void Scatter() => clock = 0f;

        internal bool Tick(float dt,bool pause)
        {
            if (pause != paused)
            {
                if (pause) Strike.Pause(); else Strike.UnPause();
                paused = pause;
            }
            if (Scattering && !paused) clock += dt;
            if (Scattering) material.SetFloat(RunTime,clock);
            return clock < lastArrival;
        }

        private void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            ink.enabled = camera == playerCamera;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            if (ink) ink.enabled = false;
            Object.Destroy(mesh);
            Object.Destroy(material);
            if (Strike) Object.Destroy(Strike.gameObject);
        }
    }
}

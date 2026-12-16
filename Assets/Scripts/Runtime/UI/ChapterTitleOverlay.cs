using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BarPromenade
{
    // One screen-space impression at the temples. The street can be dry,
    // so the loose ink falls in screen space independently of the weather.
    internal sealed class HangoverTitleOverlay
    {
        private const float DissolveSeconds = 1.65f;
        private static readonly int ImpressionId = Shader.PropertyToID("_Impression");
        private readonly Material material = ChapterTitleOverlay.CreateInk("HangoverInk");
        internal float Age { get; private set; } = -1f;
        internal bool Finished => Age >= ChapterTitleOverlay.HoldSeconds + DissolveSeconds;

        internal void Advance(float seconds, bool atTemples, bool standing)
        {
            if (Finished) return;
            if (Age < 0f)
            {
                if (!atTemples) return;
                float beat = GameSessionState.Hangover.SecondsSinceHeartbeat;
                if (beat > .15f && !standing) return;
                Age = 0f;
            }
            else
            {
                Age += seconds;
                // An early stand remains responsive and shortens the hold.
                if (standing) Age = Mathf.Max(Age, ChapterTitleOverlay.HoldSeconds);
            }
        }

        internal void Draw(Camera camera)
        {
            if (Age < 0f || Finished || Event.current.type != EventType.Repaint) return;
            float release = Mathf.Clamp01((Age - ChapterTitleOverlay.HoldSeconds) / DissolveSeconds);
            float beat = GameSessionState.Hangover.LensPulse;
            float strength = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Age / .13f));
            TransitionBlackoutOverlay.Draw(strength * (.36f + .045f * beat) * (1f - release));
            Rect screen = camera.pixelRect;
            float width = Mathf.Min(screen.width * .75f, screen.height * 1.45f) * (1f + .008f * beat);
            Texture ink = material.mainTexture;
            float height = width * ink.height / ink.width;
            // Above the hands and eyes. Leave a second line of space below the
            // type for the falling dust. The text stays sharp over the lens effect.
            var rect = new Rect(screen.center.x - width * .5f,
                Screen.height - screen.yMax + screen.height * .145f - height * .5f, width, height * 2f);
            material.SetFloat(ChapterTitleOverlay.ReleaseId, release);
            material.SetFloat(ImpressionId, strength);
            Graphics.DrawTexture(rect, ink, new Rect(0, 0, 1, 1), 0, 0, 0, 0, Color.white, material, 2);
        }

        internal void Dispose() => Object.Destroy(material);
    }

    // Each piece uses the same four ink coordinates in the screen title and in the valley.
    internal sealed class ChapterTitleOverlay
    {
        internal static AudioSource CreateStrike(GameObject host)
        {
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = Resources.Load<AudioClip>("Home/OpeningStationStrike");
            source.spatialBlend = .55f;
            source.dopplerLevel = 0f;
            source.volume = .58f;
            GameAudioMixer.Route(source, GameAudioGroup.SfxGameplay);
            return source;
        }

        internal const float HoldSeconds = 3f;
        private const float BreakSeconds = 1.85f, FlightSeconds = .85f;
        internal static readonly int ReleaseId = Shader.PropertyToID("_Release");
        internal static Material CreateInk(string title) =>
            new Material(Resources.Load<Shader>("Shaders/PrologueInk"))
            {
                mainTexture = Resources.Load<Texture2D>("Home/" + title),
                hideFlags = HideFlags.DontSave
            };
        private readonly Texture2D ink;
        private readonly Material material;
        private readonly Mesh mesh;
        private readonly MeshRenderer renderer;
        private readonly ParticleSystem snow;
        private readonly Vector3 origin;
        private int snowBudget;
        private readonly Piece[] pieces;
        private readonly Vector2[] uv;
        private readonly Vector3[] vertices;
        private readonly Color32[] colors;
        private int released, settled;
        private float progress = -1f;

        private struct Piece
        {
            public float Time, Depth, Spin, Diameter;
            public Vector2 Centre;
            public Vector3 Position, Across, Up, Wind;
        }

        internal ChapterTitleOverlay(Transform platform, CityRainField field)
        {
            material = CreateInk("PrologueInk");
            ink = (Texture2D)material.mainTexture;
            snow = field.Particles;
            origin = platform.position;
            platform.rotation = Quaternion.identity;
            using var data = new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("Home/ProloguePieces").bytes));
            const int recordBytes = 1 + 8 * sizeof(ushort);
            pieces = new Piece[data.BaseStream.Length / recordBytes];
            uv = new Vector2[4*pieces.Length];
            vertices = new Vector3[uv.Length];
            colors = new Color32[uv.Length];
            var indices = new int[6*pieces.Length];
            var random = new System.Random(459);
            var wind = snow.velocityOverLifetime;
            for (int i = 0; i < pieces.Length; ++i)
            {
                ref Piece piece = ref pieces[i];
                piece.Time = data.ReadByte()/255f;
                for (int k = 0; k < 4; ++k)
                {
                    Vector2 point = new(data.ReadUInt16()/65535f, data.ReadUInt16()/65535f);
                    uv[4*i+k] = point;
                    piece.Centre += .25f*point;
                }
                piece.Depth = Range(2.4f,4.6f);
                piece.Spin = Range(-125f,125f);
                // Size the ink grains in metres at emission, independently of the weather's flake size.
                piece.Diameter = Range(.00072f,.00144f);
                piece.Wind = new Vector3(Sample(wind.x),Sample(wind.y),Sample(wind.z));
                int a = i*4, b = i*6;
                indices[b] = a; indices[b+1] = a+1; indices[b+2] = a+2;
                indices[b+3] = a; indices[b+4] = a+2; indices[b+5] = a+3;
            }
            mesh = new Mesh { name = "Airborne prologue ink" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.colors32 = colors;
            mesh.triangles = indices;
            mesh.bounds = new Bounds(Vector3.zero,Vector3.one*48f);
            platform.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = platform.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;

            float Range(float min, float max) => Mathf.Lerp(min,max,(float)random.NextDouble());
            float Sample(ParticleSystem.MinMaxCurve curve) => Range(curve.constantMin,curve.constantMax);
        }

        private Rect ViewportFrame(Camera camera)
        {
            float width = Mathf.Min(.72f,1.14f/camera.aspect);
            float height = width*camera.aspect*ink.height/ink.width;
            return new Rect(.5f-width*.5f,.46f-height*.5f,width,height);
        }

        internal float Remaining => 1f-Mathf.Clamp01(progress);

        internal void Draw(Camera camera)
        {
            if (progress >= 1f) return;
            Rect frame = ViewportFrame(camera);
            Rect screen = camera.pixelRect;
            var rect = new Rect(screen.x+frame.x*screen.width,Screen.height-screen.y-frame.yMax*screen.height,
                frame.width*screen.width,frame.height*screen.height);
            material.SetFloat(ReleaseId,progress);
            Graphics.DrawTexture(rect,ink,new Rect(0,0,1,1),0,0,0,0,Color.white,material,1);
        }

        internal void Advance(Camera camera, float elapsed)
        {
            if (elapsed < HoldSeconds) return;
            if (settled == pieces.Length)
            {
                if (snowBudget > 0 && elapsed > HoldSeconds+BreakSeconds+FlightSeconds+snow.main.startLifetime.constantMax)
                {
                    var main = snow.main;
                    main.maxParticles = snowBudget;
                    snowBudget = 0;
                }
                return;
            }
            if (snowBudget == 0)
            {
                var main = snow.main;
                snowBudget = main.maxParticles;
                main.maxParticles = snowBudget+pieces.Length;
            }
            float age = elapsed-HoldSeconds;
            progress = Mathf.Clamp01(age/BreakSeconds);
            Rect frame = ViewportFrame(camera);
            Transform view = camera.transform;
            while (released < pieces.Length && pieces[released].Time <= progress)
            {
                ref Piece piece = ref pieces[released++];
                Vector2 point = frame.min + Vector2.Scale(piece.Centre,frame.size);
                piece.Position = camera.ViewportToWorldPoint(new Vector3(point.x,point.y,piece.Depth));
                float span = 2f*piece.Depth*Mathf.Tan(.5f*Mathf.Deg2Rad*camera.fieldOfView);
                piece.Across = view.right*(frame.width*span*camera.aspect);
                piece.Up = view.up*(frame.height*span);
            }

            Vector3 eye = view.position, forward = view.forward;
            for (int i = settled; i < released; ++i)
            {
                ref Piece piece = ref pieces[i];
                float t = Mathf.Clamp01((age-piece.Time*BreakSeconds)/FlightSeconds);
                // Start at rest in the stroke. Match the wind velocity at the handoff.
                Vector3 centre = piece.Position + piece.Wind*(.5f*FlightSeconds*t*t);
                if (t >= 1f)
                {
                    snow.Emit(new ParticleSystem.EmitParams
                    {
                        position = centre,
                        startSize = piece.Diameter,
                        applyShapeToPosition = false
                    },1);
                    ++settled;
                    continue;
                }
                Quaternion flutter = Quaternion.AngleAxis(t*piece.Spin,(piece.Across.normalized+Vector3.up).normalized);
                float depth = Vector3.Dot(centre-eye,forward);
                float scale = Mathf.Lerp(1f,.16f,Mathf.SmoothStep(0,1,t))*Mathf.Clamp01(depth/piece.Depth);
                Color32 color = Color.Lerp(Color.white,new Color(.46f,.41f,.28f,.75f),t*t);
                for (int k = 4*i; k < 4*i+4; ++k)
                {
                    Vector2 offset = uv[k]-piece.Centre;
                    vertices[k] = centre-origin + flutter*(scale*(offset.x*piece.Across+offset.y*piece.Up));
                    colors[k] = color;
                }
            }
            renderer.enabled = released > settled;
            if (!renderer.enabled) return;
            mesh.SetVertices(vertices,0,vertices.Length,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetColors(colors);
            mesh.SetSubMesh(0,new SubMeshDescriptor(settled*6,(released-settled)*6),
                MeshUpdateFlags.DontRecalculateBounds);
        }

        internal void Dispose()
        {
            Object.Destroy(mesh);
            Object.Destroy(material);
        }
    }
}

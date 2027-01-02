using UnityEngine;

namespace BarPromenade
{
    // One fixed portrait. The rig and unworn wardrobe stay in Blender.
    internal sealed class CityHallClerk : MonoBehaviour, ISpeechFaceActor
    {
        internal const string Model = "City/Hall/CityHallClerk";
        internal const string Clothing = "City/Residents/OrdinaryWomanClothing";
        // Matches the feature slots in build-city-hall-clerk-3d-model.py.
        private static readonly Color32[] Portrait =
        {
            new(205, 156, 136, 255), new(223, 211, 196, 255), new(77, 96, 85, 255),
            new(35, 23, 26, 255), new(88, 46, 32, 255), new(147, 62, 66, 255), new(188, 87, 90, 255)
        };

        private (SkinnedMeshRenderer skin, int breath, int raise, int send, int left, int right, int liftL, int liftR)[] parts;
        private SkinnedMeshRenderer face;
        private int blink;
        private readonly int[] mouth = new int[4];
        internal Transform Head { get; private set; }
        private float goalX, transmission;
        private bool connected;
        internal void Serve(float x)
        {
            goalX = x;
            connected = true;
        }
        internal void HangUp() => connected = false;
        internal bool AtWindow => Mathf.Abs(goalX-transform.localPosition.x) < .00001f;
        private object speechOwner;
        public bool TrySetSpeechFace(object owner, SpeechFacePose pose)
        {
            if (speechOwner != null && !ReferenceEquals(owner, speechOwner)) return false;
            speechOwner = owner;
            int shape = pose.Mouth switch
            {
                SpeechMouthPose.Open or SpeechMouthPose.Narrow => 0, SpeechMouthPose.Round => 1,
                SpeechMouthPose.Wide => 2, SpeechMouthPose.Teeth => 3, _ => -1
            };
            for (int i = 0; i < mouth.Length; ++i)
                face.SetBlendShapeWeight(mouth[i], i != shape ? 0 : pose.Mouth == SpeechMouthPose.Narrow ? 35 : 94);
            return true;
        }
        public void ReleaseSpeechFace(object owner)
        {
            if (!ReferenceEquals(owner, speechOwner)) return;
            foreach (int shape in mouth) face.SetBlendShapeWeight(shape,0);
            speechOwner = null;
        }
        private float nextSample;

        internal static CityHallClerk Place(Transform parent)
        {
            var actor = Instantiate(Resources.Load<GameObject>(Model), parent, false);
            actor.name = "City Hall clerk";
            actor.transform.SetLocalPositionAndRotation(new Vector3(4.2f, 0, 11.13f), Quaternion.identity);
            var body = actor.AddComponent<CapsuleCollider>();
            body.radius = .25f;
            body.height = 1.68f;
            body.center = Vector3.up * .84f;
            var clerk = actor.AddComponent<CityHallClerk>();
            clerk.Head = CityHallOffices.Child(actor.transform,"Clerk eyes",new(0,1.59f,-.082f));
            clerk.goalX = 4.2f;
            clerk.Bind();
            return clerk;
        }

        private void Bind()
        {
            var cloth = Resources.Load<Texture2D>(Clothing);
            var block = new MaterialPropertyBlock();
            var skins = GetComponentsInChildren<SkinnedMeshRenderer>();
            parts = new (SkinnedMeshRenderer, int, int, int, int, int, int, int)[skins.Length];
            for (int i = 0; i < skins.Length; i++)
            {
                var skin = skins[i];
                var mesh = skin.sharedMesh;
                for (int shape = 0; shape < mesh.blendShapeCount; shape++) skin.SetBlendShapeWeight(shape,0);
                int Index(string target) => mesh.GetBlendShapeIndex(target);
                parts[i] = (skin,Index("Breathe"),Index("Raise"),Index("Transmit"),Index("StepLeft"),Index("StepRight"),
                    Index("LiftLeft"),Index("LiftRight"));
                Color32 tint = skin.name switch
                {
                    "Skin" => Portrait[0],
                    "Copper" => new Color32(139, 66, 40, 255),
                    "Knit" => new Color32(37, 37, 41, 255),
                    "Twill" => new Color32(72, 76, 81, 255),
                    "Leather" => new Color32(47, 40, 38, 255),
                    "Rose" => new Color32(196, 150, 122, 255),
                    _ => new Color32(255, 255, 255, 255)
                };
                block.Clear();
                if (skin.name == "Face")
                {
                    face = skin;
                    blink = mesh.GetBlendShapeIndex("Blink");
                    int k = 0;
                    foreach (var key in new[] { "Open","Round","Wide","Teeth" })
                        mouth[k++] = mesh.GetBlendShapeIndex(key);
                    var materials = new Material[Portrait.Length];
                    System.Array.Fill(materials, face.sharedMaterial);
                    face.sharedMaterials = materials;
                    block.SetFloat("_DetailNormalMapScale", -16f);
                    block.SetFloat("_Smoothness", .14f);
                    for (int slot = 0; slot < Portrait.Length; slot++)
                    {
                        block.SetColor("_BaseColor", Portrait[slot]);
                        face.SetPropertyBlock(block, slot);
                    }
                    continue;
                }
                block.SetTexture("_BaseMap", cloth);
                block.SetColor("_BaseColor", tint);
                skin.SetPropertyBlock(block);
            }
        }

        private void LateUpdate()
        {
            if (GameTimeScaleRuntime.IsPaused) return;
            bool walking = !AtWindow && transmission <= 0f;
            if (walking)
            {
                var p = transform.localPosition;
                float sign = Mathf.Sign(goalX-p.x);
                p.x = Mathf.MoveTowards(p.x,goalX,.92f*Time.deltaTime);
                float stride = Mathf.Repeat(6f*(1-Mathf.Abs(p.x-goalX)/1.6f),1);
                float spread = 100*(1-Mathf.Abs(2*stride-1));
                float lift = 100*Mathf.Abs(Mathf.Sin(2*Mathf.PI*stride));
                bool leftFoot = (stride < .5f) == (sign > 0);
                foreach (var part in parts)
                {
                    if (part.left < 0) continue;
                    part.skin.SetBlendShapeWeight(part.left,spread);
                    part.skin.SetBlendShapeWeight(part.right,spread);
                    part.skin.SetBlendShapeWeight(part.liftL,leftFoot ? lift : 0);
                    part.skin.SetBlendShapeWeight(part.liftR,leftFoot ? 0 : lift);
                }
                transform.localPosition = p;
            }
            float time = Time.time;
            float reach = Mathf.MoveTowards(transmission, connected && AtWindow ? 1 : 0,Time.deltaTime * 3.3f);
            if (reach != transmission)
            {
                transmission = reach;
                // Clear the counter lip before reaching across it. Retract along
                // the same arc before moving to the other window.
                float press = Mathf.SmoothStep(0, 1, (reach - .58f) / .42f);
                float raise = Mathf.SmoothStep(0, 1, reach / .58f) - press;
                foreach (var part in parts)
                {
                    if (part.send < 0) continue;
                    part.skin.SetBlendShapeWeight(part.raise, 100 * raise);
                    part.skin.SetBlendShapeWeight(part.send, 100 * press);
                }
            }
            if (time < nextSample || !face.isVisible) return;
            nextSample = time + 1f / 30;
            float inhale = (50f + 50f * Mathf.Sin(time * 1.58f)) * (1f - transmission);
            foreach (var part in parts)
                if (part.breath >= 0) part.skin.SetBlendShapeWeight(part.breath, inhale);
            float phase = Mathf.Repeat(time, 9.4f);
            float distance = Mathf.Min(Mathf.Abs(phase - 3.2f), Mathf.Abs(phase - 8.75f));
            face.SetBlendShapeWeight(blink, 100 * Mathf.SmoothStep(1, 0, distance / .11f));
        }
    }
}

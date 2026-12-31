using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

namespace BarPromenade
{
    // The camcorder owns its pass only for the bookends. No renderer asset,
    // saved aspect ratio or other camera changes when the tape starts or stops.
    internal sealed class NewYearTape : ScriptableRenderPass, System.IDisposable
    {
        private static readonly int Signal = Shader.PropertyToID("_TapeSignal");
        private static readonly int Loss = Shader.PropertyToID("_TapeLoss");
        private static readonly int Tube = Shader.PropertyToID("_Tube");
        internal static readonly Color Blue = new Color32(8,32,245,255);
        private readonly Camera lens;
        private readonly UniversalAdditionalCameraData cameraData;
        private readonly TextMeshPro record, counter, channelLabel, noSignal;
        private readonly Material material;
        private readonly AudioSource audio;
        private readonly AudioClip opening, ending;
        private int second = -1;
        private bool recording, lit, star, mounted;
        private int pictureMask;
        private Color pictureColour;

        internal NewYearTape(Camera camera, TextMeshPro indicator, TextMeshPro timer,
            TextMeshPro channel, TextMeshPro status, AudioSource sound, float duration)
        {
            lens = camera;
            cameraData = lens.GetUniversalAdditionalCameraData();
            record = indicator;
            counter = timer;
            record.color = counter.color = new Color(.97f,1,.93f);
            record.enabled = counter.enabled = false;
            channelLabel = channel;
            noSignal = status;
            channelLabel.gameObject.layer = noSignal.gameObject.layer = LayerMask.NameToLayer("UI");
            channelLabel.text = "<mspace=0.72em>AV 1</mspace>";
            channelLabel.color = new Color32(132,255,128,255);
            noSignal.text = "<mspace=0.72em>НЕТ СИГНАЛА</mspace>";
            noSignal.color = Color.white;
            channelLabel.enabled = noSignal.enabled = false;
            audio = sound;
            opening = NewYearTapeAudio.Create(duration);
            ending = NewYearTapeAudio.CreateEnding();
            material = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("Shaders/NewYearTape"));
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        internal void Start() => Play(opening, 0);

        private void Connect()
        {
            pictureMask = lens.cullingMask;
            pictureColour = lens.backgroundColor;
            RenderPipelineManager.beginCameraRendering += Enqueue;
            recording = true;
            material.SetVector(Loss, Vector4.zero);
            material.SetVector(Tube, Vector4.zero);
        }

        private void Play(AudioClip clip, float offset)
        {
            if (recording) return;
            Connect();
            audio.clip = clip;
            audio.volume = 1;
            audio.time = Min(offset, clip.length-.001f);
            audio.Play();
        }

        internal void Closing(float finale)
        {
            float t = finale - NewYearTiming.TrackingLoss;
            if (t < 0)
            {
                if (recording) Stop();
                return;
            }
            Play(ending, t);
            bool blue = finale >= NewYearTiming.BlueAt;
            ShowInput(blue);
            if (blue)
            {
                material.SetVector(Signal,new Vector4(t,0,0,1));
                material.SetVector(Loss,Vector4.zero);
                return;
            }
            // The tube locks once. Only the picture inside it slips on the
            // three audio cues. Leave the last tenth of a second unlit.
            const float dark = NewYearTapeAudio.Dropout-.10f;
            float wide = 1-NewYearCut.Smooth(0,.12f,t);
            float slip = Pulse(NewYearTapeAudio.EndSlip,.14f);
            float roll = Pulse(NewYearTapeAudio.EndRoll,.25f);
            float latch = Pulse(NewYearTapeAudio.EndLock,.41f);
            float fault = .48f*slip+.76f*roll+latch;
            float tear = .055f*slip-.12f*roll+.21f*latch;
            float chill = .36f*NewYearCut.Smooth(0,.48f,t)
                + .64f*NewYearCut.Smooth(NewYearTapeAudio.EndRoll,dark-.38f,t);
            float collapse = NewYearCut.Smooth(dark-.26f,dark,t);
            material.SetVector(Signal,new Vector4(t,0,fault,t>=dark ? 0 : 1));
            material.SetVector(Loss,new Vector4(wide,collapse,tear,chill));

            // Lose sync quickly and let each horizontal band trail off.
            float Pulse(float at, float decay) => NewYearCut.Smooth(at-.08f,at,t)
                * (1-NewYearCut.Smooth(at+.035f,at+decay,t));
        }

        private void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera == lens) cameraData.scriptableRenderer.EnqueuePass(this);
        }

        private void ShowInput(bool visible)
        {
            if (channelLabel.enabled != visible)
            {
                // Only the TV's own lettering reaches the tube before signal lock.
                channelLabel.enabled = noSignal.enabled = visible;
                lens.cullingMask = visible ? 1 << channelLabel.gameObject.layer : pictureMask;
                lens.backgroundColor = visible ? Blue : pictureColour;
            }
            if (!visible) return;
            const float distance = .1f;
            float h = distance * Tan(lens.fieldOfView * Deg2Rad * .5f) * Min(1, lens.aspect*.75f);
            PlaceLabels(h,distance);
        }

        private void PlaceLabels(float h,float distance)
        {
            channelLabel.transform.localScale = noSignal.transform.localScale = Vector3.one*(h*.42f);
            channelLabel.transform.localPosition = new Vector3(-.98f*h,.78f*h,distance);
            noSignal.transform.localPosition = new Vector3(0,0,distance);
        }

        // Move the actual AV lettering onto the glass. The dolly stays normal
        // to the screen so the CRT pass can follow its projected rectangle
        // without a second camera or a frozen copy of the last tape frame.
        internal void Receiver(Transform screen, float t)
        {
            if (!mounted)
            {
                Stop();
                Connect();
                mounted = true;
                Mount(screen);
                PlaceLabels(.2325f,-.001f);
                channelLabel.enabled = noSignal.enabled = true;
            }
            Vector3 centre = lens.WorldToViewportPoint(screen.position);
            float height = .2325f / (centre.z * Tan(lens.fieldOfView * Deg2Rad * .5f));
            float width = height * (4f/3f) / lens.aspect;
            material.SetVector(Tube,new Vector4(centre.x, width, height, NewYearCut.Smooth(0,1.35f,t)));
            material.SetVector(Signal,new Vector4(NewYearTapeAudio.Dropout+NewYearTiming.EndHold+t,0,0,1));
        }

        private void Mount(Transform parent)
        {
            channelLabel.transform.SetParent(parent,false);
            noSignal.transform.SetParent(parent,false);
        }

        internal void Frame(float time, float exit, bool crossing)
        {
            bool standby = time < NewYearTiming.NoSignal;
            ShowInput(standby);
            if (star != crossing)
            {
                star = crossing;
                ConfigureInput(star ? ScriptableRenderPassInput.Depth : ScriptableRenderPassInput.None);
            }
            audio.volume = 1 - NewYearCut.Smooth(-.24f,0,exit);
            float head = time - NewYearTiming.RecordKey;
            bool show = head >= 0;
            if (record.enabled != show) record.enabled = counter.enabled = show;
            if (show)
            {
                bool lamp = Repeat(head,1) < .68f;
                if (lit != lamp || second < 0)
                {
                    lit = lamp;
                    record.text = lamp ? "<color=#FF2626><size=150%>•</size></color> ЗАП" :
                                         "<color=#FF262600><size=150%>•</size></color> ЗАП";
                }
                if (FloorToInt(head) != second)
                {
                    second = FloorToInt(head);
                    counter.SetText("<mspace=0.65em>0:00:{0}{1}</mspace>", second/10, second%10);
                }
                // Move the display behind the passing star without changing
                // its size on the sensor. The mask and picture stay 4:3.
                float distance = crossing ? .32f : .10f;
                float h = distance * Tan(lens.fieldOfView * Deg2Rad * .5f) * Min(1, lens.aspect*.75f);
                record.transform.localScale = counter.transform.localScale = Vector3.one*(h*.42f);
                record.transform.localPosition = new Vector3(-1.035f*h,.83f*h,distance);
                counter.transform.localPosition = new Vector3(.942f*h,.83f*h,distance);
            }
            // Short tracking faults coincide with the latch, head noise and pop.
            float fault = Max(Pulse(NewYearTapeAudio.LatchGlitch),.51f*Pulse(NewYearTapeAudio.HeadGlitch)) +
                          Max(.66f*Pulse(NewYearTapeAudio.PopGlitch),.38f*Pulse(NewYearTapeAudio.TailGlitch));
            if (standby) fault = Pulse(NewYearTapeAudio.SignalLock);
            material.SetVector(Signal,new Vector4(time,star ? 1 : 0,fault,standby ? 1 : NewYearTiming.Power(time)));

            float Pulse(float at) => 1-NewYearCut.Smooth(.018f,.115f,Abs(time-at));
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer || !recording) return;
            var source = resources.activeColorTexture;
            if (!source.IsValid()) return;
            var descriptor = graph.GetTextureDesc(source);
            descriptor.name = "Camcorder signal";
            descriptor.depthBufferBits = DepthBits.None;
            descriptor.msaaSamples = MSAASamples.None;
            descriptor.clearBuffer = false;
            var destination = graph.CreateTexture(descriptor);
            using (var pass = graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source,destination,material,0),
                       "New Year VHS", returnBuilder:true))
            {
                if (star && resources.cameraDepthTexture.IsValid()) pass.UseTexture(resources.cameraDepthTexture);
            }
            resources.cameraColor = destination;
        }

        internal void Stop()
        {
            if (!recording) return;
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            recording = false;
            star = false;
            ConfigureInput(ScriptableRenderPassInput.None);
            if (lens && channelLabel && noSignal)
            {
                if (mounted) Mount(lens.transform);
                ShowInput(false);
            }
            mounted = false;
            if (audio) audio.Stop();
            if (record) record.enabled = false;
            if (counter) counter.enabled = false;
        }

        public void Dispose()
        {
            Stop();
            CoreUtils.Destroy(material);
            if (opening) Object.Destroy(opening);
            if (ending) Object.Destroy(ending);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BarPromenade
{
    // Sample after the four servos and the chase camera have moved. The glass
    // uses one persistent 2x2 texture, one draw and the existing unlit material.
    [DefaultExecutionOrder(8000)]
    [DisallowMultipleComponent]
    public sealed class SupermarketSecurityMonitors : MonoBehaviour
    {
        const int Width = 256, Height = 192;
        public const float LensFront = .6365f;
        const float LensOffset = LensFront + .006f;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        readonly UniversalRenderPipeline.SingleCameraRequest request = new();
        readonly Plane[] planes = new Plane[6];
        MaterialPropertyBlock block;
        IReadOnlyList<SupermarketSecurityCamera> units;
        Renderer glass;
        Camera viewer, feed;
        RenderTexture frame, mosaic;
        int channel;
        float next;
        bool live;

        public RenderTexture View => mosaic;
        public Vector3 Center => glass.bounds.center;
        public int LastChannel { get; private set; } = -1;

        internal void Initialize(SupermarketInteriorAssetRegistry assets,
            IReadOnlyList<SupermarketSecurityCamera> cameras, Camera main)
        {
            if (cameras.Count != 4 || !assets.TryGetPart("Checkout Surveillance Glass", out var part))
                throw new InvalidOperationException("Checkout needs four CCTV channels and their glass.");
            block = new MaterialPropertyBlock();
            units = cameras;
            viewer = main;
            glass = part.Renderer;
            Bind(Texture2D.blackTexture);
        }

        private void Bind(Texture source)
        {
            glass.GetPropertyBlock(block);
            block.SetTexture(BaseMap, source);
            glass.SetPropertyBlock(block);
        }

        private void LateUpdate()
        {
            if (!glass || CompositionDriver.IsComposing) return;
            if (!SupermarketSecurityCamera.Powered)
            {
                if (live) Bind(Texture2D.blackTexture);
                LastChannel = -1;
                live = false;
                return;
            }
            if (!viewer || !viewer.isActiveAndEnabled || !glass.enabled ||
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;

            float now = Time.unscaledTime;
            if (now < next) return;
            next = now + .14f;
            Vector3 offset = viewer.transform.position - Center;
            if (offset.sqrMagnitude > 100f ||
                Vector3.Dot(transform.TransformDirection(new Vector3(.276f,0,.961f)),offset) <= 0f)
                return;
            GeometryUtility.CalculateFrustumPlanes(viewer,planes);
            if (!GeometryUtility.TestPlanesAABB(planes,glass.bounds)) return;
            if (!feed) Allocate();
            if (!live || !mosaic.IsCreated())
            {
                if (!mosaic.IsCreated()) mosaic.Create();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = mosaic;
                GL.Clear(false,true,Color.black);
                RenderTexture.active = previous;
                channel = 0;
            }
            if (!frame.IsCreated()) frame.Create();

            // The lens front is 636.5 mm ahead of the housing pivot. The
            // viewpoint, including pitch, follows the actual lens, never the hero.
            Transform pivot = units[channel].HeadPivot;
            feed.transform.SetPositionAndRotation(pivot.position + pivot.forward * LensOffset, pivot.rotation);
            feed.cullingMask = viewer.cullingMask & ~(1 << 5);
            bool hidden = glass.forceRenderingOff;
            try
            {
                glass.forceRenderingOff = true;
                RenderPipeline.SubmitRenderRequest(feed, request);
            }
            finally { glass.forceRenderingOff = hidden; }

            Graphics.CopyTexture(frame,0,0,0,0,Width,Height,mosaic,0,0,
                (channel & 1)*Width,(channel >> 1)*Height);
            if (!live) Bind(mosaic);
            live = true;
            LastChannel = channel;
            channel = (channel+1) & 3;
            // One capture per frame at most, 6 Hz/channel near the till.
            next = now + (offset.sqrMagnitude < 16f ? 1f/24f : 1f/8f);
        }

        private void Allocate()
        {
            var host = new GameObject("Checkout CCTV multiplexer");
            host.transform.SetParent(transform,false);
            feed = host.AddComponent<Camera>();
            feed.enabled = false;
            feed.cameraType = CameraType.Reflection;
            feed.allowHDR = feed.allowMSAA = false;
            feed.fieldOfView = 63f;
            feed.aspect = (float)Width/Height;
            feed.nearClipPlane = .05f;
            feed.farClipPlane = 23f;
            feed.clearFlags = CameraClearFlags.SolidColor;
            feed.backgroundColor = new Color(.025f,.04f,.03f);
            var settings = feed.GetUniversalAdditionalCameraData();
            settings.renderShadows = settings.renderPostProcessing = false;
            settings.requiresColorOption = settings.requiresDepthOption = CameraOverrideOption.Off;
            frame = new RenderTexture(Width,Height,16,RenderTextureFormat.ARGB32)
                { name="CCTV camera frame", wrapMode=TextureWrapMode.Clamp };
            mosaic = new RenderTexture(Width*2,Height*2,0,RenderTextureFormat.ARGB32)
                { name="Checkout security screens", wrapMode=TextureWrapMode.Clamp };
            request.destination = frame;
        }

        private void OnDisable()
        {
            if (glass) Bind(Texture2D.blackTexture);
            if (feed) Destroy(feed.gameObject);
            if (frame) { frame.Release(); Destroy(frame); }
            if (mosaic) { mosaic.Release(); Destroy(mosaic); }
            request.destination = null;
            feed = null;
            mosaic = frame = null;
            live = false;
            LastChannel = -1;
            next = 0;
        }
    }
}

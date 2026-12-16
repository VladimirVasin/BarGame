Shader "Hidden/Bar Promenade/Prologue Ink"
{
    Properties
    {
        _MainTex("Ink, edge and release time", 2D) = "black" {}
        _Release("Fraction released", Float) = -1
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex;
    float _Release, _Impression;
    struct InkVertex { float4 vertex : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
    struct InkSample { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
    InkSample Vertex(InkVertex v)
    {
        InkSample o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        o.color = v.color;
        return o;
    }
    half4 Ink(half2 coverage)
    {
        half alpha = max(coverage.r, coverage.g*.56h);
        half3 paper = half3(.94h,.92h,.86h);
        return half4(lerp(.022h, paper, coverage.r/max(alpha,.001h)), alpha);
    }
    half4 FragmentOnScreen(InkSample i) : SV_Target
    {
        half3 sample = tex2D(_MainTex,i.uv).rgb;
        clip(sample.b - _Release);
        return Ink(sample.rg);
    }
    float InkGrain(float2 uv)
    {
        float2 cell = floor(uv * float2(750.0, 78.0));
        return frac(52.982 * frac(dot(cell, float2(.06711056, .00583715))));
    }
    half4 WakeInk(InkSample i) : SV_Target
    {
        float2 uv = float2(i.uv.x, i.uv.y * 2.0 - 1.0);
        half3 stroke = tex2D(_MainTex, saturate(uv)).rgb;
        half4 color = Ink(stroke.rg);
        float start = .38 * stroke.b + .22 * InkGrain(uv);
        color.a *= step(0.0, uv.y) * (1.0 - smoothstep(start, start + .12, _Release));
        // Staggered grains follow the same release map as the printed word.
        // Sample at their point of origin so the dust travels without flicker.
        half dust = 0;
        if (_Release > 0.0)
        {
            [unroll] for (int layer = 0; layer < 4; ++layer)
            {
                float onset = .06 + .14 * layer;
                float t = saturate((_Release - onset) / .52);
                float2 src = uv + float2(.011 * sin(layer * 2.4 + t * 3.0) * t, t * t);
                half3 ink = tex2Dlod(_MainTex, float4(saturate(src), 0, 0)).rgb;
                float grain = InkGrain(src);
                float gate = 1.0 - smoothstep(.045, .10, abs(.38 * ink.b + .22 * grain - onset));
                dust += ink.r * gate * step(0.0, src.y) * step(src.y, 1.0)
                    * smoothstep(.48, .9, grain) * smoothstep(.0, .16, t) * (1.0 - t);
            }
        }
        dust = saturate(dust);
        color.rgb = lerp(color.rgb, half3(.94h,.92h,.86h), dust);
        color.a = _Impression * max(color.a, dust);
        return color;
    }
    half4 FragmentInAir(InkSample i) : SV_Target
    {
        return Ink(tex2D(_MainTex,i.uv).rg) * i.color;
    }
    ENDCG
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Name "Airborne" Tags { "LightMode"="SRPDefaultUnlit" }
            ZTest LEqual
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment FragmentInAir
            ENDCG
        }
        Pass
        {
            Name "Title" Tags { "LightMode"="PrologueOverlay" }
            ZTest Always
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment FragmentOnScreen
            ENDCG
        }
        Pass
        {
            Name "Wake" Tags { "LightMode"="WakeOverlay" }
            ZTest Always
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment WakeInk
            ENDCG
        }
    }
}

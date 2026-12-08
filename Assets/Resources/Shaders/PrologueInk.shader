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
    float _Release;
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
    }
}

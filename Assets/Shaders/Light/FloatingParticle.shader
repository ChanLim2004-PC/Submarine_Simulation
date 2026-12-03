// 물속 입자용 셰이더 (떠다니는 부유물, 잠수정 거품)
// 그림 파일 없이 모양을 직접 그리고, 배경을 가리지 않고 빛만 더한다
//   _Hollow 0: 부드러운 점 (부유물),  1: 테두리가 밝고 속이 빈 방울 (거품)
// 밝기 = 주변광 + 탐조등 빛. 탐조등 빛은 완만하게 줄고, 물을 지난 거리만큼 채널별로 감쇠한다
Shader "Light/FloatingParticle"
{
    Properties
    {
        _AmbientStrength("주변광 밝기", Range(0, 2)) = 0.12
        _LightStrength("탐조등 빛 밝기", Range(0, 10)) = 2.0
        _LightColor("탐조등 빛 색", Color) = (0.7, 0.92, 1, 1)
        _MinLight("빛이 없어도 남는 최소 밝기", Range(0, 1)) = 0
        _FadeStart("멀어지며 사라지기 시작하는 거리 (m)", Float) = 8
        _FadeEnd("완전히 사라지는 거리 (m)", Float) = 16
        [Toggle] _Hollow("거품 모양 (속이 빈 방울)", Float) = 0
        [Toggle] _UseShapeTex("모양을 그림에서 읽기", Float) = 0
        [NoScaleOffset] _ShapeTex("모양 그림 (밝기와 투명도 사용)", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One   // 더하기: 빛을 받지 않은 입자는 보이지 않는다
        ZWrite Off
        Cull Off

        Pass
        {
            Name "FloatingParticle"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _AmbientStrength;
                float _LightStrength;
                float4 _LightColor;
                float _MinLight;
                float _FadeStart;
                float _FadeEnd;
                float _Hollow;
                float _UseShapeTex;
            CBUFFER_END

            TEXTURE2D(_ShapeTex);
            SAMPLER(sampler_ShapeTex);

            // 전역 값 (수심대 시스템, 탐조등이 설정)
            float3 _UW_Sigma;
            float _UW_Enabled;
            float4 _UW_SearchlightPos;      // xyz: 위치, w: 켜짐 여부
            float4 _UW_SearchlightDir;      // xyz: 방향, w: 원뿔 바깥 반각의 cos
            float4 _UW_SearchlightParams;   // z: 원뿔 가장자리 부드러움, w: 닿는 거리(m)

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 둥근 점: 가운데가 진하고 가장자리로 부드럽게 사라진다
                float2 p = input.uv * 2.0 - 1.0;
                float r2 = dot(p, p);
                float shape = exp(-r2 * 3.5) * saturate(1.0 - r2);
                if (_Hollow > 0.5)
                {
                    // 거품: 공 모양의 투명한 방울. 가장자리로 갈수록 밝고(위쪽이 더 밝다) 속은 거의 비어 보인다
                    float r = sqrt(r2);
                    float edge = 1.0 - smoothstep(0.9, 1.0, r);
                    float rim = pow(saturate(r), 5.0) * (0.5 + 0.5 * p.y);
                    float inside = 0.05;
                    float2 h = p - float2(-0.3, 0.42);
                    float glint = 1.2 * exp(-dot(h, h) * 60.0);          // 위쪽의 작은 반짝임
                    float2 h2 = p - float2(0.25, -0.45);
                    float bounce = 0.25 * exp(-dot(h2, h2) * 30.0);      // 아래쪽의 옅은 반사광
                    shape = (rim + inside + glint + bounce) * edge;
                }

                if (_UseShapeTex > 0.5)
                {
                    // 그림의 밝기 × 투명도를 모양으로 쓴다 (색은 탐조등·물색이 정한다)
                    half4 tex = SAMPLE_TEXTURE2D(_ShapeTex, sampler_ShapeTex, input.uv);
                    shape = dot(tex.rgb, float3(0.299, 0.587, 0.114)) * tex.a;
                }

                float3 camPos = GetCameraPositionWS();
                float camDist = distance(input.positionWS, camPos);
                float3 sigma = _UW_Enabled > 0.5 ? _UW_Sigma : float3(0.0, 0.0, 0.0);

                // 주변광 (얕은 곳에서는 탐조등 없이도 은은하게 보인다)
                float3 ambient = max(float3(unity_SHAr.w, unity_SHAg.w, unity_SHAb.w), 0.0) * _AmbientStrength;
                float3 light = (ambient + _MinLight * _LightColor.rgb) * exp(-sigma * camDist);

                // 탐조등
                if (_UW_SearchlightPos.w > 0.5)
                {
                    float3 toP = input.positionWS - _UW_SearchlightPos.xyz;
                    float d = length(toP);
                    float cosAngle = dot(toP / max(d, 1e-4), _UW_SearchlightDir.xyz);
                    float cone = smoothstep(_UW_SearchlightDir.w, _UW_SearchlightDir.w + _UW_SearchlightParams.z, cosAngle);
                    float range = max(_UW_SearchlightParams.w, 1.0);
                    float falloff = saturate(1.0 - d / range) / (1.0 + d * d * 0.02);   // 가까워도 하얗게 타지 않는 완만한 감쇠
                    light += _LightColor.rgb * (_LightStrength * cone * falloff) * exp(-sigma * (d + camDist));
                }

                // 카메라 바로 앞과 먼 곳에서는 사라진다
                float fade = smoothstep(0.3, 1.5, camDist) * (1.0 - smoothstep(_FadeStart, _FadeEnd, camDist));

                float3 col = input.color.rgb * light * (shape * input.color.a * fade);
                return half4(col, 0.0);
            }
            ENDHLSL
        }
    }
}

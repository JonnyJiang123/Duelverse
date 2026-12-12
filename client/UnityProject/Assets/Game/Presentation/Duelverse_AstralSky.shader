Shader "Duelverse/AstralSky"
{
    Properties
    {
        _ZenithColor("Zenith", Color) = (0.025,0.045,0.14,1)
        _HorizonColor("Horizon", Color) = (0.08,0.11,0.28,1)
        _GroundColor("Ground", Color) = (0.015,0.025,0.07,1)
        _StarIntensity("Star Intensity", Range(0,4)) = 1.35
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _ZenithColor;
            float4 _HorizonColor;
            float4 _GroundColor;
            float _StarIntensity;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            v2f vert(appdata input)
            {
                v2f output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.direction = input.vertex.xyz;
                return output;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float upper = saturate(direction.y);
                float3 color = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(upper, 0.62));
                if (direction.y < 0.0)
                    color = lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-direction.y * 2.4));
                color += float3(0.16,0.07,0.3) * pow(saturate(-direction.y), 3.0) * 0.35;

                float3 cells = floor(direction * 180.0);
                float star = step(0.9965, Hash31(cells));
                star *= smoothstep(-0.08, 0.22, direction.y);
                color += star * _StarIntensity * float3(0.7,0.86,1.3);
                return fixed4(color, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}

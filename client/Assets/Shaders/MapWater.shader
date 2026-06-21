Shader "Farm/MapWater"
{
    Properties
    {
        _MainTex ("Map", 2D) = "white" {}
        _WaterTolerance ("Water Detection", Range(0.5, 6)) = 3.28
        _WaveScale ("Wave Scale", Float) = 30
        _WaveSpeed ("Wave Speed", Float) = 0.6
        _WaveStrength ("Wave Strength", Range(0, 1)) = 0.346
        _Sparkle ("Sparkle", Range(0, 1)) = 0.636
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 100

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _WaterTolerance;
            float _WaveScale;
            float _WaveSpeed;
            float _WaveStrength;
            float _Sparkle;

            float hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = hash(i);
                float b = hash(i + float2(1.0, 0.0));
                float c = hash(i + float2(0.0, 1.0));
                float d = hash(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float fbm(float2 p)
            {
                float total = 0.0;
                float amplitude = 0.5;
                for (int o = 0; o < 4; o++)
                {
                    total += noise(p) * amplitude;
                    p *= 2.0;
                    amplitude *= 0.5;
                }
                return total;
            }

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.uv);

                float overRed = saturate((col.b - col.r) * _WaterTolerance);
                float overGreen = saturate((col.b - col.g) * _WaterTolerance + 0.15);
                float weight = overRed * overGreen;

                float t = _Time.y * _WaveSpeed;
                float2 baseUv = i.uv * _WaveScale;

                float2 warp = float2(fbm(baseUv * 0.5 + t * 0.15), fbm(baseUv * 0.5 - t * 0.12));
                float flow = fbm(baseUv + warp * 1.5 + float2(t * 0.08, t * 0.05));
                flow = (flow - 0.45) * 2.0;

                float2 sp = baseUv * 2.0;
                float spark = noise(sp + t * 0.4) * noise(sp - t * 0.35);
                float phase = hash(floor(sp)) * 6.2831;
                float twinkle = pow(saturate(sin(t * 2.2 + phase)), 3.0);
                float glint = pow(saturate(spark), 6.0) * twinkle;

                float3 highlight = float3(0.7, 0.85, 1.0);
                col.rgb += weight * flow * _WaveStrength * highlight;
                col.rgb += weight * glint * _Sparkle * highlight;
                return col;
            }
            ENDCG
        }
    }
    Fallback "Unlit/Texture"
}

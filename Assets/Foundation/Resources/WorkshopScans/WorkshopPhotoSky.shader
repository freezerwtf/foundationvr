Shader "Foundation/Workshop Photographic Sky"
{
    Properties
    {
        _Panorama ("Photographic panorama", 2D) = "gray" {}
        _Yaw ("Heading offset", Range(0,1)) = 0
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
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 direction : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            sampler2D _Panorama;
            float _Yaw;
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.direction = v.vertex.xyz;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.direction);
                float latitude = acos(clamp(d.y,-1.0,1.0));
                float longitude = atan2(d.z,d.x);
                float2 uv = float2(0.5 + _Yaw - longitude * 0.15915494, 1.0 - latitude * 0.31830989);
                return fixed4(tex2D(_Panorama, uv).rgb, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
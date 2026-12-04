Shader "Foundation/Reference Blue Sky" {
    Properties {
        _Panorama ("Licensed photographic cloud source", 2D) = "gray" {}
        _Horizon ("Horizon blue", Color) = (.64,.80,.94,1)
        _Zenith ("Daylight blue", Color) = (.19,.48,.84,1)
        _Yaw ("Heading offset", Range(0,1)) = .73
    }
    SubShader {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            sampler2D _Panorama;
            half4 _Horizon, _Zenith;
            float _Yaw;
            v2f vert(appdata v) {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.dir=v.vertex.xyz;
                return o;
            }
            half4 frag(v2f i) : SV_Target {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d=normalize(i.dir);
                float t=saturate(d.y);
                half3 blue=lerp(_Horizon.rgb,_Zenith.rgb,saturate(pow(t,.50)*1.18));
                float2 uv=float2(.5+_Yaw-atan2(d.z,d.x)*.159154943,
                    1-acos(clamp(d.y,-1,1))*.318309886);
                half3 photo=tex2D(_Panorama,uv).rgb;
                half cloud=smoothstep(.25,.64,photo.r)*(1-smoothstep(.04,.27,photo.b-photo.r));
                cloud*=smoothstep(.025,.19,t)*lerp(.66,.28,smoothstep(.52,.90,t));
                half3 cloudTint=lerp(half3(.77,.82,.87),half3(1,1,1),saturate(photo.r));
                return half4(lerp(blue,cloudTint,cloud),1);
            }
            ENDCG
        }
    }
    Fallback Off
}

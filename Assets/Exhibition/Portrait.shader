Shader "Pinosaur/Exhibition Portrait"
{
    Properties { _MainTex ("Camera", 2D) = "black" {} _Stamp ("Dino", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Stamp;
            float4 _Flip, _Crop;
            float _Turn;
            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 uv=input.uv;
                float2 p=(uv-.5)*_Crop.xy;
                float s=sin(_Turn), c=cos(_Turn);
                float2 sampleUV=float2(c*p.x-s*p.y,s*p.x+c*p.y)*_Flip.xy+.5;
                fixed3 rgb=tex2D(_MainTex,sampleUV).rgb;
                float2 sticker=(uv-float2(.72,.045))/float2(.235,.435);
                if(all(sticker>=0) && all(sticker<=1)){
                    fixed4 d=tex2D(_Stamp,sticker);rgb=lerp(rgb,d.rgb,d.a);
                }
                return fixed4(rgb,1);
            }
            ENDCG
        }
    }
}

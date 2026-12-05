using UnityEngine;

namespace Freezer.Foundation
{
    // The scanned/modelled body remains intact; this quiet inset instrument
    // makes its reading respond to Unity gravity in either orientation.
    public sealed class SpiritLevelGauge : MonoBehaviour
    {
        readonly Transform[] bubbles=new Transform[2];
        Material bezel,channel,mark,bubbleMaterial;
        float current;
        bool plumb;
        public float ReadingDegrees { get; private set; }
        public bool IsPlumb => plumb;
        public bool Centred => Mathf.Abs(ReadingDegrees)<=.6f;

        static Material GaugeMaterial(string title,Color color,float smoothness)
        {
            var m=new Material(Shader.Find("Standard")){name=title,color=color};
            m.SetFloat("_Glossiness",smoothness);
            return m;
        }
        public void Initialize(Bounds shape)
        {
            bezel=GaugeMaterial("Spirit level gauge bezel",new(.10f,.12f,.10f),.20f);
            channel=GaugeMaterial("Fluorescent spirit fluid",new(.44f,.72f,.055f),.45f);
            mark=GaugeMaterial("Vial centre lines",new(.08f,.11f,.025f),.18f);
            bubbleMaterial=GaugeMaterial("Air in level vial",new(.94f,.98f,.70f),.60f);
            var width=Mathf.Min(.077f,shape.size.x*.14f);
            var height=Mathf.Min(.018f,shape.size.y*.34f);
            for(int side=0;side<2;side++){
                var sign=side==0?1f:-1f;
                var centre=shape.center+Vector3.forward*(sign*(shape.extents.z+.0006f));
                var mount=new GameObject("Working level vial").transform;
                mount.SetParent(transform,false);mount.localPosition=centre;
                if(side!=0)mount.localRotation=Quaternion.Euler(0,180,0);
                var orientation=side==0?1f:-1f;
                Part("Vial frame",PrimitiveType.Cube,Vector3.zero,new(width,height,.0015f),bezel);
                Part("Liquid window",PrimitiveType.Cube,Vector3.forward*.0012f,new(width*.92f,height*.67f,.0014f),channel);
                for(int i=-1;i<=1;i+=2)
                    Part("Calibration line",PrimitiveType.Cube,new(i*.0105f,0,.00225f),new(.0012f,height*.63f,.001f),mark);
                bubbles[side]=Part("Moving air bubble",PrimitiveType.Sphere,Vector3.forward*.0027f,
                    new Vector3(width*.156f,height*.50f,.002f),bubbleMaterial);
                bubbles[side].localPosition+=Vector3.right*orientation*current;
                Transform Part(string name,PrimitiveType shapeType,Vector3 pos,Vector3 dims,Material mat){
                    var part=GameObject.CreatePrimitive(shapeType);part.name=name;
                    part.transform.SetParent(mount,false);part.transform.localPosition=pos;part.transform.localScale=dims;
                    var collider=part.GetComponent<Collider>();if(collider){collider.enabled=false;Destroy(collider);}
                    part.GetComponent<MeshRenderer>().sharedMaterial=mat;
                    return part.transform;
                }
            }
            Update();
        }

        public static float SignedReading(Vector3 longAxis,Vector3 localUp,Vector3 gravityUp,bool checkPlumb)
        {
            float rise=Mathf.Clamp(Vector3.Dot(longAxis,gravityUp),-1f,1f);
            if(!checkPlumb)return Mathf.Asin(rise)*Mathf.Rad2Deg;
            var projected=gravityUp-longAxis*rise;
            float side=Vector3.Dot(localUp,projected);
            if(Mathf.Abs(side)<.0001f)side=Vector3.Dot(Vector3.Cross(longAxis,localUp),projected);
            return Mathf.Acos(Mathf.Abs(rise))*Mathf.Rad2Deg*(side<0?-1f:1f);
        }
        void Update()
        {
            if(!bubbles[0])return;
            var up=Physics.gravity.sqrMagnitude>.0001f?-Physics.gravity.normalized:Vector3.up;
            float vertical=Mathf.Abs(Vector3.Dot(transform.right,up));
            plumb=plumb?vertical>.68f:vertical>.74f;
            ReadingDegrees=SignedReading(transform.right,transform.up,up,plumb);
            // Liquid settles rather than jumping to the end of a vial.
            var target=Mathf.Clamp(ReadingDegrees/14f,-1f,1f)*.024f;
            current=Mathf.Lerp(current,target,1f-Mathf.Exp(-Time.deltaTime*16f));
            for(int i=0;i<2;i++){
                var p=bubbles[i].localPosition;p.x=i==0?current:-current;bubbles[i].localPosition=p;
            }
        }
        void OnDestroy()
        {
            if(bezel)Destroy(bezel);if(channel)Destroy(channel);if(mark)Destroy(mark);if(bubbleMaterial)Destroy(bubbleMaterial);
        }
    }
}
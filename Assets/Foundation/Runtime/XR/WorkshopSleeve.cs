using UnityEngine;

namespace Freezer.Foundation
{
    // Owned by the suit. The sleeve follows the elbow, but its last rings are in the hand's
    // anatomical wrist frame, so twisting a controller cannot expose the model's cut wrist.
    internal sealed class WorkshopSleeve
    {
        const int Sides=20,Rings=8;
        readonly Mesh mesh=new Mesh();
        readonly Vector3[] vertices=new Vector3[Sides*Rings+1],normals=new Vector3[Sides*Rings+1];
        readonly float[] cos=new float[Sides],sin=new float[Sides];

        public WorkshopSleeve(Transform suit,Material canvas,Material knit)
        {
            bool left=suit.Find("Left sleeve and cuff")==null;
            var part=new GameObject(left?"Left sleeve and cuff":"Right sleeve and cuff");
            part.transform.SetParent(suit,false);
            mesh.name=part.name;mesh.MarkDynamic();
            // Circumferential seam at the wrist band uses a distinct matte knit.
            var cloth=new int[3*Sides*6];
            var band=new int[(Rings-1-3)*Sides*6+Sides*3];
            int a=0,b=0;
            for(int r=0;r<Rings-1;r++)for(int i=0;i<Sides;i++)
            {
                int v=r*Sides+i,n=r*Sides+(i+1)%Sides;
                var list=r<3?cloth:band;
                int k=r<3?a:b;
                list[k++]=v;list[k++]=n;list[k++]=v+Sides;
                list[k++]=n;list[k++]=n+Sides;list[k++]=v+Sides;
                if(r<3)a=k;else b=k;
            }
            for(int i=0;i<Sides;i++)
            {
                band[b++]=(Rings-1)*Sides+i;band[b++]=(Rings-1)*Sides+(i+1)%Sides;band[b++]=Sides*Rings;
                float t=i*2*Mathf.PI/Sides;cos[i]=Mathf.Cos(t);sin[i]=Mathf.Sin(t);
            }
            mesh.vertices=vertices;mesh.subMeshCount=2;mesh.SetTriangles(cloth,0);mesh.SetTriangles(band,1);
            part.AddComponent<MeshFilter>().sharedMesh=mesh;
            part.AddComponent<MeshRenderer>().sharedMaterials=new[]{canvas,knit};
        }

        public void Fit(Vector3 elbow,Vector3 wrist,Quaternion hand,float scale)
        {
            Vector3 along=hand*Vector3.forward;
            Vector3 baseWrist=wrist+hand*new Vector3(0,-.004f,0);
            Vector3 cuffBack=baseWrist-along*.034f;
            Vector3 forearm=(cuffBack-elbow).normalized;
            var dorsal=Vector3.ProjectOnPlane(hand*Vector3.up,forearm);
            if(dorsal.sqrMagnitude<.001f)dorsal=Vector3.ProjectOnPlane(hand*Vector3.right,forearm);
            var sleeve=forearm.sqrMagnitude>.5f?Quaternion.LookRotation(forearm,dorsal):hand;
            for(int r=0;r<Rings;r++)
            {
                Vector3 centre;Quaternion frame;float width,height;
                switch(r)
                {
                    case 0:centre=elbow-forearm*.014f;frame=sleeve;width=.057f*scale;height=.053f*scale;break;
                    case 1:centre=Vector3.Lerp(elbow,cuffBack,.24f);frame=sleeve;width=.059f*scale;height=.054f*scale;break;
                    case 2:centre=Vector3.Lerp(elbow,cuffBack,.73f);frame=Quaternion.Slerp(sleeve,hand,.35f);width=.054f*scale;height=.045f*scale;break;
                    case 3:centre=cuffBack;frame=hand;width=.047f;height=.0345f;break;
                    case 4:centre=baseWrist-along*.029f;frame=hand;width=.048f;height=.035f;break;
                    case 5:centre=baseWrist+along*.022f;frame=hand;width=.045f;height=.0325f;break;
                    case 6:centre=baseWrist+along*.031f;frame=hand;width=.0465f;height=.0335f;break;
                    default:centre=baseWrist+along*.033f;frame=hand;width=.028f;height=.019f;break;
                }
                for(int i=0;i<Sides;i++)
                {
                    int v=r*Sides+i;
                    float rib=r>=3 && r<=6 && (i&1)==0?1.015f:1f;
                    vertices[v]=centre+frame*new Vector3(width*cos[i]*rib,height*sin[i]*rib,0);
                    normals[v]=r==7?along:frame*new Vector3(cos[i]/width,sin[i]/height,0).normalized;
                }
            }
            vertices[Sides*Rings]=baseWrist+along*.030f;normals[Sides*Rings]=along;
            mesh.vertices=vertices;mesh.normals=normals;mesh.RecalculateBounds();
        }
    }
}
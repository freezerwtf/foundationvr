using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld : MonoBehaviour
    {
        static readonly Vector3 AngleBracketSize=new(.10f,.10f,.10f);
        const float BracketHalf=.05f, BracketGauge=.0035f, BracketHoleRadius=.008f;
        static readonly Vector3[] BracketHoleCenters={
            new(-.024f,-BracketHalf+BracketGauge,.014f),new(.024f,-BracketHalf+BracketGauge,.014f),
            new(-.024f,.014f,-BracketHalf+BracketGauge),new(.024f,.014f,-BracketHalf+BracketGauge)
        };
        static Vector3 BracketHoleNormal(int i)=>i<2?Vector3.up:Vector3.forward;

        Mesh angleBracketMesh;
        void BuildAngleBracket(Transform root,bool collision)
        {
            if(!angleBracketMesh){
                var vertices=new List<Vector3>();var indices=new List<int>();const int steps=16;
                void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool reverse){
                    int i=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);vertices.Add(d);
                    if(reverse){indices.Add(i);indices.Add(i+2);indices.Add(i+1);indices.Add(i);indices.Add(i+3);indices.Add(i+2);}
                    else {indices.Add(i);indices.Add(i+1);indices.Add(i+2);indices.Add(i);indices.Add(i+2);indices.Add(i+3);}
                }
                for(int hole=0;hole<4;hole++){
                    bool floor=hole<2;float cx=BracketHoleCenters[hole].x, cy=.014f;
                    float left=(hole&1)==0?-BracketHalf:0,right=(hole&1)==0?0:BracketHalf;
                    float bottom=floor?-BracketHalf:-BracketHalf+BracketGauge;
                    Vector3 Point(Vector2 st,float height)=>floor?new(st.x,-BracketHalf+height,st.y):new(st.x,st.y,-BracketHalf+height);
                    Vector2 Outer(Vector2 d){
                        float alongX=Mathf.Abs(d.x)<.0001f?float.PositiveInfinity:(d.x>0?right-cx:left-cx)/d.x;
                        float alongY=Mathf.Abs(d.y)<.0001f?float.PositiveInfinity:(d.y>0?BracketHalf-cy:bottom-cy)/d.y;
                        return new Vector2(cx,cy)+d*Mathf.Min(alongX,alongY);
                    }
                    // Include the four actual rectangle-corner angles so the perimeter stays square.
                    var angles=new List<float>(steps+4);
                    for(int step=0;step<steps;step++)angles.Add(step*2f*Mathf.PI/steps);
                    for(int corner=0;corner<4;corner++){
                        var a=Mathf.Atan2(((corner&2)==0?bottom:BracketHalf)-cy,((corner&1)==0?left:right)-cx);
                        angles.Add(a<0?a+2f*Mathf.PI:a);
                    }
                    angles.Sort();
                    for(int step=0;step<angles.Count;step++){
                        var a=angles[step];var b=angles[(step+1)%angles.Count];
                        var d=new Vector2(Mathf.Cos(a),Mathf.Sin(a));var e=new Vector2(Mathf.Cos(b),Mathf.Sin(b));
                        var oa=Outer(d);var ob=Outer(e);
                        var ia=new Vector2(cx,cy)+d*BracketHoleRadius;var ib=new Vector2(cx,cy)+e*BracketHoleRadius;
                        Quad(Point(ia,BracketGauge),Point(oa,BracketGauge),Point(ob,BracketGauge),Point(ib,BracketGauge),floor);
                        Quad(Point(ia,0),Point(oa,0),Point(ob,0),Point(ib,0),!floor);
                        Quad(Point(ia,0),Point(ia,BracketGauge),Point(ib,BracketGauge),Point(ib,0),!floor);
                        if(!(Mathf.Abs(oa.x)<.00005f && Mathf.Abs(ob.x)<.00005f))
                            Quad(Point(oa,0),Point(oa,BracketGauge),Point(ob,BracketGauge),Point(ob,0),floor);
                    }
                }
                angleBracketMesh=new Mesh{name="Galvanized 90 degree bracket with four clear screw bores"};
                angleBracketMesh.SetVertices(vertices);angleBracketMesh.SetTriangles(indices,0);
                angleBracketMesh.RecalculateNormals();angleBracketMesh.RecalculateBounds();
            }
            var shape=new GameObject("Perforated metal angle");
            shape.transform.SetParent(root,false);
            shape.AddComponent<MeshFilter>().sharedMesh=angleBracketMesh;
            shape.AddComponent<MeshRenderer>().sharedMaterial=steel;
            if(!collision)return;
            // Compound colliders leave all four screw passages open.
            for(int flange=0;flange<2;flange++){
                bool horizontal=flange==0;
                float min=horizontal?-BracketHalf:-BracketHalf+BracketGauge;
                float holeMin=.014f-BracketHoleRadius,holeMax=.014f+BracketHoleRadius;
                Span(-BracketHalf,BracketHalf,min,holeMin);
                Span(-BracketHalf,BracketHalf,holeMax,BracketHalf);
                Span(-BracketHalf,-.024f-BracketHoleRadius,holeMin,holeMax);
                Span(-.024f+BracketHoleRadius,.024f-BracketHoleRadius,holeMin,holeMax);
                Span(.024f+BracketHoleRadius,BracketHalf,holeMin,holeMax);
                void Span(float x0,float x1,float t0,float t1){
                    float x=(x0+x1)*.5f,t=(t0+t1)*.5f,h=-BracketHalf+BracketGauge*.5f;
                    var box=root.gameObject.AddComponent<BoxCollider>();
                    box.center=horizontal?new(x,h,t):new(x,t,h);
                    box.size=horizontal?new(x1-x0,BracketGauge,t1-t0):new(x1-x0,t1-t0,BracketGauge);
                    box.contactOffset=.001f;
                }
            }
        }

        static bool ValidBracketHole(Vector3 point,Vector3 normal)
        {
            for(int i=0;i<BracketHoleCenters.Length;i++)
                if(normal==BracketHoleNormal(i) && (point-BracketHoleCenters[i]).sqrMagnitude<.0015f*.0015f)return true;
            return false;
        }

        // Only place through actual holes when the screw faces the flange, not from the back or at its solid edge.
        bool FindBracketScrewSeat(Vector3 tip,Vector3 outward,out SiteObject bracket,out Vector3 point,out Vector3 normal)
        {
            bracket=null;point=normal=default;float nearest=.023f*.023f;
            foreach(var item in pieces){
                if(!item || item.Stock!=StockKind.AngleBracket || item.MetalCut!=null || item==held || item==leftHeld ||
                    (item.transform.position-tip).sqrMagnitude>.14f*.14f)continue;
                var localTip=item.transform.InverseTransformPoint(tip);
                var localOut=item.transform.InverseTransformDirection(outward);
                for(int i=0;i<BracketHoleCenters.Length;i++){
                    var hole=BracketHoleCenters[i];var axis=BracketHoleNormal(i);
                    if(Vector3.Dot(localOut,axis)<.86f || Vector3.Dot(localTip-hole,axis)<-.006f)continue;
                    float d=(localTip-hole).sqrMagnitude;
                    if(d>=nearest || placedNails.Values.Any(n=>n.Board==item && (n.LocalPoint-hole).sqrMagnitude<.004f*.004f))continue;
                    if(!FindAngleBracketBacking(item.transform.TransformPoint(hole),item.transform.TransformDirection(axis),item))continue;
                    bracket=item;point=hole;normal=axis;nearest=d;
                }
            }
            return bracket;
        }

        SiteObject FindAngleBracketBacking(Vector3 hole,Vector3 outward,SiteObject bracket)
        {
            SiteObject backing=null;
            float best=.0105f;
            var probe=hole-outward*(BracketGauge+.0006f);
            foreach(var board in pieces){
                if(!board || board==bracket || !IsTimberStock(board.Stock) || !board.gameObject.activeInHierarchy || TouchesUncured(board))continue;
                var local=board.transform.InverseTransformPoint(probe);
                var side=board.transform.InverseTransformDirection(outward);
                if(!TryFastenerFace(board.Extents,local,side,out _,out var localNormal,out float rank) ||
                    rank>=best || Vector3.Dot(localNormal,side)<.96f)continue;
                backing=board;best=rank;
            }
            return backing;
        }

        bool BracketMountSurface(Vector3 probe,Vector3 preferred,SiteObject bracket,SiteObject exclude,
                                 out SiteObject item,out Vector3 surface,out Vector3 normal)
        {
            item=null;surface=normal=default;float best=.048f;
            foreach(var board in pieces){
                if(!board || board==bracket || board==exclude || !IsTimberStock(board.Stock) ||
                    !board.gameObject.activeInHierarchy || TouchesUncured(board))continue;
                var p=board.transform.InverseTransformPoint(probe);
                var side=board.transform.InverseTransformDirection(preferred);
                var half=board.Extents*.5f;
                for(int i=0;i<3;i++){
                    if(Mathf.Abs(side[i])<.88f)continue;
                    var face=Vector3.zero;face[i]=Mathf.Sign(side[i]);
                    var on=p;on[i]=half[i]*face[i];
                    int j=(i+1)%3,k=(i+2)%3;
                    if(Mathf.Abs(on[j])>half[j]+.010f || Mathf.Abs(on[k])>half[k]+.010f)continue;
                    float cost=Mathf.Abs(p[i]-on[i])+.022f*(1f-Mathf.Abs(side[i]));
                    if(cost>=best)continue;
                    item=board;surface=board.transform.TransformPoint(on);normal=board.transform.TransformDirection(face);best=cost;
                }
            }
            return item;
        }

        void AssistAngleBracketGrip(SiteObject bracket,ref Vector3 position,ref Quaternion rotation)
        {
            if(CrewGuest || joints.Any(j=>j.A==bracket.Id || j.B==bracket.Id))return;
            AssistSingleBracketFlange(bracket,ref position,ref rotation);
            var baseProbe=new Vector3(0,-BracketHalf,.014f);
            var sideProbe=new Vector3(0,.014f,-BracketHalf);
            if(!BracketMountSurface(position+rotation*baseProbe,rotation*Vector3.up,bracket,null,out var a,out var baseSurface,out var up) ||
               !BracketMountSurface(position+rotation*sideProbe,rotation*Vector3.forward,bracket,a,out var b,out var sideSurface,out var forward) ||
               Mathf.Abs(Vector3.Dot(up,forward))>.10f)return;
            var candidateRotation=Quaternion.LookRotation(forward,up);
            var candidate=position;
            candidate+=up*(Vector3.Dot(baseSurface-candidate-candidateRotation*baseProbe,up)+.0007f);
            candidate+=forward*(Vector3.Dot(sideSurface-candidate-candidateRotation*sideProbe,forward)+.0007f);
            if((candidate-position).sqrMagnitude>.050f*.050f)return;
            var x=candidateRotation*Vector3.right*.024f;
            var floorHole=candidate+candidateRotation*(baseProbe+Vector3.up*BracketGauge);
            var sideHole=candidate+candidateRotation*(sideProbe+Vector3.forward*BracketGauge);
            // A valid corner has at least one supported hole on each leg.
            if(FindAngleBracketBacking(floorHole+x,up,bracket)!=a && FindAngleBracketBacking(floorHole-x,up,bracket)!=a)return;
            if(FindAngleBracketBacking(sideHole+x,forward,bracket)!=b && FindAngleBracketBacking(sideHole-x,forward,bracket)!=b)return;
            position=candidate;rotation=candidateRotation;
        }
    }
}
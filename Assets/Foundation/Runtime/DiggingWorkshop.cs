using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    [Serializable] public struct SurveyCutData
    {
        public int Index, SampleMask;
    }

    public sealed partial class FoundationWorld
    {
        const int MaxEarthworkRecords=20000;
        const float SoilNoiseEpsilon=.000001f;
        const int ShovelCapacity=2;
        const float MaxSingleScoop=.48f;
        const float MaxShovelLoad=ShovelCapacity*MaxSingleScoop;
        const int FullSoilBrush=(1<<25)-1;
        int shovelScoops;
        readonly List<SurveyCutData> surveyCuts=new();
        readonly List<SoilDepositData> soilDeposits=new();
        readonly RaycastHit[] soilProbe=new RaycastHit[24];
        SiteObject digShovel;
        GameObject shovelSoilVisual;
        Mesh shovelSoilMesh;
        bool digArmed,haveDigSample,soilDumpArmed;
        float digPreviousGap,digRaisedY,nextBladeDig,shovelLoad,moundRakeTravel;
        int legacyEarthworkCuts;
        bool earthworkReplay;
        Vector3 digPreviousEdge;

        void ResetShovelStroke()
        {
            digShovel=null;digArmed=haveDigSample=soilDumpArmed=false;moundRakeTravel=0;
        }

        void ResetEarthwork()
        {
            soilDeposits.Clear();surveyCuts.Clear();legacyEarthworkCuts=0;SetShovelLoad(0,0);
        }

        // Subsystems such as concrete and surveying still use their outdoor-only rules.
        static bool OutdoorDigCentre(Vector3 point)=>!(point.z>-.3f && point.z<7.4f && Mathf.Abs(point.x)<4.4f);
        static bool ShovelCrossesSurface(float previousGap,float gap,float drop,float travel,float bladeDown)
        {
            return previousGap>.024f && gap<=.024f && gap>=-.22f && drop>=.105f &&
                   travel<=.32f && bladeDown>=.66f;
        }

        bool SoilCoordinates(Vector3 point,out int x,out int z)
        {
            x=z=0;
            if(!soil || !FinitePoint(point))return false;
            var local=point-groundOrigin;
            if(local.x<0 || local.x>soil.size.x || local.z<0 || local.z>soil.size.z)return false;
            int max=soil.heightmapResolution-1;
            x=Mathf.RoundToInt(local.x*max/soil.size.x);
            z=Mathf.RoundToInt(local.z*max/soil.size.z);
            return true;
        }

        bool SoilSurface(Vector3 probe,float startHeight,float range,SiteObject ignore,out Vector3 hitPoint)
        {
            hitPoint=default;
            int count=Physics.RaycastNonAlloc(new Vector3(probe.x,startHeight,probe.z),Vector3.down,soilProbe,range,
                Physics.DefaultRaycastLayers & ~(1<<5),QueryTriggerInteraction.Ignore);
            if(count>=soilProbe.Length)return false;
            float nearest=float.PositiveInfinity;
            Collider candidate=null;
            for(int i=0;i<count;i++){
                var hit=soilProbe[i];
                if(!hit.collider || hit.collider==walker || hit.distance>=nearest ||
                   (ignore && hit.collider.transform.IsChildOf(ignore.transform)))continue;
                nearest=hit.distance;candidate=hit.collider;hitPoint=hit.point;
            }
            return candidate is TerrainCollider terrainCollider && terrainCollider.terrainData==soil;
        }

        const float LooseMoundHeight=.016f;
        const float MoundReach=.070f;
        static readonly Vector2[] ShovelProbes={new(1,0),new(-1,0),new(0,1),new(0,-1),new(.7071f,.7071f),new(-.7071f,.7071f),new(.7071f,-.7071f),new(-.7071f,-.7071f)};
        float EarthGrade=>groundOrigin.y+soil.size.y*.5f;

        static bool ShovelEntersMound(float previousGap,float gap,float drop,float travel,float bladeDown)
        {
            return previousGap>MoundReach && gap<=MoundReach && gap>=-.20f &&
                   drop>=.043f && travel<=.40f && bladeDown>=.27f;
        }

        static float ShovelMoundRake(float current,float gap,float flatTravel,float frameTravel,float bladeDown)
        {
            if(gap>MoundReach || gap<-.20f || frameTravel>.40f || bladeDown<.23f)return 0;
            return flatTravel>.003f?Mathf.Min(.085f,current+flatTravel):Mathf.Max(0,current-.007f);
        }

        bool FindShovelContact(Vector3 edge,Vector3 prior,SiteObject shovel,out Vector3 surface)
        {
            surface=default;
            // Sample the motion segment as well as its endpoint. A mound can move out from under
            // a slanted blade between two Quest frames even though the blade crossed its shoulder.
            for(int i=0;i<5;i++){
                var p=Vector3.Lerp(edge,prior,i*.16f);
                if(!SoilCoordinates(p,out _,out _) || !OutdoorDigCentre(p))continue;
                float height=SoilElevation(p);
                float slack=height>EarthGrade+LooseMoundHeight?MoundReach:.028f;
                if(p.y-height>slack || p.y-height<-.24f)continue;
                if(SoilSurface(p,height+.29f,.46f,shovel,out surface))return true;
            }
            return false;
        }

        bool FindShovelDumpTarget(Vector3 scoop,SiteObject shovel,out Vector3 target)
        {
            if(!SoilSurface(scoop,scoop.y+.09f,4f,shovel,out target) || !OutdoorDigCentre(target))return false;
            if(target.y<EarthGrade-.025f)return true;
            // A user aiming at the reachable inner lip wants the hole instead of a new ridge.
            float best=EarthGrade-.035f;
            var lip=target;
            foreach(var offset in ShovelProbes){
                var p=lip+new Vector3(offset.x,0,offset.y)*.27f;
                if(!SoilCoordinates(p,out _,out _) || !OutdoorDigCentre(p) || SoilElevation(p)>=best)continue;
                if(!SoilSurface(p,scoop.y+.09f,4f,shovel,out var nearby) || nearby.y>=best)continue;
                best=nearby.y;target=nearby;
            }
            return true;
        }

        bool UpdateShovelStroke(SiteObject shovel)
        {
            if(CrewGuest || !shovel || !shovel.IsTool || shovel.Tool!=ToolKind.Shovel || !soil){
                ResetShovelStroke();return false;
            }
            var model=shovel.GetComponent<BoxCollider>();
            if(!model){ResetShovelStroke();return false;}
            if(digShovel!=shovel){ResetShovelStroke();digShovel=shovel;}
            var edge=shovel.transform.TransformPoint(model.center-Vector3.up*(model.size.y*.48f));
            var scoop=shovel.transform.TransformPoint(model.center+new Vector3(0,-model.size.y*.38f,model.size.z*.24f));
            if(!SoilCoordinates(edge,out _,out _)){digArmed=haveDigSample=false;moundRakeTravel=0;return false;}
            if(shovelLoad>SoilNoiseEpsilon){
                float faceUp=Vector3.Dot(shovel.transform.forward,Vector3.up);
                float clearance=scoop.y-SoilElevation(scoop);
                // Simply lift the blade clear of the cut, then tip. A horizontal carry pose is
                // optional; a release-height latch keeps the dirt from spilling at pickup.
                if(clearance>=.19f && faceUp>=-.15f)soilDumpArmed=true;
                if(soilDumpArmed && faceUp<=-.31f){
                    if(Time.unscaledTime<nextBladeDig || !FindShovelDumpTarget(scoop,shovel,out var target))return false;
                    return DumpShovelAt(target,shovel);
                }
                if(shovelScoops>=ShovelCapacity || faceUp<-.16f)return false;
            }
            float bladeDown=Vector3.Dot(-shovel.transform.up,Vector3.down);
            float height=SoilElevation(edge),gap=edge.y-height;
            bool isMound=height>EarthGrade+LooseMoundHeight;
            float lip=isMound?MoundReach:.024f;
            var prior=digPreviousEdge;
            float travel=haveDigSample?Vector3.Distance(edge,prior):0;
            if(travel>.40f){digArmed=false;haveDigSample=false;}
            float flatTravel=haveDigSample?new Vector2(edge.x-prior.x,edge.z-prior.z).magnitude:0;
            moundRakeTravel=isMound?ShovelMoundRake(moundRakeTravel,gap,flatTravel,travel,bladeDown):0;
            bool rakedMound=moundRakeTravel>=.075f && flatTravel>.003f;
            if(gap>=.083f && gap<=.85f){
                if(!digArmed)digRaisedY=edge.y;else digRaisedY=Mathf.Max(digRaisedY,edge.y);
                digArmed=true;
            }
            bool crossed=digArmed && haveDigSample &&
                (ShovelCrossesSurface(digPreviousGap,gap,digRaisedY-edge.y,travel,bladeDown) ||
                 (isMound && ShovelEntersMound(digPreviousGap,gap,digRaisedY-edge.y,travel,bladeDown)));
            digPreviousGap=gap;digPreviousEdge=edge;haveDigSample=true;
            if(!crossed && !rakedMound){if(gap<=lip || gap>.85f)digArmed=false;return false;}
            digArmed=false;
            if(Time.unscaledTime<nextBladeDig ||
               !FindShovelContact(edge,prior,shovel,out var surface) ||
               !ExcavateAmount(surface,true,false,out var captured))return false;
            moundRakeTravel=0;soilDumpArmed=false;SetShovelLoad(shovelLoad+captured,shovelScoops+1,shovel);
            nextBladeDig=Time.unscaledTime+.14f;Feedback(.26f);return true;
        }

        // The replay brush is deterministic. We clip individual samples at the footprint
        // and terrain edges, so exposed dirt right beside a fixed slab stays usable.
        bool Excavate(Vector3 hit,bool record=true,bool replay=false)=>ExcavateAmount(hit,record,replay,out _);
        bool DumpShovelAt(Vector3 target,SiteObject shovel)
        {
            var deposited=DepositSoil(target,shovelLoad,true);
            if(deposited<=SoilNoiseEpsilon)return false;
            SetShovelLoad(shovelLoad-deposited,shovelScoops,shovel);
            soilDumpArmed=false;digArmed=haveDigSample=false;nextBladeDig=Time.unscaledTime+.14f;
            Feedback(.16f);return true;
        }

        bool ExcavateAmount(Vector3 hit,bool record,bool replay,out float amount,bool legacy=false,int savedMask=FullSoilBrush)
        {
            amount=0;
            if(!SoilCoordinates(hit,out var x,out var z) || !OutdoorDigCentre(hit) || digs.Count>=MaxEarthworkRecords)return false;
            if(!replay && FootingOccupies(hit,.16f))return false;
            DigRectangle? marked=null;
            if(!replay){
                var zones=ActiveDigRectangles();
                foreach(var zone in zones)if(zone.Contains(hit)){marked=zone;break;}
                if(zones.Count>0 && !marked.HasValue){Tell("Dig inside the four stakes, or pack one away.");return false;}
            }
            int actualMask=0;
            int max=soil.heightmapResolution-1, x0=Math.Max(0,x-2), z0=Math.Max(0,z-2);
            int width=Math.Min(max,x+2)-x0+1, depth=Math.Min(max,z+2)-z0+1;
            if(legacy && (width!=5 || depth!=5))return false;
            var h=soil.GetHeights(x0,z0,width,depth);
            float sx=soil.size.x/max,sz=soil.size.z/max;
            for(int i=0;i<depth;i++)for(int j=0;j<width;j++){
                int dx=x0+j-x,dz=z0+i-z;
                if(!legacy && !OutdoorDigCentre(groundOrigin+new Vector3((x0+j)*sx,0,(z0+i)*sz)))continue;
                int bit=1<<((dz+2)*5+dx+2);
                if((savedMask&bit)==0 || (marked.HasValue &&
                    !marked.Value.Contains(groundOrigin+new Vector3((x0+j)*sx,0,(z0+i)*sz))))continue;
                float weight=Mathf.Clamp01(1-Mathf.Sqrt(dx*dx+dz*dz)/2.25f);
                if(weight<=0)continue;
                actualMask|=bit;
                float lowered=Mathf.Max(legacy?.08f:0,h[i,j]-.045f*weight);
                amount+=h[i,j]-lowered;h[i,j]=lowered;
            }
            if(amount<=SoilNoiseEpsilon && !replay){
                if(marked.HasValue && actualMask==0)Tell("Aim nearer the centre of the marked patch.");
                return false;
            }
            if(amount>SoilNoiseEpsilon)SetEarthHeights(x0,z0,h);
            if(record){
                if(replay?savedMask!=FullSoilBrush:marked.HasValue && actualMask!=0)
                    surveyCuts.Add(new SurveyCutData{Index=digs.Count,SampleMask=replay?savedMask:actualMask});
                digs.Add(hit);
                if(!replay){crewRevision++;if(concreteGuideStep==1)concreteGuideStep=2;}
            }
            return true;
        }

        float DepositSoil(Vector3 hit,float amount,bool record)
        {
            if(!float.IsFinite(amount) || amount<=SoilNoiseEpsilon || amount>MaxShovelLoad ||
               !SoilCoordinates(hit,out var x,out var z) || !OutdoorDigCentre(hit) ||
               (record && (soilDeposits.Count>=MaxEarthworkRecords || FootingOccupies(hit,.16f))))return 0;
            int max=soil.heightmapResolution-1, x0=Math.Max(0,x-2), z0=Math.Max(0,z-2);
            int width=Math.Min(max,x+2)-x0+1, depth=Math.Min(max,z+2)-z0+1;
            var h=soil.GetHeights(x0,z0,width,depth);
            float sx=soil.size.x/max,sz=soil.size.z/max,used=0,pileWeight=0;
            var fillCapacity=new float[depth,width];var weight=new float[depth,width];
            float totalRoom=0;
            for(int i=0;i<depth;i++)for(int j=0;j<width;j++){
                int dx=x0+j-x,dz=z0+i-z;
                if(!OutdoorDigCentre(groundOrigin+new Vector3((x0+j)*sx,0,(z0+i)*sz)))continue;
                float influence=Mathf.Clamp01(1-Mathf.Sqrt(dx*dx+dz*dz)/2.25f);
                if(influence<=0)continue;
                fillCapacity[i,j]=Mathf.Max(0,.5f-h[i,j]);totalRoom+=fillCapacity[i,j];
                weight[i,j]=influence;pileWeight+=influence;
            }
            float fill=Mathf.Min(totalRoom,amount);
            if(fill>SoilNoiseEpsilon)for(int i=0;i<depth;i++)for(int j=0;j<width;j++){
                float before=h[i,j];h[i,j]=Mathf.Min(1,before+fill*fillCapacity[i,j]/totalRoom);used+=h[i,j]-before;
            }
            float pile=Mathf.Max(0,amount-used);
            if(pile>SoilNoiseEpsilon && pileWeight>0)for(int i=0;i<depth;i++)for(int j=0;j<width;j++){
                float before=h[i,j];h[i,j]=Mathf.Min(1,before+pile*weight[i,j]/pileWeight);used+=h[i,j]-before;
            }
            if(used<=SoilNoiseEpsilon)return 0;
            SetEarthHeights(x0,z0,h);
            if(record){
                soilDeposits.Add(new SoilDepositData{AfterExcavations=digs.Count,Point=hit,ShovelAmount=amount});
                crewRevision++;
            }
            return Mathf.Min(used,amount);
        }

        void SetEarthHeights(int x0,int z0,float[,] heights)
        {
            if(earthworkReplay)soil.SetHeightsDelayLOD(x0,z0,heights);
            else soil.SetHeights(x0,z0,heights);
        }

        void UseDesktopShovel(Vector3 hit)
        {
            if(shovelScoops>=ShovelCapacity){
                if(DumpShovelAt(hit,held))Tell("Soil tipped.");
                return;
            }
            if(ExcavateAmount(hit,true,false,out var amount)){
                SetShovelLoad(shovelLoad+amount,shovelScoops+1,held);
                Tell(shovelScoops>=ShovelCapacity?"Shovel full. Click terrain to tip both scoops.":"One scoop in the shovel. Click terrain to take another.");
                Feedback(.26f);
            }
        }

        void SetShovelLoad(float value,int scoops,SiteObject shovel=null)
        {
            shovelLoad=Mathf.Clamp(value,0,MaxShovelLoad);
            if(shovelLoad<=SoilNoiseEpsilon){
                shovelLoad=0;shovelScoops=0;
                if(shovelSoilVisual)shovelSoilVisual.SetActive(false);
                return;
            }
            shovelScoops=Mathf.Clamp(scoops,1,ShovelCapacity);
            if(!shovel)shovel=tools.Find(t=>t && t.Tool==ToolKind.Shovel);
            if(!shovel)return;
            if(!shovelSoilVisual || shovelSoilVisual.transform.parent!=shovel.transform){
                if(shovelSoilVisual)Destroy(shovelSoilVisual);
                if(!shovelSoilMesh)shovelSoilMesh=BuildShovelSoilMesh();
                shovelSoilVisual=new GameObject("Soil resting in shovel blade");
                shovelSoilVisual.transform.SetParent(shovel.transform,false);
                shovelSoilVisual.AddComponent<MeshFilter>().sharedMesh=shovelSoilMesh;
                var renderer=shovelSoilVisual.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=dirt;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                var box=shovel.GetComponent<BoxCollider>();
                shovelSoilVisual.transform.localPosition=box?box.center+new Vector3(0,-box.size.y*.365f,box.size.z*.38f):new Vector3(0,-.43f,.028f);
            }
            float fraction=Mathf.Clamp(shovelLoad/.50f,.20f,1f);
            shovelSoilVisual.transform.localScale=new Vector3(Mathf.Lerp(.72f,1,fraction),Mathf.Lerp(.67f,1,fraction),Mathf.Lerp(.42f,1,fraction));
            shovelSoilVisual.SetActive(true);
        }

        static Mesh BuildShovelSoilMesh()
        {
            const int rim=12;
            var vertices=new Vector3[1+rim*2];
            var uvs=new Vector2[vertices.Length];
            var triangles=new List<int>(rim*9);
            vertices[0]=new Vector3(-.013f,.009f,.062f);uvs[0]=new Vector2(.5f,.5f);
            for(int i=0;i<rim;i++){
                float theta=i*Mathf.PI*2/rim;
                float uneven=1f+.08f*Mathf.Sin(i*7.1f);
                Vector3 p=new Vector3(Mathf.Cos(theta)*.090f,Mathf.Sin(theta)*.090f,0)*uneven;
                vertices[1+i]=p*.63f+Vector3.forward*(.035f+.012f*Mathf.Sin(i*4.33f));
                vertices[1+rim+i]=p;
                uvs[1+i]=new Vector2(.5f+vertices[1+i].x*5f,.5f+vertices[1+i].y*5f);
                uvs[1+rim+i]=new Vector2(.5f+p.x*5f,.5f+p.y*5f);
                int next=(i+1)%rim;
                triangles.AddRange(new[]{0,1+i,1+next,1+i,1+rim+i,1+next,1+next,1+rim+i,1+rim+next});
            }
            var mesh=new Mesh{name="Shovel load of earth",vertices=vertices,uv=uvs,triangles=triangles.ToArray()};
            mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }

        static bool ValidEarthwork(WorldData w)
        {
            if(w.EarthworkVersion<0 || w.EarthworkVersion>1 || w.SoilLegacyCuts<0 || w.SoilLegacyCuts>w.Excavations.Count)return false;
            if(!float.IsFinite(w.ShovelLoad) || w.ShovelLoad<0 || w.ShovelLoad>MaxShovelLoad ||
               w.ShovelScoops<0 || w.ShovelScoops>ShovelCapacity || (w.ShovelScoops>0 && w.ShovelLoad<=SoilNoiseEpsilon) ||
               ((w.ShovelScoops==1 || w.ShovelScoops==0) && w.ShovelLoad>MaxSingleScoop))return false;
            if(w.SurveyCuts!=null){
                if(w.SurveyCuts.Count>w.Excavations.Count)return false;
                int previousCut=LegacyEarthworkCount(w)-1;
                foreach(var clip in w.SurveyCuts){
                    if(clip.Index<=previousCut || clip.Index>=w.Excavations.Count ||
                       clip.SampleMask<=0 || clip.SampleMask>FullSoilBrush)return false;
                    previousCut=clip.Index;
                }
            }
            if(w.SoilDeposits==null)return true;
            if(w.SoilDeposits.Count>MaxEarthworkRecords)return false;
            int previous=0;
            foreach(var d in w.SoilDeposits){
                if(d.AfterExcavations<previous || d.AfterExcavations>w.Excavations.Count ||
                   !float.IsFinite(d.ShovelAmount) || d.ShovelAmount<=SoilNoiseEpsilon || d.ShovelAmount>MaxShovelLoad ||
                   !float.IsFinite(d.Point.x) || !float.IsFinite(d.Point.y) || !float.IsFinite(d.Point.z) ||
                   Mathf.Abs(d.Point.x)>40 || d.Point.z< -38 || d.Point.z>42 || !OutdoorDigCentre(d.Point))return false;
                previous=d.AfterExcavations;
            }
            return true;
        }

        void CaptureSurveyEarthwork(WorldData snapshot)
        {
            snapshot.ShovelScoops=shovelScoops;
            snapshot.SurveyCuts=new(surveyCuts);
        }

        bool SurveyEarthworkPrefixMatches(WorldData w)
        {
            int incoming=0;
            if(w.SurveyCuts!=null){
                foreach(var item in w.SurveyCuts){
                    if(item.Index>=digs.Count)break;
                    if(incoming>=surveyCuts.Count || surveyCuts[incoming].Index!=item.Index ||
                       surveyCuts[incoming].SampleMask!=item.SampleMask)return false;
                    incoming++;
                }
            }
            return incoming==surveyCuts.Count;
        }

        static int LegacyEarthworkCount(WorldData w)=>w.EarthworkVersion==0?w.Excavations.Count:w.SoilLegacyCuts;
        void ReplayEarthwork(WorldData w)
        {
            var incoming=w.SoilDeposits;
            int deposit=soilDeposits.Count,nextCut=digs.Count,nextSurvey=surveyCuts.Count;
            bool works=nextCut<w.Excavations.Count || (incoming!=null && deposit<incoming.Count);
            legacyEarthworkCuts=LegacyEarthworkCount(w);
            earthworkReplay=true;
            try{
                while(true){
                    while(incoming!=null && deposit<incoming.Count && incoming[deposit].AfterExcavations==nextCut){
                        var d=incoming[deposit++];
                        DepositSoil(d.Point,d.ShovelAmount,false);
                        soilDeposits.Add(d);
                    }
                    if(nextCut>=w.Excavations.Count)break;
                    int mask=FullSoilBrush;
                    if(w.SurveyCuts!=null && nextSurvey<w.SurveyCuts.Count && w.SurveyCuts[nextSurvey].Index==nextCut)
                        mask=w.SurveyCuts[nextSurvey++].SampleMask;
                    ExcavateAmount(w.Excavations[nextCut],true,true,out _,nextCut<legacyEarthworkCuts,mask);
                    nextCut++;
                }
            }finally{
                earthworkReplay=false;
                if(works)soil.SyncHeightmap();
            }
            SetShovelLoad(w.ShovelLoad,w.ShovelScoops>0?w.ShovelScoops:1);
        }
    }
}

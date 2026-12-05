using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    [Serializable] public struct SurveyCutData
    {
        public int Index, SampleMask;
        public bool DeepScoop;
    }

    public sealed partial class FoundationWorld
    {
        // Unity terrain has a finite physical heightfield. Legacy soil amounts are
        // expressed in the previous 4 m vertical range, independent of terrain depth.
        const float DigTerrainBaseY=-8f,DigTerrainHeight=16f,LegacySoilRange=4f;
        const int MaxEarthworkRecords=20000;
        float SoilScale=>LegacySoilRange/soil.size.y;
        Collider earthworkSlab;
        bool foundEarthworkSlab;

        bool EarthworkExposed(Vector3 point)
        {
            if(!foundEarthworkSlab){
                foundEarthworkSlab=true;
                var floor=GameObject.Find("Concrete slab");
                if(floor)earthworkSlab=floor.GetComponent<Collider>();
            }
            if(FootingOccupies(point,0))return false;
            if(!earthworkSlab || !earthworkSlab.enabled || !earthworkSlab.gameObject.activeInHierarchy)return true;
            var slab=earthworkSlab.bounds;
            return point.x<slab.min.x || point.x>slab.max.x || point.z<slab.min.z || point.z>slab.max.z;
        }

        static bool SavedTerrainPoint(Vector3 point)=>
            float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z) &&
            Mathf.Abs(point.x)<=40 && point.z>=-38 && point.z<=42;
        const float SoilNoiseEpsilon=.000001f;
        const int ShovelCapacity=2;
        const float MaxSingleScoop=.48f;
        const float MaxShovelLoad=ShovelCapacity*MaxSingleScoop;
        const int FullSoilBrush=(1<<25)-1;
        const float GravelScoopLoad=.075f;
        int shovelScoops, shovelGravelScoops;
        readonly List<SurveyCutData> surveyCuts=new();
        readonly List<SoilDepositData> soilDeposits=new();
        readonly RaycastHit[] soilProbe=new RaycastHit[24];
        SiteObject digShovel;
        GameObject shovelSoilVisual;
        Mesh shovelSoilMesh;
        Material shovelGravelMat;
        bool digArmed,haveDigSample,soilDumpArmed;
        float digPreviousGap,digRaisedY,nextBladeDig,shovelLoad,moundRakeTravel;
        int legacyEarthworkCuts, smallSoilScoopsFrom=-1;
        bool earthworkReplay;
        Vector3 digPreviousEdge;

        void ResetShovelStroke()
        {
            digShovel=null;digArmed=haveDigSample=soilDumpArmed=false;moundRakeTravel=0;
        }

        void ResetEarthwork()
        {
            soilDeposits.Clear();surveyCuts.Clear();legacyEarthworkCuts=0;smallSoilScoopsFrom=-1;SetShovelLoad(0,0);ResetBulkBucketMotion();
            foreach(var tool in tools)if(tool)tool.BuriedByEarthwork=false;
            earthworkSettleAt=-1;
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

        bool SoilSurface(Vector3 probe,float startHeight,float range,SiteObject ignore,out Vector3 hitPoint,bool allowCover=false)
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
                var stock=hit.collider.GetComponentInParent<SiteObject>();
                if(stock && (stock.BuriedByEarthwork || (allowCover && (stock.IsTool || stock.Stock!=StockKind.Concrete))))continue;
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
                if(!SoilCoordinates(p,out _,out _) || !EarthworkExposed(p))continue;
                float height=SoilElevation(p);
                float slack=height>EarthGrade+LooseMoundHeight?MoundReach:.028f;
                if(p.y-height>slack || p.y-height<-.24f)continue;
                if(SoilSurface(p,height+.29f,.46f,shovel,out surface,true))return true;
            }
            return false;
        }

        bool FindShovelDumpTarget(Vector3 scoop,SiteObject shovel,out Vector3 target)
        {
            float from=scoop.y+.09f;
            float dropRange=Mathf.Max(.32f,from-groundOrigin.y+.08f);
            if(!SoilSurface(scoop,from,dropRange,shovel,out target,true) || !EarthworkExposed(target))return false;
            if(target.y<EarthGrade-.025f)return true;
            // A user aiming at the reachable inner lip wants the hole instead of a new ridge.
            float best=EarthGrade-.035f;
            var lip=target;
            foreach(var offset in ShovelProbes){
                var p=lip+new Vector3(offset.x,0,offset.y)*.27f;
                if(!SoilCoordinates(p,out _,out _) || !EarthworkExposed(p) || SoilElevation(p)>=best)continue;
                if(!SoilSurface(p,from,dropRange,shovel,out var nearby,true) || nearby.y>=best)continue;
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
                    if(TryLoadWheelbarrow(scoop,shovel))return true;
                    if(Time.unscaledTime<nextBladeDig || !FindShovelDumpTarget(scoop,shovel,out var target))return false;
                    return DumpShovelAt(target,shovel);
                }
                if(shovelScoops>=ShovelCapacity || faceUp<-.16f)return false;
            }
            float bladeDown=Vector3.Dot(-shovel.transform.up,Vector3.down);
            var gravel=LooseGravelAt(edge,.28f);
            float height=gravel?gravel.transform.position.y+GravelPatchSize.y*.5f:SoilElevation(edge);
            float gap=edge.y-height;
            bool isMound=gravel || height>EarthGrade+LooseMoundHeight;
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
            if(Time.unscaledTime<nextBladeDig)return false;
            if(gravel){
                if(!LiftGravel(gravel,shovel))return false;
            }else{
                if(shovelGravelScoops>0 || !FindShovelContact(edge,prior,shovel,out var surface) ||
                   !ExcavateAmount(surface,true,false,out var captured))return false;
                SetShovelLoad(shovelLoad+captured,shovelScoops+1,shovel);
                PlayWorkshopCue(WorkshopCue.SoilScoop,surface);
            }
            moundRakeTravel=0;soilDumpArmed=false;
            nextBladeDig=Time.unscaledTime+.14f;Feedback(.26f);RecordWorkshopPractice("shovel");return true;
        }

        // The replay brush is deterministic. We clip individual samples at the footprint
        // and terrain edges, so exposed dirt right beside a fixed slab stays usable.
        bool Excavate(Vector3 hit,bool record=true,bool replay=false)=>ExcavateAmount(hit,record,replay,out _);
        SiteObject LooseGravelAt(Vector3 point,float verticalReach)
        {
            SiteObject nearest=null;float separation=float.PositiveInfinity;
            foreach(var item in pieces)
            {
                if(!item || item.Stock!=StockKind.GravelPatch || !item.gameObject.activeInHierarchy)continue;
                var d=item.transform.InverseTransformPoint(point);
                if(Mathf.Abs(d.x)>GravelPatchSize.x*.5f+.036f || Mathf.Abs(d.z)>GravelPatchSize.z*.5f+.036f ||
                   Mathf.Abs(d.y)>verticalReach || Mathf.Abs(d.y)>=separation)continue;
                nearest=item;separation=Mathf.Abs(d.y);
            }
            return nearest;
        }

        bool LiftGravel(SiteObject patch,SiteObject shovel)
        {
            if(!patch || shovelScoops>=ShovelCapacity)return false;
            if(shovelScoops>0 && shovelGravelScoops==0){Tell("Tip the soil before scooping gravel.");return false;}
            var point=patch.transform.position;
            if(!pieces.Remove(patch))return false;
            patch.gameObject.SetActive(false);Destroy(patch.gameObject);
            shovelGravelScoops++;
            SetShovelLoad(shovelGravelScoops*GravelScoopLoad,shovelGravelScoops,shovel);
            OnLocalGroundChanged(point,false);crewRevision++;
            PlayWorkshopCue(WorkshopCue.GravelScoop,point);
            return true;
        }

        bool DumpShovelAt(Vector3 target,SiteObject shovel)
        {
            bool gravelDump=shovelGravelScoops>0;
            if(gravelDump){
                if(!TrySpreadGravel(target+Vector3.up*.24f))return false;
                shovelGravelScoops--;
                SetShovelLoad(shovelGravelScoops*GravelScoopLoad,shovelGravelScoops,shovel);
            }else{
                var deposited=DepositSoil(target,shovelLoad,true);
                if(deposited<=SoilNoiseEpsilon)return false;
                SetShovelLoad(shovelLoad-deposited,shovelScoops,shovel);
            }
            soilDumpArmed=false;digArmed=haveDigSample=false;nextBladeDig=Time.unscaledTime+.14f;
            PlayWorkshopCue(gravelDump?WorkshopCue.GravelDump:WorkshopCue.SoilDump,target);
            Feedback(.16f);return true;
        }

        bool ExcavateAmount(Vector3 hit,bool record,bool replay,out float amount,bool legacy=false,int savedMask=FullSoilBrush,bool smallReplay=false,bool deepReplay=false)
        {
            amount=0;
                        if(!SoilCoordinates(hit,out var x,out var z) || digs.Count>=MaxEarthworkRecords ||
               (replay?savedMask==FullSoilBrush && !OutdoorDigCentre(hit):!EarthworkExposed(hit)))return false;

            DigRectangle? marked=null;
            if(!replay){
                var zones=ActiveDigRectangles();
                foreach(var zone in zones)if(zone.Contains(hit)){marked=zone;break;}
                if(zones.Count>0 && !marked.HasValue){Tell("Dig inside the four stakes, or pack one away.");return false;}
            }
            int actualMask=0;
            bool small=!replay || smallReplay,deep=!replay || deepReplay;
            int max=soil.heightmapResolution-1, x0=Math.Max(0,x-2), z0=Math.Max(0,z-2);
            int width=Math.Min(max,x+2)-x0+1, depth=Math.Min(max,z+2)-z0+1;
            if(legacy && (width!=5 || depth!=5))return false;
            var h=soil.GetHeights(x0,z0,width,depth);
            float sx=soil.size.x/max,sz=soil.size.z/max,scale=SoilScale;
            for(int i=0;i<depth;i++)for(int j=0;j<width;j++){
                int dx=x0+j-x,dz=z0+i-z;
                var sample=groundOrigin+new Vector3((x0+j)*sx,0,(z0+i)*sz);
                if(replay?(!legacy && savedMask==FullSoilBrush && !OutdoorDigCentre(sample)):!EarthworkExposed(sample))continue;
                int bit=1<<((dz+2)*5+dx+2);
                if((savedMask&bit)==0 || (marked.HasValue &&
                    !marked.Value.Contains(sample)))continue;
                float weight=Mathf.Clamp01(1-Mathf.Sqrt(dx*dx+dz*dz)/(deep?1.93f:small?1.65f:2.25f));
                if(weight<=0)continue;
                actualMask|=bit;
                // Preserve the floor used by pre-heightfield saves when replaying them;
                // all live cuts use the physical terrain base, not an artificial floor.
                float lowered=CutHeight(h[i,j],weight,small,legacy,scale,deep);

                amount+=(h[i,j]-lowered)/scale;h[i,j]=lowered;
            }
            if(amount<=SoilNoiseEpsilon && !replay){
                if(marked.HasValue && actualMask==0)Tell("Aim nearer the centre of the marked patch.");
                return false;
            }
            if(amount>SoilNoiseEpsilon){
                SetEarthHeights(x0,z0,h);
                if(!replay)OnLocalGroundChanged(hit,false);
            }
            if(record){
                if(replay?(savedMask!=FullSoilBrush || deep):actualMask!=0)
                    surveyCuts.Add(new SurveyCutData{Index=digs.Count,SampleMask=replay?savedMask:actualMask,DeepScoop=deep});
                if(small && smallSoilScoopsFrom<0)smallSoilScoopsFrom=digs.Count;
                digs.Add(hit);
                if(!replay){crewRevision++;if(concreteGuideStep==1)concreteGuideStep=2;}
            }
            return true;
        }

        static float CutHeight(float before,float weight,bool small,bool historical,float scale,bool deep=false)
        {
            float minimum=historical?.5f-(.5f-.08f)*scale:0;
            return Mathf.Max(minimum,before-(deep?.027f:small?.014f:.045f)*weight*scale);
        }
        static float PiledHeight(float before,float amount,float scale)=>Mathf.Min(1,before+amount*scale);

        float DepositSoil(Vector3 hit,float amount,bool record,int savedMask=0)
        {
            if(!float.IsFinite(amount) || amount<=SoilNoiseEpsilon || amount>MaxShovelLoad ||
               !SoilCoordinates(hit,out var x,out var z) || (record?!EarthworkExposed(hit):savedMask==0 && !OutdoorDigCentre(hit)) ||
               (record && soilDeposits.Count>=MaxEarthworkRecords))return 0;
            int max=soil.heightmapResolution-1, x0=Math.Max(0,x-2), z0=Math.Max(0,z-2);
            int width=Math.Min(max,x+2)-x0+1, depth=Math.Min(max,z+2)-z0+1;
            var h=soil.GetHeights(x0,z0,width,depth);
            float sx=soil.size.x/max,sz=soil.size.z/max,scale=SoilScale,used=0,pileWeight=0;
            var fillCapacity=new float[depth,width];var weight=new float[depth,width];
            float totalRoom=0;int actualMask=0;
            for(int i=0;i<depth;i++)for(int j=0;j<width;j++){
                int dx=x0+j-x,dz=z0+i-z;
                var sample=groundOrigin+new Vector3((x0+j)*sx,0,(z0+i)*sz);
                int bit=1<<((dz+2)*5+dx+2);
                if(record?!EarthworkExposed(sample):(savedMask==0?!OutdoorDigCentre(sample):(savedMask&bit)==0))continue;
                float influence=Mathf.Clamp01(1-Mathf.Sqrt(dx*dx+dz*dz)/2.25f);
                if(influence<=0)continue;
                actualMask|=bit;fillCapacity[i,j]=Mathf.Max(0,.5f-h[i,j])/scale;totalRoom+=fillCapacity[i,j];
                weight[i,j]=influence;pileWeight+=influence;
            }
            float fill=Mathf.Min(totalRoom,amount);
            if(fill>SoilNoiseEpsilon)for(int i=0;i<depth;i++)for(int j=0;j<width;j++){
                float before=h[i,j];h[i,j]=PiledHeight(before,fill*fillCapacity[i,j]/totalRoom,scale);used+=(h[i,j]-before)/scale;
            }
            float pile=Mathf.Max(0,amount-used);
            if(pile>SoilNoiseEpsilon && pileWeight>0)for(int i=0;i<depth;i++)for(int j=0;j<width;j++){
                float before=h[i,j];h[i,j]=PiledHeight(before,pile*weight[i,j]/pileWeight,scale);used+=(h[i,j]-before)/scale;
            }
            if(used<=SoilNoiseEpsilon)return 0;
            SetEarthHeights(x0,z0,h);
            if(record){
                soilDeposits.Add(new SoilDepositData{AfterExcavations=digs.Count,Point=hit,ShovelAmount=amount,SampleMask=actualMask});
                OnLocalGroundChanged(hit,true);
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
            if(shovelScoops>=ShovelCapacity || (shovelGravelScoops>0 && !LooseGravelAt(hit,.12f))){
                if(DumpShovelAt(hit,held))Tell("Shovel emptied.");
                return;
            }
            var patch=LooseGravelAt(hit,.12f);
            if(patch){if(LiftGravel(patch,held)){Tell("Gravel in the shovel.");RecordWorkshopPractice("shovel");}return;}
            if(ExcavateAmount(hit,true,false,out var amount)){
                SetShovelLoad(shovelLoad+amount,shovelScoops+1,held);
                PlayWorkshopCue(WorkshopCue.SoilScoop,hit);
                Tell(shovelScoops>=ShovelCapacity?"Shovel full. Click terrain to tip both scoops.":"One scoop in the shovel. Click terrain to take another.");
                Feedback(.26f);RecordWorkshopPractice("shovel");
            }
        }

        void SetShovelLoad(float value,int scoops,SiteObject shovel=null)
        {
            shovelLoad=Mathf.Clamp(value,0,MaxShovelLoad);
            if(shovelLoad<=SoilNoiseEpsilon){
                shovelLoad=0;shovelScoops=0;shovelGravelScoops=0;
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
            var soilRenderer=shovelSoilVisual.GetComponent<MeshRenderer>();
            if(shovelGravelScoops>0 && !shovelGravelMat)shovelGravelMat=Shaded("Loose gravel in shovel",new Color(.49f,.46f,.39f),.04f);
            soilRenderer.sharedMaterial=shovelGravelScoops>0?shovelGravelMat:dirt;
            float fraction=Mathf.Clamp(shovelLoad/.18f,.15f,1f);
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
            if(!ValidSavedSoilCover(w))return false;
            if(w.EarthworkVersion<0 || w.EarthworkVersion>1 || w.SoilLegacyCuts<0 || w.SoilLegacyCuts>w.Excavations.Count ||
               w.SmallSoilScoopsFromPlusOne<0 || w.SmallSoilScoopsFromPlusOne>w.Excavations.Count ||
               (w.SmallSoilScoopsFromPlusOne>0 && w.SmallSoilScoopsFromPlusOne<=LegacyEarthworkCount(w)))return false;
            if(!float.IsFinite(w.ShovelLoad) || w.ShovelLoad<0 || w.ShovelLoad>MaxShovelLoad ||
               w.ShovelScoops<0 || w.ShovelScoops>ShovelCapacity || (w.ShovelScoops>0 && w.ShovelLoad<=SoilNoiseEpsilon) ||
               ((w.ShovelScoops==1 || w.ShovelScoops==0) && w.ShovelLoad>MaxSingleScoop))return false;
            if(w.ShovelGravelScoops<0 || w.ShovelGravelScoops>ShovelCapacity ||
               (w.ShovelGravelScoops>0 && (w.ShovelScoops!=w.ShovelGravelScoops ||
                Mathf.Abs(w.ShovelLoad-w.ShovelGravelScoops*GravelScoopLoad)>SoilNoiseEpsilon)))return false;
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
                   !SavedTerrainPoint(d.Point) || d.SampleMask<0 || d.SampleMask>FullSoilBrush ||
                   (d.SampleMask==0 && !OutdoorDigCentre(d.Point)))return false;
                previous=d.AfterExcavations;
            }
            return true;
        }

        void CaptureSurveyEarthwork(WorldData snapshot)
        {
            snapshot.ShovelScoops=shovelScoops;
            snapshot.ShovelGravelScoops=shovelGravelScoops;
            snapshot.SmallSoilScoopsFromPlusOne=smallSoilScoopsFrom+1;
            snapshot.SurveyCuts=new(surveyCuts);
            SaveSoilCover(snapshot);
        }

        bool SurveyEarthworkPrefixMatches(WorldData w)
        {
            int incoming=0;
            int firstSmall=w.SmallSoilScoopsFromPlusOne-1;
            if(smallSoilScoopsFrom!=firstSmall && (smallSoilScoopsFrom>=0 || (firstSmall>=0 && firstSmall<digs.Count)))return false;
            if(w.SurveyCuts!=null){
                foreach(var item in w.SurveyCuts){
                    if(item.Index>=digs.Count)break;
                    if(incoming>=surveyCuts.Count || surveyCuts[incoming].Index!=item.Index ||
                       surveyCuts[incoming].SampleMask!=item.SampleMask || surveyCuts[incoming].DeepScoop!=item.DeepScoop)return false;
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
                        DepositSoil(d.Point,d.ShovelAmount,false,d.SampleMask);
                        soilDeposits.Add(d);
                    }
                    if(nextCut>=w.Excavations.Count)break;
                    int mask=FullSoilBrush;bool deep=false;
                    if(w.SurveyCuts!=null && nextSurvey<w.SurveyCuts.Count && w.SurveyCuts[nextSurvey].Index==nextCut)
                        {var brush=w.SurveyCuts[nextSurvey++];mask=brush.SampleMask;deep=brush.DeepScoop;}
                    ExcavateAmount(w.Excavations[nextCut],true,true,out _,nextCut<legacyEarthworkCuts,mask,
                        w.SmallSoilScoopsFromPlusOne>0 && nextCut>=w.SmallSoilScoopsFromPlusOne-1,deep);
                    nextCut++;
                }
            }finally{
                earthworkReplay=false;
                if(works)soil.SyncHeightmap();
            }
            if(works)RestoreSoilCover(w);
            shovelGravelScoops=w.ShovelGravelScoops;
            SetShovelLoad(w.ShovelLoad,w.ShovelScoops>0?w.ShovelScoops:1);
        }
    }
}

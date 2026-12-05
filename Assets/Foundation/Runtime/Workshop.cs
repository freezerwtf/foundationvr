using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld : MonoBehaviour
    {
        readonly System.Collections.Generic.List<Light> lamps=new();
        GameObject shutterPanel;
        bool lit=true;
        Material dirt, concrete, wood, steel, brick, red, dark, cream;
        TerrainData soil;
        readonly System.Collections.Generic.Dictionary<string, Material> workshopMaterials = new();
        static Texture2D WorkshopMap(string id, string name) =>
            Resources.Load<Texture2D>("WorkshopModels/" + id + "/" + name);
        Material Surface(string id, Color color, float gloss, float metal, Vector2 tiles)
        {
            if (workshopMaterials.TryGetValue(id, out var cached)) return cached;
            var m = Mat(color, gloss);
            m.name = id.Replace('_',' ');
            m.SetFloat("_Metallic", metal);
            var albedo = WorkshopMap(id, "Albedo");
            if (albedo)
            {
                m.mainTexture = albedo;
                m.mainTextureScale = tiles;
                m.color = Color.white;
            }
            var normal = WorkshopMap(id, "Normal");
            if (normal)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", .78f);
                m.EnableKeyword("_NORMALMAP");
            }
            var metalSmooth = WorkshopMap(id, "MetalSmooth");
            if (metalSmooth)
            {
                m.SetTexture("_MetallicGlossMap", metalSmooth);
                m.SetFloat("_GlossMapScale", 1f);
                m.EnableKeyword("_METALLICGLOSSMAP");
            }
            var ao = WorkshopMap(id, "Occlusion");
            if (ao)
            {
                m.SetTexture("_OcclusionMap", ao);
                m.SetFloat("_OcclusionStrength", .72f);
            }
            workshopMaterials[id] = m;
            return m;
        }

        bool PlaceImported(string id, Transform parent, Vector3 center, Vector3 maxSize, Quaternion rotation,
            out Bounds fitted, bool fitExact=false, bool restOnBase=false)
        {
            fitted = default;
            var asset = Resources.Load<GameObject>("WorkshopModels/" + id + "/Mesh");
            if (!asset) return false;
            var mount = new GameObject(id.Replace('_',' '));
            mount.transform.SetParent(parent, false);
            var item = Instantiate(asset, mount.transform, false);
            item.name = "Licensed source mesh";
            item.transform.localRotation = rotation * item.transform.localRotation;
            var renderers = item.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Destroy(mount); return false;
            }
            // Project each imported renderer's local bounds into model space. This
            // also handles prop part offsets and the native FBX axis correction.
            bool found=false;
            Bounds Measure()
            {
                found=false;Bounds bounds=default;
                foreach(var renderer in renderers)
                {
                    var b=renderer.localBounds;if(b.size.sqrMagnitude<1e-10f)continue;
                    for(int corner=0;corner<8;corner++)
                    {
                        var delta=Vector3.Scale(b.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1));
                        var point=mount.transform.InverseTransformPoint(renderer.transform.TransformPoint(b.center+delta));
                        if(found)bounds.Encapsulate(point);else {bounds=new Bounds(point,Vector3.zero);found=true;}
                    }
                }
                return bounds;
            }
            var shape=Measure();
            if(!found || shape.size.sqrMagnitude<1e-9f){Destroy(mount);return false;}
            // Keep the hand-held pencil aligned with the existing local-Y grip, regardless
            // of which axis the original FBX exporter used for its long dimension.
            if(id=="workshop_pencil" || id=="flathead_screwdriver")
            {
                var pencilSize=shape.size;
                var axis=pencilSize.x>pencilSize.y && pencilSize.x>pencilSize.z?Vector3.right:pencilSize.z>pencilSize.y?Vector3.forward:Vector3.up;
                var required=id=="workshop_pencil"?Vector3.up:Vector3.forward;
                if(axis!=required){item.transform.localRotation=Quaternion.FromToRotation(axis,required)*item.transform.localRotation;shape=Measure();}
                if(!found || shape.size.sqrMagnitude<1e-9f){Destroy(mount);return false;}
            }
            if(id=="drill_01_cordless"){
                if(shape.size.x>shape.size.z){
                    item.transform.localRotation=Quaternion.FromToRotation(Vector3.right,Vector3.forward)*item.transform.localRotation;
                    shape=Measure();
                }
                float band=shape.size.z*.15f;
                Bounds back=default,front=default;int seenBack=0,seenFront=0;
                foreach(var filter in item.GetComponentsInChildren<MeshFilter>(true)){
                    if(!filter.sharedMesh || !filter.sharedMesh.isReadable)continue;
                    foreach(var vertex in filter.sharedMesh.vertices){
                        var p=mount.transform.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                        if(p.z>shape.max.z-band){if(seenFront++==0)front=new Bounds(p,Vector3.zero);else front.Encapsulate(p);}
                        if(p.z<shape.min.z+band){if(seenBack++==0)back=new Bounds(p,Vector3.zero);else back.Encapsulate(p);}
                    }
                }
                if(seenBack>0 && seenFront>0 && back.size.x*back.size.y<front.size.x*front.size.y*.85f){
                    item.transform.localRotation=Quaternion.Euler(0,180,0)*item.transform.localRotation;
                    shape=Measure();
                }
            }
            if(id=="handsaw_wood"){item.transform.localRotation=SawMeshAlignment(item.transform,mount.transform,shape)*item.transform.localRotation;shape=Measure();}
            if(id=="claw_hammer"){item.transform.localRotation=ClawHammerAlignment(item.transform,mount.transform,shape)*item.transform.localRotation;shape=Measure();}
            float f = Mathf.Min(maxSize.x/Mathf.Max(.001f,shape.size.x),
                maxSize.y/Mathf.Max(.001f,shape.size.y),maxSize.z/Mathf.Max(.001f,shape.size.z));
            var scale = fitExact ? new Vector3(maxSize.x/Mathf.Max(.001f,shape.size.x),maxSize.y/Mathf.Max(.001f,shape.size.y),maxSize.z/Mathf.Max(.001f,shape.size.z)) : Vector3.one * f;
            var size=Vector3.Scale(shape.size,scale);
            if(restOnBase)center.y+=size.y*.5f;
            mount.transform.localScale=scale;
            mount.transform.localPosition=center-Vector3.Scale(shape.center,scale);
            fitted=new Bounds(center,size);
            var material = Surface(id,new Color(.45f,.40f,.37f),.34f,.2f,Vector2.one);
            foreach (var renderer in renderers)
            {
                var slots = renderer.sharedMaterials;
                var finish=id=="decorator_brush"?(renderer.name.StartsWith("Beech")?wood:renderer.name.StartsWith("Steel")?steel:dark):
                    id=="plastering_float"?(renderer.name.StartsWith("FloatGrip")||renderer.name.StartsWith("GripBand_")?dark:steel):
                    id=="brick_masonry_trowel"?(renderer.name.Contains("MasonryTimber")?wood:steel):
                    id=="ladder_sectioned_01"?(renderer.name.StartsWith("Feet")?dark:steel):
                    id=="measuring_tape_cc0"?(renderer.name.Contains("Grip")?dark:renderer.name.Contains("Clip")?steel:material):
                    id=="angle_grinder_cc0"?(renderer.name.Contains("Gearbox")?steel:renderer.name.Contains("Switch")?dark:material):material;
                for (int i=0;i<slots.Length;i++) slots[i]=finish;
                if(slots.Length==0)renderer.sharedMaterial=finish;else renderer.sharedMaterials=slots;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            foreach (var collider in mount.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled=false;
                Destroy(collider);
            }
            return true;
        }

        bool ImportedFixture(string id, Vector3 basePosition, Vector3 size, float yaw=0, bool exact=false)
        {
            return PlaceImported(id,null,basePosition,size,Quaternion.Euler(0,yaw,0),out _,exact,true);
        }

        Vector3 groundOrigin = new(-40, DigTerrainBaseY, -38);
        readonly Color White = new(.96f, .97f, .98f);
        Material Mat(Color color, float gloss = .12f)
        {
            var shader = Shader.Find("Standard");
            var m = new Material(shader) { color = color };
            m.SetFloat("_Glossiness", gloss);
            return m;
        }
        GameObject Box(string name, Vector3 p, Vector3 size, Material m, Transform parent = null, bool collider = true)
        {
            var o = GameObject.CreatePrimitive(PrimitiveType.Cube);
            o.name = name;
            if (parent) o.transform.SetParent(parent, false);
            o.transform.localPosition = p;
            o.transform.localScale = size;
            o.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Destroy(o.GetComponent<Collider>());
            return o;
        }
        void Button(string caption, Vector3 p, System.Action action, float width = .52f, float height = .19f, float yaw = 0)
        {
            var o = Box(caption, p, new(width, height, .07f), dark);
            o.transform.rotation=Quaternion.Euler(0,yaw,0);
            var b = o.AddComponent<SiteAction>(); b.Caption = caption; b.Run = action;
            StyleWorkshopButtonUI(o,caption);
        }
        void BuildWorkshop()
        {
            dirt = Mat(new(.32f,.235f,.15f));
            concrete = Surface("concrete_floor_worn_001",new(.43f,.44f,.42f),.16f,0,new Vector2(3.5f,3.5f));
            wood = Surface("plywood",new(.73f,.54f,.33f),.19f,0,Vector2.one);
            wood.color=new(1.12f,1.06f,.95f);wood.SetFloat("_GlossMapScale",.30f);
            steel = Surface("metal_plate",new(.26f,.29f,.30f),.43f,.65f,Vector2.one);
            brick = Mat(new(.53f,.265f,.18f));
            red = Mat(new(.48f,.085f,.065f),.32f);
            dark = Mat(new(.065f,.085f,.098f));
            cream = Mat(new(.91f,.86f,.71f));
            soil = new TerrainData { heightmapResolution = 257, size = new Vector3(80,DigTerrainHeight,80) };
            var heights = new float[257,257];
            for(var z=0;z<257;z++) for(var x=0;x<257;x++) heights[z,x]=.5f;
            soil.SetHeights(0,0,heights);
            var land = Terrain.CreateTerrainGameObject(soil);
            land.name="Diggable dirt"; land.transform.position=groundOrigin;
            var terrain = land.GetComponent<Terrain>();
            var soilMat = new Material(Shader.Find("Nature/Terrain/Standard"));
            var pixels = new Texture2D(32,32);
            for(int y=0;y<32;y++) for(int x=0;x<32;x++)
                pixels.SetPixel(x,y,dirt.color*(.85f + .3f*Mathf.PerlinNoise(x*.37f,y*.33f)));
            pixels.Apply();
            var soilAlbedo = (Resources.Load<Texture2D>("WorkshopScans/ReferenceDrySoil") ?? WorkshopMap("brown_mud_dry","Albedo"));
            var soilNormal = WorkshopMap("brown_mud_dry","Normal");
            soil.terrainLayers = new[] { new TerrainLayer
            {
                diffuseTexture = soilAlbedo ? soilAlbedo : pixels,
                normalMapTexture = soilNormal,
                normalScale = .40f,
                tileSize = new Vector2(1.85f,1.85f)
            } };
            if (soilAlbedo) Destroy(pixels);
            terrain.materialTemplate=soilMat; terrain.heightmapPixelError=8;
            if(soilAlbedo)PaintWorkshopGrass(soil,soilAlbedo,soilNormal);
            BuildGarageInterior();
            BuildReferenceOutdoor();
        }

        Mesh timberBeamMesh;
        MaterialPropertyBlock timberUV;
        Material OsbMaterial()=>Surface("oriented_strand_board",new Color(.64f,.47f,.28f),.14f,0,Vector2.one);
        void FitStockGrain(GameObject shape,Vector3 size,string stockId)
        {
            var filter=shape.GetComponent<MeshFilter>();
            if(!timberBeamMesh)
            {
                // Keep one shared mesh for every loose or cut piece. On the top
                // and long sides, U follows local X (the construction length).
                timberBeamMesh=Instantiate(filter.sharedMesh);
                timberBeamMesh.name="Timber, longitudinal grain";
                var points=timberBeamMesh.vertices;
                var normals=timberBeamMesh.normals;
                var uv=new Vector2[points.Length];
                for(int i=0;i<points.Length;i++)
                {
                    var p=points[i]+Vector3.one*.5f;
                    uv[i]=Mathf.Abs(normals[i].x)>.7f ? new(p.z*.095f,p.y):
                        new(p.x,Mathf.Abs(normals[i].y)>.7f?p.z:p.y);
                }
                timberBeamMesh.uv=uv;timberBeamMesh.RecalculateTangents();
            }
            filter.sharedMesh=timberBeamMesh;
            // Stock IDs survive splitting, saving and network synchronization.
            uint seed=0;
            foreach(char c in stockId)seed=unchecked(31u*seed+c);
            timberUV??=new MaterialPropertyBlock();
            timberUV.SetVector("_MainTex_ST",new Vector4(size.x*.73f,Mathf.Max(size.y,size.z)*.73f,
                (seed&255)/256f,((seed>>8)&255)/256f));
            shape.GetComponent<MeshRenderer>().SetPropertyBlock(timberUV);
        }

        static readonly ToolKind[] PaletteToolKinds={ToolKind.Hammer,ToolKind.Pencil,ToolKind.HandSaw,ToolKind.Shovel,ToolKind.Trowel,ToolKind.Drill,ToolKind.UtilityKnife,ToolKind.Welder,ToolKind.Screwdriver,ToolKind.Paintbrush,ToolKind.BrickTrowel,ToolKind.PlasteringFloat,ToolKind.Eraser,ToolKind.MeasuringTape,ToolKind.AngleGrinder,ToolKind.SpiritLevel};
        static bool ToolVisualSpec(ToolKind kind,out string model,out Vector3 center,out Vector3 dimensions,out Vector3 angles)
        {
            model = null;
            center=Vector3.zero;dimensions=Vector3.one;angles=Vector3.zero;
            switch(kind)
            {
                case ToolKind.Pencil:
                    model="workshop_pencil"; center=Vector3.zero; dimensions=new(.035f,.20f,.035f); break;
                case ToolKind.ConcreteBucket:
                    model="concrete_bucket"; center=Vector3.zero; dimensions=new(.30f,.25f,.30f); break;
                case ToolKind.UtilityKnife:
                    model="utility_knife"; center=Vector3.zero; dimensions=new(.18f,.06f,.04f); break;
                case ToolKind.Hammer:
                    model="claw_hammer"; center=new(0,.058f,0);
                    dimensions=new(.155f,.331f,.045f); break;
                case ToolKind.HandSaw:
                    model="handsaw_wood"; center=new(.057f,0,0);
                    dimensions=new(.55f,.18f,.058f); angles=new(0,-90,0); break;
                case ToolKind.Shovel:
                    model="rusted_spade_01"; center=new(0,0,0);
                    dimensions=new(.27f,1.19f,.075f); break;
                case ToolKind.BrickTrowel:
                    model="brick_masonry_trowel";center=new(0,.005f,.030f);
                    dimensions=new(.155f,.12f,.31f);break;
                case ToolKind.Trowel:
                    model="trowel_01"; center=new(0,.004f,.014f);
                    dimensions=new(.18f,.095f,.33f); break;
                case ToolKind.PlasteringFloat:
                    model="plastering_float"; center=new(0,.011f,.026f);dimensions=new(.135f,.095f,.28f);break;
                case ToolKind.MeasuringTape:
                    model="measuring_tape_cc0";center=Vector3.zero;dimensions=new(.065f,.084f,.084f);break;
                case ToolKind.AngleGrinder:
                    model="angle_grinder_cc0";center=new(0,.022f,.060f);dimensions=new(.070f,.079f,.316f);break;
                case ToolKind.SpiritLevel:
                    model="spirit_level";dimensions=new(.602f,.059f,.032f);break;
                case ToolKind.Eraser:
                    model="workshop_eraser"; dimensions=new(.056f,.022f,.045f);break;
                case ToolKind.Screwdriver:
                    model="flathead_screwdriver";center=new(0,0,.070f);dimensions=new(.065f,.065f,.263f);break;
                case ToolKind.Paintbrush:
                    model="decorator_brush";center=new(0,0,.061f);dimensions=new(.064f,.030f,.261f);break;
                case ToolKind.Welder:
                    model="weld_handpiece";center=new(0,-.008f,.078f);dimensions=new(.145f,.115f,.415f);break;
                case ToolKind.NailGun:
                    model="compact_nailer_oga"; center=new(0,.035f,.020f);dimensions=new(.11f,.255f,.306f);break;
                case ToolKind.Drill:
                    model="drill_01_cordless"; center=new(0,.037f,.025f);
                    dimensions=new(.115f,.27f,.29f); break;
            }
            return model != null;
        }

        const int ToolsPerPlayer=2, TotalPaletteToolSlots=4;
        static string PaletteToolId(ToolKind kind,int slot)=>slot==0?"palette-tool:"+kind:"palette-tool:"+kind+":"+slot;
        SiteObject PaletteToolAt(ToolKind kind,int slot,bool build=false)
        {
            if(slot<0 || slot>=TotalPaletteToolSlots)return null;
            string id=PaletteToolId(kind,slot);
            var found=tools.FirstOrDefault(t=>t && t.PaletteManaged && t.Id==id);
            if(!found && build && slot>0 && PaletteToolKinds.Contains(kind)){
                BuildPaletteTool(kind,new Vector3(0,-50,0),slot);
                found=tools.FirstOrDefault(t=>t && t.PaletteManaged && t.Id==id);
            }
            return found;
        }
        int AvailablePaletteSlot(ToolKind kind,bool guest)
        {
            int from=guest?ToolsPerPlayer:0;
            for(int slot=from;slot<from+ToolsPerPlayer;slot++){
                var item=PaletteToolAt(kind,slot);
                if(!item || !item.gameObject.activeSelf)return slot;
            }
            return -1;
        }
        int PaletteSlotOf(SiteObject item)
        {
            for(int slot=0;slot<TotalPaletteToolSlots;slot++)if(item.Id==PaletteToolId(item.Tool,slot))return slot;
            return -1;
        }
        void BuildPaletteTool(ToolKind kind,Vector3 home,int slot=0)
        {
            if(!ToolVisualSpec(kind,out var model,out var center,out var size,out var angles) || !Resources.Load<GameObject>("WorkshopModels/"+model+"/Mesh"))return;
            int previous=tools.Count;BuildTool(kind,home,true);
            if(tools.Count!=previous+1)return;
            var tool=tools[previous];tool.PaletteManaged=true;tool.Id=PaletteToolId(kind,slot);tool.gameObject.SetActive(false);
            // Portable tools are real inventory objects; the board has no duplicate meshes.

        }
        static void FindPencilTip(SiteObject tool,Bounds bounds)
        {
            var root=tool.transform;
            float band=Mathf.Max(.0008f,bounds.size.y*.025f);
            float highRadius=0,lowRadius=0;
            int highCount=0,lowCount=0;
            Vector3 high=Vector3.zero,low=Vector3.zero;
            foreach(var filter in tool.GetComponentsInChildren<MeshFilter>(true)){
                var mesh=filter.sharedMesh;if(!mesh || !mesh.isReadable)continue;
                foreach(var vertex in mesh.vertices){
                    var p=root.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                    float dx=p.x-bounds.center.x,dz=p.z-bounds.center.z;
                    float radius=dx*dx+dz*dz;
                    if(p.y>bounds.max.y-band){highCount++;high+=p;highRadius=Mathf.Max(highRadius,radius);}
                    if(p.y<bounds.min.y+band){lowCount++;low+=p;lowRadius=Mathf.Max(lowRadius,radius);}
                }
            }
            if(highCount==0 || lowCount==0 || Mathf.Min(highRadius,lowRadius)>=Mathf.Max(highRadius,lowRadius)*.60f)return;
            bool highTip=highRadius<lowRadius;
            tool.PencilTip=highTip?high/highCount:low/lowCount;
            tool.PencilAxis=highTip?Vector3.up:Vector3.down;
            tool.HasPencilTip=true;
        }

        static void FindScrewdriverTip(SiteObject tool,Bounds bounds)
        {
            float band=Mathf.Max(.001f,bounds.size.z*.045f);
            Vector3 low=Vector3.zero,high=Vector3.zero;
            int minCount=0,maxCount=0;
            float minRadius=0,maxRadius=0;
            foreach(var filter in tool.GetComponentsInChildren<MeshFilter>(true)){
                var mesh=filter.sharedMesh;if(!mesh || !mesh.isReadable)continue;
                foreach(var local in mesh.vertices){
                    var p=tool.transform.InverseTransformPoint(filter.transform.TransformPoint(local));
                    float dx=p.x-bounds.center.x,dy=p.y-bounds.center.y;
                    float radius=dx*dx+dy*dy;
                    if(p.z<bounds.min.z+band){low+=p;minCount++;minRadius=Mathf.Max(minRadius,radius);}
                    if(p.z>bounds.max.z-band){high+=p;maxCount++;maxRadius=Mathf.Max(maxRadius,radius);}
                }
            }
            if(minCount<1 || maxCount<1 || Mathf.Min(minRadius,maxRadius)>=Mathf.Max(minRadius,maxRadius)*.82f)return;
            bool atFront=maxRadius<minRadius;
            tool.ScrewdriverTip=atFront?high/maxCount:low/minCount;
            tool.ScrewdriverAxis=atFront?Vector3.forward:Vector3.back;
            tool.HasScrewdriverTip=true;
        }

        void BuildTool(ToolKind kind, Vector3 p, bool sourcedOnly=false)
        {
            var o=new GameObject(kind.ToString()); o.transform.position=p;
            var t=o.AddComponent<SiteObject>(); t.IsTool=true; t.Tool=kind;
            t.HomePosition=p; t.HomeRotation=Quaternion.identity;
            ToolVisualSpec(kind,out var model,out var center,out var dimensions,out var angles);
            if (model != null && PlaceImported(model,o.transform,center,dimensions,Quaternion.Euler(angles),out var fitted))
            {
                var box=o.AddComponent<BoxCollider>();
                box.center=fitted.center;
                box.size=Vector3.Max(fitted.size,new Vector3(.035f,.035f,.035f));
                if(kind==ToolKind.Pencil)FindPencilTip(t,fitted);
                if(kind==ToolKind.Hammer)ConfigureClawHammer(t,fitted);
                if(kind==ToolKind.SpiritLevel)o.AddComponent<SpiritLevelGauge>().Initialize(fitted);
                t.HasGripLocal=true;
                t.GripLocal=kind switch{
                    ToolKind.Hammer=>FindToolMarker(t,"FoundationHammerGrip")?.localPosition??new Vector3(0,fitted.min.y+fitted.size.y*.23f,0),
                    ToolKind.HandSaw=>SawHandlePoint(t,box),
                    ToolKind.Drill=>new Vector3(fitted.center.x,fitted.min.y+fitted.size.y*.30f,fitted.min.z+fitted.size.z*.31f),
                    ToolKind.Shovel=>new Vector3(fitted.center.x,fitted.min.y+fitted.size.y*.75f,fitted.center.z),
                    ToolKind.Paintbrush or ToolKind.Welder=>new Vector3(fitted.center.x,fitted.center.y,fitted.min.z+fitted.size.z*.25f),
                    ToolKind.BrickTrowel=>new Vector3(fitted.center.x,fitted.max.y-fitted.size.y*.15f,fitted.center.z),
                    ToolKind.Trowel=>new Vector3(fitted.center.x,fitted.max.y-fitted.size.y*.20f,fitted.min.z+fitted.size.z*.25f),
                    ToolKind.SpiritLevel=>fitted.center+Vector3.left*(fitted.size.x*.26f),
                    ToolKind.PlasteringFloat=>new Vector3(fitted.center.x,fitted.max.y-fitted.size.y*.18f,fitted.center.z),
                    _=>fitted.center
                };
                if(kind==ToolKind.UtilityKnife){
                    var point=new GameObject("FoundationWorkingTip").transform;
                    point.SetParent(o.transform,false);
                    point.localPosition=new Vector3(fitted.max.x,fitted.center.y,fitted.center.z);
                    t.WorkingTip=point;
                }
                if(kind==ToolKind.BrickTrowel){
                    var point=new GameObject("FoundationWorkingTip").transform;
                    point.SetParent(o.transform,false);
                    point.localPosition=new Vector3(fitted.center.x,fitted.min.y+.002f,fitted.max.z-.011f);
                    t.WorkingTip=point;
                }
                ConfigureToolSwitch(t,fitted);
                if(kind==ToolKind.AngleGrinder)ConfigureExpandedGrinder(t,fitted);
                if(kind==ToolKind.Drill){
                    var point=new GameObject("FoundationWorkingTip").transform;
                    point.SetParent(o.transform,false);
                    var end=Vector3.zero;int count=0;float band=fitted.size.z*.052f;
                    foreach(var mf in o.GetComponentsInChildren<MeshFilter>(true)){
                        if(!mf.sharedMesh || !mf.sharedMesh.isReadable)continue;
                        foreach(var vertex in mf.sharedMesh.vertices){
                            var drillVertex=o.transform.InverseTransformPoint(mf.transform.TransformPoint(vertex));
                            if(drillVertex.z<fitted.max.z-band)continue;
                            end+=drillVertex;count++;
                        }
                    }
                    if(count>0)end/=count;else end=new Vector3(fitted.center.x,fitted.center.y+fitted.extents.y*.55f,fitted.max.z);
                    point.localPosition=new Vector3(end.x,end.y,fitted.max.z+.018f);
                    t.WorkingTip=point;
                }
                if(kind==ToolKind.Screwdriver)FindScrewdriverTip(t,fitted);
                if(kind==ToolKind.Welder || kind==ToolKind.Paintbrush)t.WorkingTip=System.Array.Find(o.GetComponentsInChildren<Transform>(true),tr=>tr.name=="FoundationWorkingTip");
                t.Body=o.AddComponent<Rigidbody>(); t.Body.isKinematic=true;
                tools.Add(t);
                return;
            }
            // Never put fabricated pencil or utility knife geometry in the player's hand.
            if(sourcedOnly || kind==ToolKind.UtilityKnife || kind==ToolKind.Pencil){Destroy(o);return;}
            // Geometry fallback for an editable project that hasn't restored its asset pack.
            void Part(string n,Vector3 offset,Vector3 size,Material m) => Box(n,offset,size,m,o.transform);
            switch(kind)
            {
                case ToolKind.Hammer:
                    Part("Ash handle",Vector3.zero,new(.033f,.25f,.028f),wood);
                    Part("Hammer head",new(0,.14f,0),new(.18f,.055f,.065f),steel); break;
                case ToolKind.Pencil:
                    Part("Carpenter pencil",Vector3.zero,new(.025f,.19f,.015f),red);
                    Part("Graphite",new(0,.104f,0),new(.012f,.025f,.009f),dark); break;
                case ToolKind.HandSaw:
                    Part("Handle",new(-.16f,0,0),new(.105f,.14f,.043f),wood);
                    Part("Blade",new(.05f,-.01f,0),new(.35f,.08f,.012f),steel); break;
                case ToolKind.Shovel:
                    Part("Long wooden shaft",Vector3.zero,new(.04f,.96f,.04f),wood);
                    Part("Spade",new(0,-.53f,0),new(.25f,.29f,.055f),steel);
                    Part("Top grip",new(0,.52f,0),new(.16f,.06f,.09f),dark); break;
                case ToolKind.Welder:
                    Part("Handle",Vector3.zero,new(.11f,.11f,.045f),red);
                    Part("Nozzle",new(0,.046f,.075f),new(.035f,.035f,.12f),steel); break;
                case ToolKind.NailGun:
                    Part("Framing tool body",new(0,.075f,0),new(.13f,.11f,.20f),red);
                    Part("Grip",new(0,-.026f,-.055f),new(.064f,.14f,.064f),dark);
                    Part("Fastener magazine",new(0,-.10f,.046f),new(.060f,.045f,.235f),steel);
                    Part("Nose",new(0,.070f,.13f),new(.06f,.064f,.061f),steel); break;
                case ToolKind.ConcreteBucket:
                    Part("Builder bucket",Vector3.zero,new(.23f,.25f,.23f),red);
                    Part("Grip",Vector3.up*.15f,new(.18f,.028f,.028f),steel); break;
                case ToolKind.Trowel:
                    Part("Grip",Vector3.back*.10f,new(.055f,.052f,.13f),wood);
                    Part("Blade",Vector3.forward*.075f,new(.16f,.02f,.23f),steel); break;
                default:
                    Part("Body",Vector3.up*.045f,new(.095f,.075f,.18f),red);
                    Part("Grip",Vector3.down*.03f,new(.065f,.14f,.075f),dark);
                    Part("Bit",Vector3.forward*.124f+Vector3.up*.04f,new(.020f,.020f,.092f),steel); break;
            }
            t.Body=o.AddComponent<Rigidbody>(); t.Body.isKinematic=true;
            tools.Add(t);
        }
    }
}


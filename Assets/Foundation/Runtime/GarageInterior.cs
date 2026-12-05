using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        Material paint, enamel, iron, brass, porcelain, cement, liner, millwork, benchTimber, paper, lampLens, oxide;
        Light portalDaylight;
        const float PortalDaylightMax=1.02f;
        static readonly Vector2[] StripLayout={new(-2.08f,2.05f),new(2.08f,2.05f),new(-2.08f,5.10f),new(2.08f,5.10f)};
        Transform shutterPull,shutterPullOutside,shutterStrap,shutterStrapOutside; bool shutterGripLeft,shutterGripRight,desktopShutterGrip; float shutterGripStart,shutterGripTravel,shutterTravel,shutterGripPitch;
        Material Shaded(string name,Color color,float gloss=.13f)
        {
            var finish=Mat(color,gloss);
            finish.name=name;return finish;
        }

        void BuildGarageInterior()
        {
            paint=Surface("concrete_block_wall_03",new(.90f,.88f,.83f),.06f,0,Vector2.one*.67f);
            paint.SetFloat("_BumpScale",.32f);
            enamel=new Material(paint){name="Mineral green enamel",color=new(.43f,.59f,.58f)};
            cement=new Material(concrete){name="Steel-trowelled slab",mainTextureScale=new(.43f,.43f),color=new(1.39f,1.43f,1.46f)};
            cement.SetFloat("_GlossMapScale",.18f);cement.SetFloat("_BumpScale",.42f);
            iron=Shaded("Graphite steel",new(.23f,.26f,.265f),.14f);
            brass=Shaded("Ochre safety paint",new(.87f,.55f,.205f));
            oxide=Shaded("Oxide red primer",new(.58f,.25f,.15f));
            porcelain=Shaded("Pale enamel",new(.76f,.78f,.71f));
            paper=Shaded("Buff docket paper",new(.85f,.80f,.66f));
            liner=Surface("rusty_metal_shutter",new(.41f,.48f,.46f),.13f,.18f,new(.48f,.64f));
            liner.SetFloat("_GlossMapScale",.35f);liner.color=new(.92f,.98f,1.04f);
            millwork=new Material(wood){name="Cut timber",color=new(1.13f,1.07f,.95f),mainTextureScale=new(.66f,.66f)};
            benchTimber=new Material(millwork){name="Cut timber",color=new(.94f,.79f,.61f)};
            lampLens=Shaded("Opal light cover",new(.84f,.84f,.73f),.04f);
            lampLens.EnableKeyword("_EMISSION");SetGaragePracticalLights(lit);

            var clayPhoto=Resources.Load<Texture2D>("WorkshopScans/ClayBrick");
            if(clayPhoto){brick.mainTexture=clayPhoto;brick.color=Color.white;brick.SetFloat("_Glossiness",.09f);}
            selectedShedActive=TryBuildSelectedShed();
            exactGarageActive=!selectedShedActive && TryBuildExactGarage();
            LightGarage();
            if(selectedShedActive)BuildSelectedShedSwitch();
            else if(exactGarageActive)BuildActiveShutter();
            else {
                BuildGarageShell();
                BuildFabricationBenches();
                BuildStores();
            }

            if(!selectedShedActive)BuildWorkshopSwitchgear();

            BuildGaragePaletteTool(ToolKind.Hammer,new(-1.17f,1.60f,6.46f));
            BuildGaragePaletteTool(ToolKind.Pencil,new(-.85f,1.55f,6.45f));
            BuildGaragePaletteTool(ToolKind.HandSaw,new(-.20f,1.64f,6.43f));
            BuildGaragePaletteTool(ToolKind.Drill,new(.70f,1.21f,6.32f));
            BuildGaragePaletteTool(ToolKind.Welder,new(-2.35f,1.21f,6.20f));
            BuildGaragePaletteTool(ToolKind.Trowel,new(1.42f,1.19f,6.32f));
            BuildGaragePaletteTool(ToolKind.BrickTrowel,new(1.32f,1.19f,6.32f));
            BuildGaragePaletteTool(ToolKind.PlasteringFloat,new(1.18f,1.20f,6.28f));
            BuildGaragePaletteTool(ToolKind.Eraser,new(-.74f,1.21f,6.30f));
            BuildGaragePaletteTool(ToolKind.Shovel,new(-3.10f,.72f,1.42f));


            // All layouts share the same hidden tool inventory.
            BuildGaragePaletteTool(ToolKind.UtilityKnife,new(.95f,1.22f,6.28f));
            BuildGaragePaletteTool(ToolKind.Screwdriver,new(1.18f,1.20f,6.40f));
            BuildGaragePaletteTool(ToolKind.SpiritLevel,new(1.05f,1.20f,6.23f));
            BuildGaragePaletteTool(ToolKind.Paintbrush,new(1.43f,1.20f,6.40f));
            BuildGaragePaletteTool(ToolKind.MeasuringTape,new(.15f,1.21f,6.32f));
            BuildGaragePaletteTool(ToolKind.AngleGrinder,new(.42f,1.21f,6.32f));
        }
        void LightGarage()
        {
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new(.68f,.72f,.78f);
            RenderSettings.ambientEquatorColor=new(.54f,.55f,.56f);
            RenderSettings.ambientGroundColor=new(.43f,.40f,.37f);
            RenderSettings.reflectionIntensity=.24f;
            var skyPhoto=Resources.Load<Texture2D>("WorkshopScans/WorkshopSky");
            var photoShader=Resources.Load<Shader>("WorkshopScans/WorkshopPhotoSky");
            var shader=Shader.Find("Skybox/Procedural");
            if(skyPhoto && photoShader && photoShader.isSupported){
                var photoSky=new Material(photoShader){name="Photographic site sky"};
                photoSky.SetTexture("_Panorama",skyPhoto);photoSky.SetFloat("_Yaw",.73f);
                RenderSettings.skybox=photoSky;
            }
            else if(shader)
            {
                var sky=new Material(shader);
                sky.SetColor("_SkyTint",new Color(.55f,.61f,.66f));sky.SetFloat("_Exposure",.92f);
                RenderSettings.skybox=sky;
            }
            var sun=new GameObject("Daylight through workshop glazing").AddComponent<Light>();
            sun.type=LightType.Directional;sun.color=new(1f,.96f,.90f);sun.intensity=.98f;
            sun.transform.rotation=Quaternion.Euler(51,41,0);
            sun.shadows=LightShadows.Hard;sun.shadowStrength=.42f;sun.shadowBias=.075f;
            RenderSettings.sun=sun;
            // Treat the open garage front as one broad, cool source. It occupies
            // the existing second pixel-light slot and has no extra shadow pass.
            portalDaylight=new GameObject("Open shutter daylight").AddComponent<Light>();
            portalDaylight.type=LightType.Spot;portalDaylight.shadows=LightShadows.None;
            portalDaylight.renderMode=LightRenderMode.ForcePixel;portalDaylight.color=new(.87f,.94f,1f);
            portalDaylight.range=10.2f;portalDaylight.spotAngle=95f;portalDaylight.innerSpotAngle=58f;
            portalDaylight.transform.SetPositionAndRotation(new(0,2.23f,-1.18f),Quaternion.Euler(10,0,0));
            UpdatePortalDaylight();
            var fillPositions=selectedShedActive?SelectedShedLightAnchors():exactGarageActive?
                new[]{new Vector2(-1.356f,3.345f),new Vector2(1.865f,2.102f)}:StripLayout;
            foreach(var location in fillPositions){
                var lamp=new GameObject("Bench strip bounce").AddComponent<Light>();
                lamp.type=LightType.Point;lamp.transform.position=new(location.x,selectedShedActive?2.23f:2.79f,location.y);
                lamp.color=exactGarageActive?new Color(1f,.984f,.951f):new Color(1f,.96f,.89f);lamp.intensity=exactGarageActive?1.53f:1.34f;lamp.range=5.1f;
                lamp.renderMode=LightRenderMode.ForceVertex;lamp.shadows=LightShadows.None;lamps.Add(lamp);
            }
            SetGaragePracticalLights(lit);
        }

        static float PortalIntensity(float shutter)
        {
            float open=1f-Mathf.Clamp01(shutter);
            return PortalDaylightMax*open*open;
        }
        void UpdatePortalDaylight()
        {
            if(!portalDaylight)return;
            portalDaylight.intensity=PortalIntensity(shutterTravel);
            portalDaylight.enabled=portalDaylight.intensity>.001f;
        }
        void SetGaragePracticalLights(bool enabled)
        {
            lit=enabled;
            foreach(var lamp in lamps)if(lamp)lamp.enabled=enabled;
            if(lampLens)lampLens.SetColor("_EmissionColor",enabled?new Color(1.4f,1.36f,1.24f):Color.black);
            if(exactGarageLamp)exactGarageLamp.SetColor("_EmissionColor",enabled?exactGarageLampOn:Color.black);
        }

        static readonly Vector3 SawFencePoint=new(-2.94f,1.20f,5.96f);

        void BuildGarageShell()
        {
            var bay=new GarageFabrication("Single garage");
            void Panel(Material m,Vector3 p,Vector3 size,string collision=null)
            {
                bay.Part(m,p,size);
                if(collision!=null)bay.Solid(p,size,collision);
            }
            var ceiling=Shaded("Painted ceiling",new(.75f,.74f,.69f),.04f);
            Panel(cement,new(0,.06f,3.60f),new(8.40f,.12f,7.50f),"Concrete slab");
            Panel(paint,new(0,1.70f,7.18f),new(8.42f,3.16f,.2f),"Rear masonry");
            foreach(float x in new[]{-4.15f,4.15f})
            {
                Panel(paint,new(x,1.70f,3.62f),new(.21f,3.16f,7.22f),"Garage side wall");
                Panel(iron,new(x*.969f,1.49f,.12f),new(.075f,2.73f,.10f));
                Panel(porcelain,new(x*.969f,2.84f,1.12f),new(.065f,.068f,2.10f));
                for(int j=0;j<3;j++)Panel(iron,new(x*.97f,2.99f,.42f+j*.70f),new(.036f,.27f,.035f));
            }
            Panel(ceiling,new(0,3.28f,3.58f),new(8.55f,.15f,7.64f),"Flat roof");
            // Exposed structural members add depth without adding collider/raycast cost.
            for(int n=0;n<7;n++){
                float z=.72f+n*.97f;
                Panel(millwork,new(0,3.075f,z),new(8.08f,.205f,.138f));
                foreach(float side in new[]{-1f,1f})Panel(iron,new(side*3.97f,3.045f,z),new(.17f,.115f,.21f));
            }
            foreach(float x in new[]{-3.96f,3.96f})Panel(millwork,new(x,2.995f,3.62f),new(.158f,.154f,7.20f));
            Panel(paint,new(0,3.06f,.12f),new(8.46f,.31f,.23f),"Door lintel");
            // Masonry returns size the shutter to a single on-site working bay.
            // The original slab and stock pickup lane remain directly accessible.
            foreach(float side in new[]{-1f,1f})
            {
                Panel(paint,new(side*3.62f,1.52f,.125f),new(1.04f,2.82f,.25f),"Front portal pier");
                Panel(iron,new(side*3.08f,1.46f,.075f),new(.065f,2.68f,.10f));
            }
            var galvanized=Shaded("Galvanized door",new(.53f,.55f,.55f),.19f);
            for(int n=0;n<6;n++)Panel(galvanized,new(0,2.66f+n*.051f,.075f),new(6.12f,.046f,.117f));
            Panel(iron,new(0,2.635f,.075f),new(6.13f,.029f,.13f));
            foreach(var strip in StripLayout){
                Panel(iron,new(strip.x,3.18f,strip.y),new(1.79f,.06f,.144f));
                Panel(lampLens,new(strip.x,3.14f,strip.y),new(1.68f,.035f,.105f));
            }
            Panel(iron,new(0,.121f,.12f),new(8.05f,.002f,.026f));
            Panel(dark,new(0,.1207f,3.65f),new(8.04f,.001f,.006f));
            bay.Finish();
            BuildActiveShutter();
        }

        void BuildActiveShutter()
        {
            shutterPanel=Box("Roller shutter panel",new(0,1.38f,.15f),new(6.13f,2.70f,.106f),liner);
            shutterPanel.SetActive(false);
            // Pull strap remains reachable from either side when the door is raised.
            shutterStrap=Box("Shutter pull strap",new(-2.91f,2.04f,.25f),new(.035f,1.05f,.035f),iron).transform;
            shutterPull=Box("Shutter pull handle",new(-2.91f,1.48f,.25f),new(.22f,.075f,.08f),iron).transform;
            shutterStrapOutside=Box("Outer shutter pull strap",new(-2.91f,2.04f,.04f),new(.035f,1.05f,.035f),iron).transform;
            shutterPullOutside=Box("Outer shutter pull handle",new(-2.91f,1.48f,.04f),new(.22f,.075f,.08f),iron).transform;
        }

        bool TryShutterGrip(bool left,Transform hand,RaycastHit? target=null)
        {
            if(CrewGuest || !shutterPull || !shutterPullOutside || !hand)return false;
            bool near=(hand.position-shutterPull.position).sqrMagnitude<=.18f*.18f ||
                (hand.position-shutterPullOutside.position).sqrMagnitude<=.18f*.18f;
            bool aimed=!hardwareXR && target.HasValue && (target.Value.collider.transform==shutterPull || target.Value.collider.transform==shutterPullOutside);
            if(!near && !aimed)return false;
            if(shutterGripLeft || shutterGripRight)return true;
            shutterGripLeft=left;shutterGripRight=!left;desktopShutterGrip=aimed && !near;
            shutterGripStart=hand.position.y;shutterGripTravel=shutterTravel;
            shutterGripPitch=selectedShedActive?eyes.eulerAngles.y:eyes.eulerAngles.x;
            if(selectedShedActive)selectedShedHandStart=SelectedShedHandleAngle(hand.position);
            return true;
        }
        void SetShutterTravel(float travel)
        {
            shutterTravel=Mathf.Clamp01(travel);
            UpdatePortalDaylight();
            if(selectedShedActive){ApplySelectedShedTravel(shutterTravel);return;}
            float top=exactGarageActive?2.85f:2.73f;
            float height=(exactGarageActive?2.73f:2.70f)*shutterTravel;
            shutterPanel.SetActive(height>.002f);
            shutterPanel.transform.localScale=new Vector3(exactGarageActive?6.99f:6.13f,Mathf.Max(.002f,height),.106f);
            shutterPanel.transform.position=new Vector3(0,top-height*.5f,.15f);
            var inside=shutterPull.position;inside.y=1.48f-.80f*shutterTravel;shutterPull.position=inside;
            var outside=shutterPullOutside.position;outside.y=inside.y;shutterPullOutside.position=outside;
            float length=2.565f-inside.y;
            void MoveStrap(Transform strap){
                var position=strap.position;position.y=(2.565f+inside.y)*.5f;strap.position=position;
                strap.localScale=new Vector3(.035f,length,.035f);
            }
            MoveStrap(shutterStrap);MoveStrap(shutterStrapOutside);
        }
        void UpdateShutterGrip(Transform hand)
        {
            if(!hand)return;
            if(selectedShedActive){UpdateSelectedShedHandle(hand);return;}
            float movement=desktopShutterGrip ? -Mathf.DeltaAngle(shutterGripPitch,eyes.eulerAngles.x)*.02f : hand.position.y-shutterGripStart;
            float next=Mathf.Clamp01(shutterGripTravel-movement/.80f);
            if(next>shutterTravel && ((Mathf.Abs(eyes.position.x)<3.05f && Mathf.Abs(eyes.position.z-.15f)<.6f) ||
                (hasPose && Mathf.Abs(peerHead.x)<3.05f && Mathf.Abs(peerHead.z-.15f)<.6f))){Tell("Move away from the doorway.");return;}
            if(Mathf.Abs(next-shutterTravel)<.001f)return;
            SetShutterTravel(next);crewRevision++;
        }
        void EndShutterGrip(bool left)
        {
            if(left)shutterGripLeft=false;else shutterGripRight=false;
            if(!shutterGripLeft && !shutterGripRight)desktopShutterGrip=false;
        }

        void BuildFabricationBenches()
        {
            var fit=new GarageFabrication("Joinery bench, drawers and fabrication table");
            void P(Material m,float x,float y,float z,float w,float h,float d)=>fit.Part(m,new(x,y,z),new(w,h,d));
            ImportedFixture("painted_wooden_table",new(.03f,.12f,6.39f),new(3.64f,.94f,.36f),180,true);
            for(int j=0;j<2;j++)P(benchTimber,.03f,1.082f,6.30f+j*.18f,3.68f,.046f,.18f);
            fit.Solid(new(.03f,1.065f,6.39f),new(3.68f,.08f,.36f));
            foreach(float x in new[]{-1.59f,1.65f})fit.Solid(new(x,.58f,6.39f),new(.12f,.92f,.32f));
            // Keep the wall bench shallow and match the reference's open left shelves
            // and right-hand stack of drawers, rather than a three-column solid block.
            P(benchTimber,.96f,.653f,6.39f,1.17f,.84f,.315f);
            fit.Solid(new(.96f,.65f,6.39f),new(1.17f,.84f,.315f));
            for(int row=0;row<3;row++){
                float y=.372f+row*.257f;
                P(millwork,.96f,y,6.219f,1.105f,.240f,.038f);
                P(iron,.96f,y+.039f,6.190f,.21f,.022f,.041f);
            }
            foreach(float level in new[]{.306f,.649f})
                P(benchTimber,-.625f,level,6.39f,1.97f,.044f,.34f);
            P(benchTimber,.35f,.603f,6.39f,.047f,.82f,.34f);
            ImportedFixture("plastic_container",new(-1.13f,.671f,6.39f),new(.67f,.23f,.29f),180);
            ImportedFixture("plastic_container",new(-.33f,.671f,6.39f),new(.58f,.22f,.27f),180);
            ImportedFixture("plastic_container",new(-.79f,.328f,6.39f),new(.70f,.28f,.29f),180);
            ImportedFixture("metal_toolbox",new(1.08f,1.105f,6.43f),new(.47f,.31f,.31f),180);
            ImportedFixture("bench_vice_01",new(-1.45f,1.105f,6.25f),new(.45f,.32f,.39f),180);
            var board=Shaded("Oil tempered perforated board",new(.49f,.329f,.19f),.06f);
            P(benchTimber,.02f,1.82f,6.72f,3.64f,1.26f,.14f);
            P(board,.02f,1.82f,6.63f,3.56f,1.19f,.055f);
            for(int row=0;row<14;row++)for(int col=0;col<43;col++)
                fit.FrontPlate(dark,new(-1.70f+col*.082f,1.277f+row*.083f,6.601f),.010f,.012f);
            foreach(float x in new[]{-1.23f,-1.11f,-.87f,-.83f,-.38f,-.02f})
            {
                float y=x< -1.0f?1.93f:x<-.65f?1.62f:1.86f;
                P(porcelain,x,y,6.536f,.013f,.016f,.137f);
                P(porcelain,x,y+.02f,6.473f,.013f,.045f,.013f);
            }
            P(millwork,-.47f,2.25f,6.573f,1.91f,.069f,.023f);
            for(int i=0;i<=90;i++)fit.FrontPlate(iron,new(-1.36f+i*.02f,2.231f,6.56f),.003f,i%5==0?.039f:.019f);
            P(iron,.98f,1.95f,6.545f,1.19f,.05f,.05f);
            PlaceImported("combination_wrench",null,new(.65f,1.83f,6.511f),new(.073f,.32f,.055f),Quaternion.Euler(90,0,-5),out _);
            PlaceImported("tongue_groove_pliers",null,new(.99f,1.84f,6.508f),new(.096f,.245f,.057f),Quaternion.Euler(90,0,4),out _);



            ImportedFixture("painted_wooden_table",new(-2.91f,.12f,6.13f),new(1.72f,.985f,.95f),180,true);
            fit.Solid(new(-2.91f,1.06f,6.13f),new(1.72f,.09f,.95f));






            var cartPosition=new Vector3(-3.48f,.124f,5.23f);
            if(ImportedFixture("weld_station_cart",cartPosition,new(.54f,1.23f,.44f),10)){
                fit.Solid(cartPosition+Vector3.up*.28f,new(.53f,.56f,.435f),"Welding cart footprint");
            }
            // The open mechanic's chest rides on a drawer cabinet and four casters.
            P(red,-3.47f,.457f,4.46f,.81f,.55f,.55f);
            for(int j=0;j<3;j++)
            {
                P(red,-3.47f,.31f+j*.154f,4.168f,.76f,.139f,.03f);
                P(iron,-3.47f,.359f+j*.154f,4.147f,.66f,.021f,.024f);
            }
            foreach(float dx in new[]{-.31f,.31f})foreach(float dz in new[]{-.18f,.18f})
                P(dark,-3.47f+dx,.17f,4.46f+dz,.085f,.10f,.082f);
            fit.Solid(new(-3.47f,.70f,4.46f),new(.81f,1.13f,.55f));
            ImportedFixture("metal_tool_chest",new(-3.47f,.733f,4.46f),new(.79f,.55f,.54f),180);
            ImportedFixture("industrial_storage_cart",new(-3.42f,.125f,2.12f),new(.91f,.98f,1.22f),90);
            fit.Solid(new(-3.42f,.61f,2.12f),new(.86f,.96f,1.16f));
            // Flush functional controls sit on a drawer fascia. Docket, tutorial
            // and save slots also remain available through the held menu.
            fit.Finish();
        }

        void BuildStores()
        {
            var stores=new GarageFabrication("Stock and masonry stores");
            void P(Material m,float x,float y,float z,float w,float h,float d)=>stores.Part(m,new(x,y,z),new(w,h,d));
            for(int rack=0;rack<2;rack++)
            {
                float z=rack==0?2.02f:4.18f;
                // Steel side shelving runs along the wall, leaving a clear sightline
                // from the entry and room in front of each source for a stock order.
                bool hasShelf=ImportedFixture("steel_frame_shelves_01",new(3.51f,.123f,z),new(.81f,1.79f,1.78f),90,true);
                if(!hasShelf)
                {
                    foreach(float x in new[]{3.14f,3.87f})foreach(float dz in new[]{-.855f,.855f})P(iron,x,1.01f,z+dz,.045f,1.78f,.045f);
                    for(int i=0;i<5;i++)P(iron,3.51f,.238f+i*.385f,z,.81f,.035f,1.78f);
                }
                stores.Solid(new(3.51f,.999f,z),new(.81f,1.75f,1.78f));
                // Positioned on the five shelf levels (shelf dimensions investigated
                // in the asset fit). Exposed sawn end-grain and hollow steel sections
                // are different silhouettes even at a distance.
                for(int level=0;level<4;level++)
                {
                    // Source board tops are 0.133, 0.639, 1.145 and 1.651 m in a 2.1405 m FBX.
                    float y=hasShelf ? .235f+level*.423f : .2555f+level*.385f;
                    float stockLength=level==1?.60f:level==2?1.20f:1.60f;
                    if(rack==0)
                    {
                        for(int course=0;course<2+(level%2);course++)
                        for(int n=0;n<3;n++)
                            P(millwork,3.29f+n*.20f,y+.0345f+course*.069f,z+(n-1)*.029f,.176f,.069f,stockLength);
                    }
                    else for(int n=0;n<4-level%2;n++)
                    {
                        float x=3.25f+n*.161f;
                        P(iron,x,y+.032f,z,.09f,.064f,stockLength);
                        P(dark,x,y+.032f,z-stockLength*.5f,.069f,.044f,.002f);
                    }
                }
                if(rack==0)
                {
                    ImportedFixture("plastic_container",new(3.52f,1.905f,z-.33f),new(.45f,.30f,.49f),95);
                    ImportedFixture("plastic_container",new(3.52f,1.905f,z+.24f),new(.41f,.28f,.46f),82);
                }
                else ImportedFixture("cement_bag",new(3.53f,1.905f,z),new(.43f,.20f,.68f),92);
            }
            const float bx=3.16f,bz=5.94f;
            P(millwork,bx,.172f,bz,1.13f,.078f,.79f);
            foreach(float offset in new[]{-.43f,0,.43f})P(millwork,bx+offset,.237f,bz,.092f,.065f,.76f);
            P(millwork,bx,.291f,bz,1.12f,.05f,.78f);
            for(int row=0;row<6;row++)for(int z=0;z<4;z++)for(int x=0;x<4;x++)
            {
                var centre=new Vector3(bx-.39f+x*.237f+(row%2)*.032f,.35f+row*.073f,bz-.215f+z*.143f);
                var size=new Vector3(.23f,.069f,.136f);
                if(row==5)stores.Detail(brick,PerforatedBrickMesh(),centre,size);
                else stores.Part(brick,centre,size);
            }
            stores.Solid(new(bx,.45f,bz),new(1.10f,.66f,.78f));
            ImportedFixture("cement_bag",new(bx,.748f,bz),new(.68f,.19f,.41f),12);
            // Sheets are stocked low against the right wall, clear of the walking aisle.
            for(int i=0;i<3;i++)P(porcelain,3.94f-i*.025f,.78f,.75f,.018f,1.30f,.74f);
            stores.Finish();
        }

        Mesh perforatedBrickMesh;
        void ApplyPerforatedBrickVisual(GameObject shape,Vector3 _) {
            if(shape && shape.TryGetComponent<MeshFilter>(out var filter))filter.sharedMesh=PerforatedBrickMesh();
        }

        // Three open cores, including the inside walls. One unit mesh shared by all loose bricks.
        // Keep the conservative single box collider so stacking and multiplayer stay deterministic.
        Mesh PerforatedBrickMesh()
        {
            if(perforatedBrickMesh)return perforatedBrickMesh;
            float[] xs={-.5f,-.37f,-.20f,-.085f,.085f,.20f,.37f,.5f}, zs={-.5f,-.23f,.23f,.5f};
            var vertices=new System.Collections.Generic.List<Vector3>(176);
            var colors=new System.Collections.Generic.List<Color32>(176);
            var uv=new System.Collections.Generic.List<Vector2>(176);
            var indices=new System.Collections.Generic.List<int>(264);
            bool Solid(int x,int z)=>x>=0&&x<7&&z>=0&&z<3&&!(z==1&&(x==1||x==3||x==5));
            void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int axis,bool core=false){
                int q=vertices.Count;
                foreach(var p in new[]{a,b,c,d}){
                    vertices.Add(p);
                    uv.Add(axis==1?new(p.x+.5f,p.z+.5f):axis==0?new(p.z+.5f,p.y+.5f):new(p.x+.5f,p.y+.5f));
                    colors.Add(core?new Color32(120,120,120,255):new Color32(255,255,255,255));
                }
                indices.Add(q);indices.Add(q+1);indices.Add(q+2);indices.Add(q);indices.Add(q+2);indices.Add(q+3);
            }
            for(int z=0;z<3;z++)for(int x=0;x<7;x++){
                if(!Solid(x,z))continue;
                float l=xs[x],r=xs[x+1],f=zs[z],b=zs[z+1],lo=-.5f,hi=.5f;
                Vector3 lf0=new(l,lo,f),rf0=new(r,lo,f),lb0=new(l,lo,b),rb0=new(r,lo,b);
                Vector3 lf1=new(l,hi,f),rf1=new(r,hi,f),lb1=new(l,hi,b),rb1=new(r,hi,b);
                Face(lf1,lb1,rb1,rf1,1);Face(lf0,rf0,rb0,lb0,1);
                if(!Solid(x-1,z))Face(lf0,lb0,lb1,lf1,0,x>0);
                if(!Solid(x+1,z))Face(rb0,rf0,rf1,rb1,0,x<6);
                if(!Solid(x,z-1))Face(rf0,lf0,lf1,rf1,2,z>0);
                if(!Solid(x,z+1))Face(lb0,rb0,rb1,lb1,2,z<2);
            }
            var mesh=new Mesh{name="Three-core clay brick"};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetColors(colors);mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            return perforatedBrickMesh=mesh;
        }

        void OpenPhysicalOrders()
        {
            if(!workMenu || (hardwareXR && !poseReady))return;
            CloseSupply();
            menuTab=PlayerPrefs.HasKey(HeightPref)?5:4;
            workMenu.gameObject.SetActive(true);
            PlaceMenuUI();DrawMenuPage();
        }

        void BuildWorkshopSwitchgear()
        {
            var switches=new GarageFabrication("Door motor and switchgear");
            float wallX=exactGarageActive?-3.05f:-3.59f;
            var at=new Vector3(wallX,1.36f,.337f);
            switches.Part(enamel,at,new(.48f,.57f,.16f));
            switches.Part(iron,at+new Vector3(0,0,.115f),new(.39f,.49f,.12f));
            switches.Strut(iron,new(wallX,1.62f,.306f),new(wallX,2.93f,.306f),.035f,.036f);
            switches.Strut(iron,new(wallX,2.93f,.306f),new(wallX,2.93f,.20f),.035f,.036f);
            var lightSwitch=Box("Light switch",new(wallX,1.465f,.515f),new(.12f,.12f,.04f),porcelain);
            var lightAction=lightSwitch.AddComponent<SiteAction>();lightAction.Caption="Lights";
            lightAction.Run=()=>{SetGaragePracticalLights(!lit);crewRevision++;};
            switches.Finish();
        }
    }
}


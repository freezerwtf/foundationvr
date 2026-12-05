
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const string PlusQuickPrefs="Foundation.plusQuick.v1";
        const int QuickFavoriteLimit=18, QuickRecentLimit=16, QuickPresetLimit=8, QuickPaletteLimit=12, QuickLoadoutLimit=8;
        const int QuickPageSize=4, QuickSaveLimit=30_000;
        static readonly string[] QuickMaterialKeys={
            "plank","steel-profile","brick","plasterboard","retired-cement","nail","retired-water","screw",
            "gravel","stake","sheet-steel","paint","softwood-stud","hardwood-post","steel-strip","mixing-plaster",
            "plywood","mortar","angle-bracket","cinder-block","metal-pipe","ladder","hinge"
        };
        static readonly string[] QuickTabTitles={"Favourites","Recent","Palettes","Loadouts"};
        readonly RaycastHit[] quickSpawnHits=new RaycastHit[32];
        [Serializable] sealed class QuickSelection
        {
            public string Key="";
            public int Variant;
            public bool Tool;
        }
        [Serializable] sealed class QuickPreset
        {
            public string Name="";
            public List<QuickSelection> Entries=new();
        }
        [Serializable] sealed class PlusQuickSettings
        {
            public int Schema=1;
            public List<QuickSelection> Favourites=new(), Recent=new();
            public List<QuickPreset> Palettes=new(), Loadouts=new();
            public string AutoLoadout="";
        }
        PlusQuickSettings quickSettings,guestQuickSettings;
        const int SharedQuickGuideTab=4;
        static readonly int[] SharedQuickGuides={1,3,4,5,8,9};
        int quickGuestGuideIndex;
        bool UsingSharedQuickData=>CrewGuest && HasRemoteWorkshopMaterialAccess && !HasFoundationPremium;
        bool quickDrawerOpen,quickRecentTools,quickTyping,quickLowercase=true;
        int quickTab,quickPage;
        string quickPresetName="",quickSelectedPreset="";
        Text quickNameField;

        static bool SameQuickSelection(QuickSelection a,QuickSelection b)=>a!=null && b!=null &&
            a.Tool==b.Tool && a.Key==b.Key && a.Variant==b.Variant;
        static readonly string[] QuickPlusStockKeys={"heavy-timber-beam","thick-plywood-panel","wide-steel-billet"};
        static QuickSelection QuickMaterial(int kind,int variant)
            =>IsPlusWorkshopStock(kind)?new QuickSelection{Key=QuickPlusStockKeys[kind-FirstPlusWorkshopStock],Variant=variant}:
                kind>=0 && kind<QuickMaterialKeys.Length?new QuickSelection{Key=QuickMaterialKeys[kind],Variant=variant}:null;
        static QuickSelection QuickTool(ToolKind tool)=>new(){Tool=true,Key=tool.ToString()};
        static bool DecodeQuickSelection(QuickSelection item,out ToolKind tool,out int kind)
        {
            tool=default;kind=-1;
            if(item==null || string.IsNullOrEmpty(item.Key) || item.Key.Length>32)return false;
            if(item.Tool)return item.Variant==0 && Enum.TryParse(item.Key,false,out tool) &&
                tool.ToString()==item.Key && PaletteToolKinds.Contains(tool);
            int plus=Array.IndexOf(QuickPlusStockKeys,item.Key);
            kind=plus>=0?FirstPlusWorkshopStock+plus:Array.IndexOf(QuickMaterialKeys,item.Key);
            return kind>=0 && item.Variant>=0 && item.Variant<SpawnOptionCount(kind);
        }
        static List<QuickSelection> CleanQuickSelections(IEnumerable<QuickSelection> source,int limit,bool? tools=null)
        {
            var clean=new List<QuickSelection>();
            if(source==null || limit<=0)return clean;
            foreach(var item in source){
                if(!DecodeQuickSelection(item,out _,out _) || (tools.HasValue && item.Tool!=tools.Value) ||
                   clean.Any(x=>SameQuickSelection(x,item)))continue;
                clean.Add(item);
                if(clean.Count==limit)break;
            }
            return clean;
        }
        static List<QuickPreset> CleanQuickPresets(IEnumerable<QuickPreset> source,bool tools)
        {
            var result=new List<QuickPreset>();
            if(source==null)return result;
            foreach(var old in source){
                if(old==null)continue;
                var name=CleanWorldName(old.Name);
                if(name.Length==0 || result.Any(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase)))continue;
                var clean=CleanQuickSelections(old.Entries,tools?QuickLoadoutLimit:QuickPaletteLimit,tools);
                if(clean.Count==0)continue;
                result.Add(new QuickPreset{Name=name,Entries=clean});
                if(result.Count==QuickPresetLimit)break;
            }
            return result;
        }
        static void SanitizeQuickSettings(PlusQuickSettings settings)
        {
            settings.Favourites=CleanQuickSelections(settings.Favourites,QuickFavoriteLimit);
            settings.Recent=CleanQuickSelections(settings.Recent,QuickRecentLimit*2);
            ClampQuickHistory(settings.Recent);
            settings.Palettes=CleanQuickPresets(settings.Palettes,false);
            settings.Loadouts=CleanQuickPresets(settings.Loadouts,true);
            settings.AutoLoadout=settings.Loadouts.Find(p=>p.Name==settings.AutoLoadout)?.Name??"";
        }
        PlusQuickSettings FoundationQuickData()
        {
            if(UsingSharedQuickData)return guestQuickSettings??=new PlusQuickSettings();
            if(quickSettings!=null)return quickSettings;
            var raw=PlayerPrefs.GetString(PlusQuickPrefs,"");
            try{if(raw.Length>0 && raw.Length<=QuickSaveLimit)quickSettings=JsonUtility.FromJson<PlusQuickSettings>(raw);}
            catch(ArgumentException){}
            if(quickSettings==null || quickSettings.Schema!=1)quickSettings=new();
            SanitizeQuickSettings(quickSettings);
            return quickSettings;
        }
        void WriteFoundationQuickData()
        {
            if(UsingSharedQuickData || !HasFoundationPremium || quickSettings==null)return;
            var json=JsonUtility.ToJson(quickSettings);
            if(json.Length>QuickSaveLimit)return;
            PlayerPrefs.SetString(PlusQuickPrefs,json);PlayerPrefs.Save();
        }
        static bool TouchQuickHistory(List<QuickSelection> history,QuickSelection item)
        {
            if(!DecodeQuickSelection(item,out _,out _) || (history.Count>0 && SameQuickSelection(history[0],item)))return false;
            history.RemoveAll(old=>SameQuickSelection(old,item));
            history.Insert(0,item);
            ClampQuickHistory(history);
            return true;
        }
        static void ClampQuickHistory(List<QuickSelection> history)
        {
            int tools=0,materials=0;
            history.RemoveAll(old=>old.Tool?++tools>QuickRecentLimit:++materials>QuickRecentLimit);
        }
        void RecordFoundationPlusPlacement(bool toolMode,ToolKind tool,int kind,int variant)
        {
            if(!HasFoundationPremium || atTitle || CrewGuest)return;
            var item=toolMode?QuickTool(tool):QuickMaterial(kind,variant);
            if(TouchQuickHistory(FoundationQuickData().Recent,item)){
                WriteFoundationQuickData();
                if(quickDrawerOpen && quickTab==1 && SpawnPaletteOpen)DrawMenuPage();
            }
        }
        void ResetFoundationPlusQuickDrawer()
        {
            quickDrawerOpen=quickTyping=false;quickSelectedPreset="";quickPage=0;
        }
        bool FoundationQuickAvailable()=>!atTitle && (CrewGuest?GuestPaletteReady &&
            (HasFoundationPremium || HasRemoteWorkshopMaterialAccess):HasFoundationPremium);
        bool ClearSharedQuickConveniences()
        {
            bool redraw=false;
            if(guestQuickSettings!=null){
                guestQuickSettings=null;redraw=quickDrawerOpen;
                ResetFoundationPlusQuickDrawer();quickTab=0;
            }
            if(quickTab==SharedQuickGuideTab){
                quickTab=0;quickGuestGuideIndex=0;redraw|=quickDrawerOpen;
            }
            return redraw;
        }
        bool QuickItemAvailable(QuickSelection item)
        {
            if(!DecodeQuickSelection(item,out var tool,out int kind))return false;
            if(item.Tool)return !CrewGuest && tools.Any(t=>t && t.PaletteManaged && t.Tool==tool && !ToolInExpandedBelt(t) &&
                t!=held && t!=leftHeld && t!=peerSaw);
            return CanUseWorkshopStock(kind) && (!CrewGuest || (GuestPaletteReady && CrewMaterialAllowed(kind,item.Variant))) &&
                ResolveSpawnSelection(kind,item.Variant,out _,out _);
        }
        QuickSelection CurrentQuickSelection()=>spawnSelected?
            (spawnGhostIsTool?QuickTool(spawnGhostTool):QuickMaterial(materialKind,materialVariant)):null;
        string LabelQuickItem(QuickSelection item)
        {
            if(!DecodeQuickSelection(item,out var tool,out int kind))return "Unavailable";
            if(item.Tool)return tool switch{
                ToolKind.HandSaw=>"Hand saw",ToolKind.UtilityKnife=>"Utility knife",ToolKind.Welder=>"Welding torch",
                ToolKind.BrickTrowel=>"Brick trowel",ToolKind.MeasuringTape=>"Measuring tape",
                ToolKind.AngleGrinder=>"Angle grinder",ToolKind.PlasteringFloat=>"Plastering float",_=>tool.ToString()
            };
            var opts=ExpandedSpawnOptions(kind);
            return ExpandedSpawnLabel(kind)+(opts!=null && item.Variant<opts.Length?"  /  "+opts[item.Variant]:"");
        }

        bool DrawFoundationPlusQuickDrawer()
        {
            if(!FoundationQuickAvailable()){ResetFoundationPlusQuickDrawer();return false;}
            UiButton(menuPage,"QUICK DRAWER",552,13,120,36,()=>{
                quickDrawerOpen=!quickDrawerOpen;quickTyping=false;quickSelectedPreset="";quickPage=0;DrawMenuPage();
            },quickDrawerOpen,compact:true,display:quickDrawerOpen?"Catalogue":"Quick +");
            if(!quickDrawerOpen)return false;
            bool shared=UsingSharedQuickData, guides=HasRemoteWorkshopMaterialAccess;
            if((quickTab==3 && CrewGuest) || (quickTab==1 && shared) || (quickTab==SharedQuickGuideTab && !guides)){
                quickTab=0;quickTyping=false;quickSelectedPreset="";
            }
            if(quickTyping){DrawQuickNaming();return true;}
            int slot=0;
            for(int i=0;i<=SharedQuickGuideTab;i++){
                if((i==3 && CrewGuest) || (i==1 && shared) || (i==SharedQuickGuideTab && !guides))continue;
                int view=i;
                UiButton(menuPage,"QUICK TAB "+i,22+slot++*190,62,181,41,()=>{
                    if(!FoundationQuickAvailable() || (view==SharedQuickGuideTab && !HasRemoteWorkshopMaterialAccess))return;
                    quickTab=view;quickSelectedPreset="";quickPage=0;DrawMenuPage();
                },quickTab==i,compact:true,display:i==SharedQuickGuideTab?"Visual guide":QuickTabTitles[i]);
            }
            if(quickTab==SharedQuickGuideTab){DrawSharedQuickGuide();return true;}
            var settings=FoundationQuickData();
            if(quickTab==0)DrawQuickFavourites(settings);
            else if(quickTab==1)DrawQuickHistory(settings);
            else DrawQuickPresets(settings,quickTab==3);
            return true;
        }
        void DrawSharedQuickGuide()
        {
            if(!HasRemoteWorkshopMaterialAccess)return;
            quickGuestGuideIndex=Mathf.Clamp(quickGuestGuideIndex,0,SharedQuickGuides.Length-1);
            int index=SharedQuickGuides[quickGuestGuideIndex];
            var row=WorkshopManual[index];
            Label(menuPage,"Guide sharing","HOST-SHARED WORKSHOP GUIDE",24,111,727,27,15,UiGold,FontStyle.Bold);
            Label(menuPage,"Guide topic",row.Title,24,140,494,43,25,UiCream,FontStyle.Bold);
            Label(menuPage,"Guide details",row.Body,24,189,460,146,20,UiCream,FontStyle.Normal,TextAnchor.UpperLeft);
            var illustration=UiRect(menuPage,"Workshop guide illustration",530,145,223,172);
            DrawPracticeIllustration(illustration,row.Figure,index);
            if(quickGuestGuideIndex>0)
                UiButton(menuPage,"QUICK GUIDE BACK",24,352,182,38,()=>ChangeSharedQuickGuide(-1),compact:true,display:"Previous");
            if(quickGuestGuideIndex+1<SharedQuickGuides.Length)
                UiButton(menuPage,"QUICK GUIDE NEXT",574,352,180,38,()=>ChangeSharedQuickGuide(1),compact:true,display:"Next");
            Label(menuPage,"Guide page",(quickGuestGuideIndex+1)+" / "+SharedQuickGuides.Length,342,351,116,39,16,UiMute);
            Label(menuPage,"Guide permission","Reference only. Your host controls which tools guests can use.",24,402,730,31,16,UiMute);
        }
        void ChangeSharedQuickGuide(int delta)
        {
            if(!HasRemoteWorkshopMaterialAccess || quickTab!=SharedQuickGuideTab)return;
            quickGuestGuideIndex=Mathf.Clamp(quickGuestGuideIndex+delta,0,SharedQuickGuides.Length-1);DrawMenuPage();
        }
        void DrawQuickFavourites(PlusQuickSettings settings)
        {
            var item=CurrentQuickSelection();
            if(item!=null && (!CrewGuest || !item.Tool) && DecodeQuickSelection(item,out _,out _)){
                bool pinned=settings.Favourites.Any(x=>SameQuickSelection(x,item));
                UiButton(menuPage,"FAVOURITE CURRENT",22,112,368,38,()=>ToggleQuickFavourite(item),
                    compact:true,display:pinned?"Unpin selected item":"Pin selected item and size");
            }
            Label(menuPage,"Favourite hint",UsingSharedQuickData?"Choose a material in Catalogue. These pins only last in this workshop.":"Choose an item in Catalogue first. Favourites keep the exact size.",22,359,752,40,17,UiMute);
            DrawQuickEntries(settings.Favourites,true,"No favourites yet.");
        }
        void ToggleQuickFavourite(QuickSelection item)
        {
            if(!FoundationQuickAvailable() || (CrewGuest && item?.Tool==true) || !DecodeQuickSelection(item,out _,out _))return;
            var favorites=FoundationQuickData().Favourites;
            int existing=favorites.FindIndex(x=>SameQuickSelection(item,x));
            if(existing>=0)favorites.RemoveAt(existing);
            else{
                if(favorites.Count>=QuickFavoriteLimit){AlertMenu("Favourites are full. Unpin an item first.");return;}
                favorites.Add(item);
            }
            WriteFoundationQuickData();DrawMenuPage();
        }
        void DrawQuickHistory(PlusQuickSettings settings)
        {
            UiButton(menuPage,"QUICK RECENT MATERIALS",22,112,183,38,()=>{
                quickRecentTools=false;quickPage=0;DrawMenuPage();
            },!quickRecentTools,compact:true,display:"Materials");
            if(!CrewGuest)UiButton(menuPage,"QUICK RECENT TOOLS",212,112,129,38,()=>{
                quickRecentTools=true;quickPage=0;DrawMenuPage();
            },quickRecentTools,compact:true,display:"Tools");
            else quickRecentTools=false;
            var last=settings.Recent.Find(x=>!x.Tool && QuickItemAvailable(x));
            if(last!=null)
                UiButton(menuPage,"QUICK REPEAT",408,112,368,38,()=>ChooseQuickItem(last),true,compact:true,display:"Repeat last material + size");
            DrawQuickEntries(settings.Recent.Where(x=>x.Tool==quickRecentTools).ToList(),false,"Place an item to start your history.");
        }
        void DrawQuickEntries(List<QuickSelection> items,bool removable,string empty)
        {
            int pages=Math.Max(1,(items.Count+QuickPageSize-1)/QuickPageSize);
            quickPage=Mathf.Clamp(quickPage,0,pages-1);
            for(int i=0;i<QuickPageSize && quickPage*QuickPageSize+i<items.Count;i++){
                var row=items[quickPage*QuickPageSize+i];int y=159+i*48;
                if(QuickItemAvailable(row))
                    UiButton(menuPage,"QUICK ITEM "+i,22,y,removable?610:754,41,()=>ChooseQuickItem(row),
                        SameQuickSelection(CurrentQuickSelection(),row),compact:true,display:LabelQuickItem(row));
                else Label(menuPage,"Unavailable quick item",LabelQuickItem(row)+" (unavailable here)",22,y,removable?610:754,40,18,UiMute);
                if(removable)
                    UiButton(menuPage,"REMOVE QUICK ITEM "+i,643,y,133,41,()=>ToggleQuickFavourite(row),compact:true,display:"Unpin");
            }
            if(items.Count==0)Label(menuPage,"No quick entries",empty,22,181,754,38,21,UiMute);
            DrawQuickPager(pages);
        }
        void DrawQuickPager(int pages)
        {
            if(quickPage>0)UiButton(menuPage,"QUICK PREVIOUS",22,400,147,33,()=>{quickPage--;DrawMenuPage();},compact:true,display:"Previous");
            if(pages>1)Label(menuPage,"Quick page",(quickPage+1)+" / "+pages,342,397,116,37,16,UiMute);
            if(quickPage+1<pages)UiButton(menuPage,"QUICK NEXT",627,400,149,33,()=>{quickPage++;DrawMenuPage();},compact:true,display:"Next");
        }
        void ChooseQuickItem(QuickSelection item)
        {
            if(!FoundationQuickAvailable() || !SpawnPaletteOpen || !QuickItemAvailable(item) ||
                !DecodeQuickSelection(item,out var tool,out int kind))return;
            if(item.Tool){spawnCategory=4;showSpawnTools=true;SelectSpawnTool(tool);}
            else{
                int category=Array.FindIndex(SpawnGroupItems,group=>group.Contains(kind));
                if(category>=0)spawnCategory=category;
                showSpawnTools=false;SelectSpawnMaterial(kind,item.Variant);
            }
            DrawMenuPage();
        }
        void DrawQuickPresets(PlusQuickSettings settings,bool loadouts)
        {
            var presets=loadouts?settings.Loadouts:settings.Palettes;
            var selected=presets.Find(p=>p.Name==quickSelectedPreset);
            if(selected!=null){
                UiButton(menuPage,"QUICK BACK PRESETS",22,112,160,38,()=>{quickSelectedPreset="";quickPage=0;DrawMenuPage();},
                    compact:true,display:"All sets");
                if(loadouts){
                    UiButton(menuPage,"DEPLOY LOADOUT",190,112,205,38,()=>DeployQuickLoadout(selected,true),true,compact:true,display:"Place tools nearby");
                    UiButton(menuPage,"AUTO LOADOUT",403,112,373,38,()=>ToggleQuickAuto(selected),compact:true,
                        display:settings.AutoLoadout==selected.Name?"New world: On":"New world: Off");
                }else Label(menuPage,"Palette name",selected.Name,190,112,586,38,21,UiCream);
                UiButton(menuPage,"DELETE QUICK PRESET",22,355,250,37,()=>DeleteQuickPreset(selected,loadouts),compact:true,display:UsingSharedQuickData?"Remove session set":"Remove this saved set");
                if(loadouts)Label(menuPage,"Loadout safety","Places tools on clear ground; never moves held or stored tools.",280,354,490,41,16,UiMute);
                DrawQuickEntries(selected.Entries,false,"This saved set has no entries.");
                return;
            }
            UiButton(menuPage,"SAVE QUICK PRESET",22,112,369,38,BeginQuickNaming,true,compact:true,
                display:loadouts?"Save favourite tools as loadout":UsingSharedQuickData?"Create a session palette":"Save favourite materials as palette");
            int pages=Math.Max(1,(presets.Count+QuickPageSize-1)/QuickPageSize);
            quickPage=Mathf.Clamp(quickPage,0,pages-1);
            for(int i=0;i<QuickPageSize && quickPage*QuickPageSize+i<presets.Count;i++){
                var row=presets[quickPage*QuickPageSize+i];int y=159+i*48;
                UiButton(menuPage,"QUICK PRESET "+i,22,y,754,41,()=>{
                    quickSelectedPreset=row.Name;quickPage=0;DrawMenuPage();
                },compact:true,display:row.Name+"  /  "+row.Entries.Count+(loadouts?" tools":" entries")+
                    (loadouts && settings.AutoLoadout==row.Name?"  /  New-world default":""));
            }
            if(presets.Count==0)Label(menuPage,"No quick presets","Pin the items you want grouped together, then save the set.",22,181,754,40,19,UiMute);
            DrawQuickPager(pages);
        }
        void ToggleQuickAuto(QuickPreset current)
        {
            if(!FoundationQuickAvailable() || CrewGuest)return;
            var settings=FoundationQuickData();
            settings.AutoLoadout=settings.AutoLoadout==current.Name?"":current.Name;
            WriteFoundationQuickData();DrawMenuPage();
            AlertMenu(settings.AutoLoadout.Length==0?"New-world tool placement is off.":"This loadout will place tools nearby when you start a new world.");
        }
        void DeleteQuickPreset(QuickPreset preset,bool loadout)
        {
            if(!FoundationQuickAvailable() || (loadout && CrewGuest))return;
            var settings=FoundationQuickData();
            var list=loadout?settings.Loadouts:settings.Palettes;
            if(!list.Remove(preset))return;
            if(loadout && settings.AutoLoadout==preset.Name)settings.AutoLoadout="";
            quickSelectedPreset="";quickPage=0;WriteFoundationQuickData();DrawMenuPage();
        }
        void BeginQuickNaming()
        {
            if(!FoundationQuickAvailable())return;
            var settings=FoundationQuickData();
            bool loadouts=quickTab==3;
            var list=loadouts?settings.Loadouts:settings.Palettes;
            if(list.Count>=QuickPresetLimit){AlertMenu("Saved sets are full. Remove one before adding another.");return;}
            if(!settings.Favourites.Any(x=>x.Tool==loadouts)){AlertMenu(loadouts?"Pin your favourite tools first.":"Pin your favourite material and size combinations first.");return;}
            quickTyping=true;quickLowercase=true;quickPresetName="";DrawMenuPage();
        }
        void DrawQuickNaming()
        {
            Label(menuPage,"Quick naming",quickTab==3?"Name this loadout":"Name this material palette",22,74,750,35,24,UiCream,FontStyle.Bold);
            Fill(menuPage,"Quick name input",22,113,754,40,new Color32(35,41,45,255));
            quickNameField=Label(menuPage,"Quick name",quickPresetName.Length==0?"Type a name":quickPresetName,30,111,731,44,22,UiCream);
            string[] rows={"1234567890","QWERTYUIOP","ASDFGHJKL","ZXCVBNM-_"};
            for(int row=0;row<rows.Length;row++)for(int col=0;col<rows[row].Length;col++){
                string key=quickLowercase?rows[row][col].ToString().ToLowerInvariant():rows[row][col].ToString();
                UiButton(menuPage,"QUICK NAME TYPE "+key,22+col*76,159+row*43,70,37,()=>QuickNamePress(key),compact:true,display:key);
            }
            UiButton(menuPage,"QUICK CASE",22,333,113,36,()=>{quickLowercase=!quickLowercase;DrawMenuPage();},compact:true,display:quickLowercase?"ABC":"abc");
            UiButton(menuPage,"QUICK SPACE",145,333,244,36,()=>QuickNamePress(" "),compact:true,display:"Space");
            UiButton(menuPage,"QUICK BACKSPACE",399,333,377,36,()=>QuickNamePress("BACKSPACE"),compact:true,display:"Backspace");
            UiButton(menuPage,"QUICK CANCEL NAME",22,386,185,40,()=>{quickTyping=false;DrawMenuPage();},compact:true,display:"Cancel");
            UiButton(menuPage,"QUICK SAVE NAME",458,386,318,40,SubmitQuickPreset,true,compact:true,display:"Save set");
        }
        void QuickNamePress(string key)
        {
            if(key=="BACKSPACE"){if(quickPresetName.Length>0)quickPresetName=quickPresetName.Substring(0,quickPresetName.Length-1);}
            else if(quickPresetName.Length<WorldNameLimit)quickPresetName+=key;
            if(quickNameField)quickNameField.text=quickPresetName.Length==0?"Type a name":quickPresetName;
        }
        void SubmitQuickPreset()
        {
            if(!FoundationQuickAvailable() || (quickTab==3 && CrewGuest))return;
            var settings=FoundationQuickData();bool tools=quickTab==3;
            var list=tools?settings.Loadouts:settings.Palettes;
            string name=CleanWorldName(quickPresetName);
            if(name.Length==0){AlertMenu("Enter a name.");return;}
            if(list.Count>=QuickPresetLimit){AlertMenu("Saved sets are full.");return;}
            if(list.Exists(x=>string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase))){AlertMenu("That name is already in use.");return;}
            var entries=CleanQuickSelections(settings.Favourites,tools?QuickLoadoutLimit:QuickPaletteLimit,tools);
            if(entries.Count==0){AlertMenu("Pin the items you want to save first.");return;}
            list.Add(new QuickPreset{Name=name,Entries=entries});
            quickTyping=false;quickSelectedPreset=name;quickPage=0;WriteFoundationQuickData();DrawMenuPage();
        }

        void OnNewWorldPlusQuick()
        {
            if(!FoundationQuickAvailable() || CrewGuest)return;
            var settings=FoundationQuickData();
            var active=settings.Loadouts.Find(x=>x.Name==settings.AutoLoadout);
            if(active!=null)DeployQuickLoadout(active,false);
        }
        bool QuickDeployRay(Vector3 origin,out RaycastHit nearest)
        {
            nearest=default;
            int count=Physics.RaycastNonAlloc(origin,Vector3.down,quickSpawnHits,3f,
                Physics.DefaultRaycastLayers & ~(1<<5),QueryTriggerInteraction.Ignore);
            if(count>=quickSpawnHits.Length)return false;
            float distance=float.PositiveInfinity;
            for(int i=0;i<count;i++){
                var hit=quickSpawnHits[i];
                if(!hit.collider || hit.collider==walker || hit.distance>=distance)continue;
                nearest=hit;distance=hit.distance;
            }
            // Batch deployment uses clear fixed ground, never an owned item as a shelf.
            return nearest.collider && !nearest.collider.attachedRigidbody &&
                (nearest.collider is TerrainCollider || nearest.collider.name=="Concrete slab");
        }
        void DeployQuickLoadout(QuickPreset preset,bool fromDrawer)
        {
            if(!FoundationQuickAvailable() || CrewGuest || preset==null || held || leftHeld ||
                (fromDrawer && !SpawnPaletteOpen))return;
            Physics.SyncTransforms();
            var forward=Facing(eyes.rotation);
            var right=Vector3.Cross(Vector3.up,forward).normalized;
            int placed=0;
            foreach(var item in preset.Entries){
                if(!item.Tool || !QuickItemAvailable(item) || !DecodeQuickSelection(item,out var tool,out _))continue;
                SelectSpawnTool(tool);
                if(!spawnSelected || !spawnGhost)continue;
                for(int cell=0;cell<18;cell++){
                    float offset=(cell%6-2.5f)*.46f, distance=1.04f+(cell/6)*.60f;
                    var origin=eyes.position+right*offset+forward*distance+Vector3.up*.32f;
                    if(!QuickDeployRay(origin,out var hit) || !SpawnPlacement(hit,out _))continue;
                    spawnGhostValid=true;
                    CommitSpawnGhost(hit);
                    placed++;break;
                }
            }
            spawnSelected=false;ClearSpawnGhost();
            if(fromDrawer){DrawMenuPage();AlertMenu(placed>0?"Placed "+placed+" of "+preset.Entries.Count+" tools on clear ground.":"No clear ground in reach. Move to open space and retry.");}
            else if(placed>0)Tell("New-world loadout: placed "+placed+" of "+preset.Entries.Count+" tools.");
        }
    }
}

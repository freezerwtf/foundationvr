using System;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        static readonly string[] BlueprintFieldTitles={"","Blueprint name","Folder name","Tags","Search blueprints"};
        UnityEngine.UI.Text blueprintInputLabel;
        bool confirmBlueprintDelete;

        void OpenBlueprintLibrary()
        {
            if(atTitle || CrewGuest)return;
            StopBlueprintAim();
            if(CanUseBlueprints)ReadBlueprintLibrary();
            blueprintTextMode=0;confirmBlueprintDelete=false;
            menuTab=BlueprintLibraryPage;DrawMenuPage();
        }

        void ShowBlueprintPage()
        {
            if(atTitle || CrewGuest)return;
            menuTab=BlueprintLibraryPage;
            workMenu.gameObject.SetActive(true);
            PlaceMenuUI();DrawMenuPage();
        }

        void DrawBlueprintLibrary()
        {
            Fill(menuPage,"Blueprint panel",0,0,800,438,UiInk);
            Label(menuPage,"Title",blueprintTextMode>0?BlueprintFieldTitles[blueprintTextMode]:"Blueprint library",
                25,17,562,51,35,UiCream,FontStyle.Bold);
            UiButton(menuPage,"BLUEPRINT BACK",659,22,113,40,()=>{
                if(blueprintTextMode>0)blueprintTextMode=0;
                else if(confirmBlueprintDelete)confirmBlueprintDelete=false;
                else if(blueprintDraft!=null){blueprintDraft=null;blueprintSelected=null;}
                else if(blueprintSelected!=null)blueprintSelected=null;
                else menuTab=0;
                DrawMenuPage();
            },display:"Back");

            if(!CanUseBlueprints)
            {
                Label(menuPage,"Locked","Blueprints require Foundation Plus and your own world.",
                    25,94,741,57,25,UiCream,FontStyle.Bold);
                Label(menuPage,"Retain private library","Any blueprints you already saved are kept on this headset. Normal building is still available.",
                    25,150,741,66,18,UiMute);
                return;
            }
            if(blueprintTextMode>0){DrawBlueprintKeyboard();return;}
            if(blueprintDiskUnavailable)
            {
                Label(menuPage,"Storage error",blueprintStatus,25,103,747,66,20,UiMute);
                return;
            }
            if(blueprintDraft!=null || blueprintSelected!=null){DrawBlueprintDetails();return;}

            UiButton(menuPage,"BLUEPRINT CAPTURE",25,75,232,36,BeginBlueprintCapture,true,display:"Capture a build");
            UiButton(menuPage,"BLUEPRINT SEARCH",271,75,275,36,()=>OpenBlueprintKeyboard(4,blueprintQuery),display:
                string.IsNullOrEmpty(blueprintQuery)?"Search names, folders and tags":"Search: "+blueprintQuery);
            if(!string.IsNullOrEmpty(blueprintQuery))
                UiButton(menuPage,"BLUEPRINT CLEAR",556,75,215,36,()=>{blueprintQuery="";blueprintPage=0;DrawMenuPage();},display:"Clear search");

            var terms=(blueprintQuery??"").Split(new[]{' ',',','#'},StringSplitOptions.RemoveEmptyEntries);
            var list=(blueprintLibrary?.entries??new System.Collections.Generic.List<WorkshopBlueprint>())
                .Where(entry=>terms.All(t=>(entry.label+" "+entry.folder+" "+entry.tags).IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0))
                .OrderBy(entry=>entry.folder,StringComparer.OrdinalIgnoreCase).ThenBy(entry=>entry.label,StringComparer.OrdinalIgnoreCase).ToList();
            int pages=Math.Max(1,(list.Count+5)/6);blueprintPage=Mathf.Clamp(blueprintPage,0,pages-1);
            if(list.Count==0)Label(menuPage,"Empty list",string.IsNullOrEmpty(blueprintQuery)?"No saved blueprints. Capture one of your builds.":"No matching blueprints.",
                26,119,740,68,20,UiMute);
            for(int i=0;i<6 && blueprintPage*6+i<list.Count;i++)
            {
                var entry=list[blueprintPage*6+i];int y=120+i*35;
                UiButton(menuPage,"BLUEPRINT SELECT "+i,25,y,509,32,()=>{
                    blueprintSelected=entry;blueprintMirrored=false;blueprintTurns=0;DrawMenuPage();
                },display:(entry.folder.Length>0?entry.folder+" / ":"Unfiled / ")+entry.label);
                Label(menuPage,"Part count",entry.parts.Count+" part"+(entry.parts.Count==1?"":"s"),553,y,206,30,16,UiMute);
            }
            if(blueprintPage>0)UiButton(menuPage,"BLUEPRINT PREV",25,343,157,33,()=>{blueprintPage--;DrawMenuPage();},display:"Previous");
            if(blueprintPage+1<pages)UiButton(menuPage,"BLUEPRINT NEXT",615,343,157,33,()=>{blueprintPage++;DrawMenuPage();},display:"Next");
            Label(menuPage,"Pages",(blueprintPage+1)+" / "+pages,212,343,370,33,15,UiMute,FontStyle.Normal,TextAnchor.MiddleCenter);
            Label(menuPage,"Blueprint feedback",blueprintStatus,25,386,742,43,16,UiMute);
        }

        void DrawBlueprintDetails()
        {
            var bp=blueprintDraft??blueprintSelected;
            bool draft=blueprintDraft!=null;
            string chart=string.Join(" · ",bp.parts.GroupBy(p=>p.stock).OrderBy(p=>p.Key).Select(p=>p.Count()+" "+BlueprintStockName(p.Key)));
            Label(menuPage,"Selected",bp.label,25,68,746,37,28,UiCream,FontStyle.Bold);
            Label(menuPage,"Parts",chart+"   |   "+bp.links.Count+" fixed joint"+(bp.links.Count==1?"":"s"),25,112,749,47,17,UiMute);
            if(confirmBlueprintDelete)
            {
                Label(menuPage,"Delete note","Delete this local blueprint? Builds already placed will stay.",25,176,739,67,19,UiCream);
                UiButton(menuPage,"BLUEPRINT KEEP",25,273,240,39,()=>{confirmBlueprintDelete=false;DrawMenuPage();},display:"Keep blueprint");
                UiButton(menuPage,"BLUEPRINT DELETE CONFIRM",530,273,241,39,()=>RemoveBlueprint(bp),display:"Delete blueprint");
            }
            else
            {
                UiButton(menuPage,"BLUEPRINT NAME",25,173,240,46,()=>OpenBlueprintKeyboard(1,bp.label),display:"Name");
                UiButton(menuPage,"BLUEPRINT FOLDER",278,173,240,46,()=>OpenBlueprintKeyboard(2,bp.folder),display:bp.folder.Length==0?"Folder: Unfiled":"Folder: "+bp.folder);
                UiButton(menuPage,"BLUEPRINT TAGS",531,173,240,46,()=>OpenBlueprintKeyboard(3,bp.tags),display:bp.tags.Length==0?"Tags":bp.tags);
                if(draft)
                {
                    Label(menuPage,"Details limits","Copies supported stock and fixed connections, not markings, loose fasteners, paint or moving hinges.",
                        25,229,747,55,17,UiMute);
                    UiButton(menuPage,"BLUEPRINT SAVE",25,295,250,45,()=>AddBlueprint(bp),true,display:"Save blueprint");
                }
                else
                {
                    UiButton(menuPage,"BLUEPRINT ROTATE",25,232,240,40,()=>{blueprintTurns=(blueprintTurns+1)&3;DrawMenuPage();},display:"Rotate 90°  ·  "+(blueprintTurns*90)+"°");
                    UiButton(menuPage,"BLUEPRINT MIRROR",278,232,240,40,()=>{blueprintMirrored=!blueprintMirrored;DrawMenuPage();},display:blueprintMirrored?"Mirror: On":"Mirror: Off");
                    UiButton(menuPage,"BLUEPRINT PLACE",25,290,250,45,BeginBlueprintPlacement,true,display:"Preview and place");
                    UiButton(menuPage,"BLUEPRINT REMOVE",531,290,240,45,()=>{confirmBlueprintDelete=true;DrawMenuPage();},display:"Delete blueprint");
                }
            }
            Label(menuPage,"Blueprint feedback",blueprintStatus,25,379,746,49,17,UiMute);
        }

        static string BlueprintStockName(StockKind item)
        {
            if(item==StockKind.SheetSteel)return "sheet metal";
            if(item==StockKind.Drywall)return "plasterboard";
            return item.ToString().ToLowerInvariant();
        }
        void OpenBlueprintKeyboard(int mode,string value)
        {
            blueprintTextMode=mode;blueprintText=value??"";DrawMenuPage();
        }
        void EditBlueprintText(string value,bool backspace=false)
        {
            if(backspace){if(blueprintText.Length>0)blueprintText=blueprintText.Substring(0,blueprintText.Length-1);}
            else if(blueprintText.Length<BlueprintFieldLimit(blueprintTextMode))blueprintText+=value;
            if(blueprintInputLabel)blueprintInputLabel.text=blueprintText;
        }
        static int BlueprintFieldLimit(int mode)=>mode==2?18:mode==3?28:24;

        void DrawBlueprintKeyboard()
        {
            Fill(menuPage,"Blueprint text entry",25,76,744,54,new Color32(28,33,37,255));
            blueprintInputLabel=Label(menuPage,"Blueprint entry",blueprintText,37,81,718,43,23,UiCream);
            blueprintInputLabel.supportRichText=false;
            string keys=blueprintShift?"QWERTYUIOPASDFGHJKLZXCVBNM0123456789-#_,":
                "qwertyuiopasdfghjklzxcvbnm0123456789-#_,";
            for(int i=0;i<keys.Length;i++)
            {
                string key=keys[i].ToString();
                UiButton(menuPage,"BLUEPRINT KEY "+i,25+68*(i%11),144+43*(i/11),63,39,
                    ()=>EditBlueprintText(key),display:key);
            }
            UiButton(menuPage,"BLUEPRINT CASE",25,320,107,43,()=>{blueprintShift=!blueprintShift;DrawMenuPage();},display:blueprintShift?"abc":"ABC");
            UiButton(menuPage,"BLUEPRINT SPACE",138,320,236,43,()=>EditBlueprintText(" "),display:"Space");
            UiButton(menuPage,"BLUEPRINT BACKSPACE",380,320,159,43,()=>EditBlueprintText("",true),display:"Backspace");
            UiButton(menuPage,"BLUEPRINT DONE",550,320,217,43,CommitBlueprintText,true,display:"Done");
            Label(menuPage,"Blueprint keyboard instructions",blueprintTextMode==4?"Search words can match the name, folder, or tags.":"Optional folders and comma-separated tags make builds easier to find.",
                25,375,737,43,16,UiMute);
        }

        void CommitBlueprintText()
        {
            if(!CanUseBlueprints || blueprintTextMode<1 || blueprintTextMode>4)return;
            string value=CleanBlueprintField(blueprintText,BlueprintFieldLimit(blueprintTextMode));
            if(blueprintTextMode==4){blueprintQuery=value;blueprintPage=0;}
            else
            {
                var bp=blueprintDraft??blueprintSelected;
                if(bp==null || !CanWriteBlueprintLibrary)return;
                string name=bp.label,folder=bp.folder,tags=bp.tags;
                if(blueprintTextMode==1 && value.Length>0)bp.label=value;
                if(blueprintTextMode==2)bp.folder=value;
                if(blueprintTextMode==3)bp.tags=value;
                if(blueprintDraft==null && !PersistBlueprintLibrary()){
                    bp.label=name;bp.folder=folder;bp.tags=tags;
                    blueprintStatus="Could not update your library. No changes saved.";
                }
            }
            blueprintTextMode=0;DrawMenuPage();
        }
        void AddBlueprint(WorkshopBlueprint bp)
        {
            if(!CanWriteBlueprintLibrary || blueprintLibrary==null || blueprintLibrary.entries.Count>=BlueprintLibraryLimit || !ValidBlueprint(bp))return;
            blueprintLibrary.entries.Add(bp);
            if(PersistBlueprintLibrary()){
                blueprintSelected=bp;blueprintDraft=null;blueprintTurns=0;blueprintMirrored=false;
                blueprintStatus="Saved on this headset.";
            }
            else{
                blueprintLibrary.entries.Remove(bp);blueprintStatus="Could not write to your private library.";
            }
            DrawMenuPage();
        }
        void RemoveBlueprint(WorkshopBlueprint bp)
        {
            if(!CanWriteBlueprintLibrary || blueprintLibrary==null || !confirmBlueprintDelete ||
                !blueprintLibrary.entries.Remove(bp))return;
            confirmBlueprintDelete=false;
            if(PersistBlueprintLibrary()){blueprintSelected=null;blueprintStatus="Blueprint removed. Placed builds were kept.";}
            else {blueprintLibrary.entries.Add(bp);blueprintStatus="Could not remove the blueprint. It was kept.";}
            DrawMenuPage();
        }
    }
}

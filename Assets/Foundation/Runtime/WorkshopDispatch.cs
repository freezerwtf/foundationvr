using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        static readonly string[] Orders={"Bench repair","Guard rail","Masonry plinth","Service footing"};
        static readonly string[] Briefs={
            "Mark timber with the pencil. Cut a rail between 0.35 and 0.75 m long and fasten it to another timber piece. Leave a pencil mark on the rail.",
            "Order steel at the rack. Place two lengths beside one another and weld them. Together they must measure at least 1.75 m.",
            "Build a single connected run of three bricks. Set each joint with the trowel.",
            "Dig 3 holes at least 60 cm apart. For each: 1 cement bag, 2 ballast scoops, 2 water measures. Mix, roll the outlet over a hole and tip. Allow 32 seconds of play to cure."
        };
        int signedOrders;
        bool orderAccepted,unreadableSlot,restoredBackup,pendingBackup;
        static readonly string[] FieldTasks={"Bench repair - Mark and cut a 35-75 cm rail.","Guard rail - Weld two steel lengths together.","Masonry plinth - Join three bricks with the trowel.","Service footing - Dig, batch concrete, pour and cure three footings."};
        string OrderHint=>signedOrders<Orders.Length?FieldTasks[signedOrders]:"All work orders signed";

        void SelectSlot(int slot)
        {
            workshopSlot=slot;
            if(saveDirectory!=null)return;
            PlayerPrefs.SetInt("Foundation.workshopSlot",slot);PlayerPrefs.Save();
        }

        void ResetWorkshop()
        {
            ResetSurvey();ResetConcrete();ResetMixerPose();SetShutterTravel(0);
            crewRevision++;Release(ref held);Release(ref leftHeld);Recall();CloseSupply();
            foreach(var tool in tools)if(tool && tool.PaletteManaged){tool.PaintCharge=0;tool.gameObject.SetActive(false);}
            paintDip=null;paintSurface=null;
            placedNails.Clear();hammerHeadKnown=false;ResetPencilStroke();ResetShovelStroke();ResetWeldContact();ResetManualScrewdriver();nextBladeDig=0;
            foreach(var old in pieces){old.gameObject.SetActive(false);Destroy(old.gameObject);}
            ResetEarthwork();pieces.Clear();joints.Clear();digs.Clear();signedOrders=0;orderAccepted=false;tutorial=-1;tutorialPaused=false;
            int res=soil.heightmapResolution;
            var h=new float[res,res];
            for(int z=0;z<res;z++)for(int x=0;x<res;x++)h[z,x]=.5f;
            soil.SetHeights(0,0,h);
        }

        bool InspectOrder()
        {
            if(signedOrders==3)return InspectFooting();
            var map=pieces.ToDictionary(x=>x.Id);
            var neighbors=new System.Collections.Generic.Dictionary<string,System.Collections.Generic.HashSet<string>>();
            foreach(var joint in joints)
            {
                var a=map[joint.A];var b=map[joint.B];
                if(a.Stock!=b.Stock)continue;
                if(signedOrders==0 && a.Stock==StockKind.Timber && (Rail(a)||Rail(b)))return true;
                if(signedOrders==1 && a.Stock==StockKind.Steel && a.Extents.x+b.Extents.x>=1.75f)return true;
                if(signedOrders==2 && a.Stock==StockKind.Brick && (Add(a.Id,b.Id)||Add(b.Id,a.Id)))return true;
            }
            return false;
            bool Add(string a,string b)
            {
                if(!neighbors.TryGetValue(a,out var set))neighbors[a]=set=new();
                set.Add(b);return set.Count>=2;
            }
            static bool Rail(SiteObject p)=>p.Marks.Count>0 && p.WasCut && p.Extents.x>=.35f && p.Extents.x<=.75f;
        }

        // Site caps are 600 excavations and 400 pieces. Rebuild from current positions on each inspection.
        const int PadWords=(400+63)/64;
        readonly Dictionary<Vector2Int,int> digCells=new(600);
        readonly int[] nextDig=new int[600];
        readonly Vector2[] eligiblePads=new Vector2[400];
        readonly ulong[] separatedPads=new ulong[400*PadWords];
        int eligibleCount;

        static Vector2Int DigCell(Vector3 point)=>new(Mathf.FloorToInt(point.x/.30f),Mathf.FloorToInt(point.z/.30f));

        bool HasExcavation(Vector3 centre)
        {
            var cell=DigCell(centre);
            for(int x=-1;x<=1;x++)
            for(int z=-1;z<=1;z++){
                if(!digCells.TryGetValue(new Vector2Int(cell.x+x,cell.y+z),out int index))continue;
                while(index>=0){
                    var delta=digs[index]-centre;
                    if(Mathf.Abs(delta.y)<.45f && delta.x*delta.x+delta.z*delta.z<.30f*.30f)return true;
                    index=nextDig[index];
                }
            }
            return false;
        }

        bool InspectFooting()
        {
            digCells.Clear();
            for(int i=0;i<digs.Count;i++){
                var cell=DigCell(digs[i]);
                nextDig[i]=digCells.TryGetValue(cell,out int previous)?previous:-1;
                digCells[cell]=i;
            }
            eligibleCount=0;
            foreach(var piece in pieces){
                if(piece.Stock!=StockKind.Concrete || !BearingFooting(piece.Id))continue;
                var centre=piece.transform.position;
                if(!HasExcavation(centre))continue;
                var point=new Vector2(centre.x,centre.z);
                int index=eligibleCount++,row=index*PadWords;
                eligiblePads[index]=point;
                System.Array.Clear(separatedPads,row,PadWords);
                for(int j=0;j<index;j++){
                    if((point-eligiblePads[j]).sqrMagnitude<.60f*.60f)continue;
                    // Two separated pads form a triangle if an earlier pad is far enough from both.
                    for(int word=0;word<=j/64;word++)
                        if((separatedPads[row+word]&separatedPads[j*PadWords+word])!=0)return true;
                    separatedPads[row+j/64]|=1UL<<(j%64);
                }
            }
            return false;
        }

        string InspectionNote()
        {
            switch(signedOrders){
                case 0:return "Check the rail. It needs a saw cut, a pencil mark, a length of 35�75 cm and a timber joint.";
                case 1:return "Check the weld. Two joined steel lengths must total at least 1.75 m.";
                case 2:return "Check the middle brick. Use the trowel to connect it to two different bricks.";
                default:
                    if(curingFootings.Count>0 && eligibleCount<3)return eligibleCount+" of 3 ready. "+curingFootings.Count+" still curing. Return after the surface lightens.";
                    return eligibleCount<3?"Found "+eligibleCount+" of 3 cured pads over excavations. Centre each pour on a dug spot.":"Space three pad centres at least 60 cm apart.";
            }
        }

        void OrderAction()
        {
            if(CrewGuest){Tell("The host manages work orders.");return;}
            if(signedOrders>=Orders.Length)return;
            if(!orderAccepted)
            {
                bool wasPaused=tutorialPaused;
                orderAccepted=true;tutorialPaused=tutorial>=0;
                if(!TrySaveWorkshop()){orderAccepted=false;tutorialPaused=wasPaused;AlertMenu(notice);return;}
                showOrderInField=true;CloseMenuUI();Tell(OrderHint);return;
            }
            if(!InspectOrder()){AlertMenu(InspectionNote());return;}
            signedOrders++;orderAccepted=false;
            if(!TrySaveWorkshop()){signedOrders--;orderAccepted=true;AlertMenu(notice);return;}
            DrawMenuPage();AlertMenu(signedOrders==Orders.Length?"Workshop certified. All four orders signed and saved.":"Inspection passed. Work signed and saved.");
        }

        void DispatchHeader(string title,string sub,int backTab=0)
        {
            Label(menuPage,"Dispatch title",title,26,22,570,61,40,UiCream,FontStyle.Bold);
            Label(menuPage,"Workshop status",sub,28,90,740,40,19,UiGold,FontStyle.Bold);
            UiButton(menuPage,"BACK",648,32,124,49,()=>{menuTab=backTab;DrawMenuPage();});
            Fill(menuPage,"Divider",26,141,746,2,UiLine);
        }
        void DrawOrders()
        {
            Fill(menuPage,"Job paper",0,0,800,438,Paper);
            string number=Mathf.Min(signedOrders+1,Orders.Length).ToString("00");
            BookText(menuPage,"Order label","Work order "+number,28,19,430,55,36,PaperInk,true);
            SheetButton(menuPage,"BACK","Shift book",628,25,144,40,()=>{menuTab=0;DrawMenuPage();});
            Fill(menuPage,"Rule",27,83,746,2,PaperInk);
            bool done=signedOrders==Orders.Length;
            BookText(menuPage,"Assignment",done?"Workshop certified":Orders[signedOrders],27,97,730,72,49,PaperInk,true);
            BookText(menuPage,"Instructions",done?"All four inspections are signed. Your builds stay on this site.":Briefs[signedOrders],29,176,710,103,26,Pencil);
            Fill(menuPage,"Signoff rule",28,292,744,1,PaperRule);
            BookText(menuPage,"Signed",signedOrders+" of "+Orders.Length+" signed   �   Workshop "+(workshopSlot+1),28,300,740,35,18,Pencil);
            if(!done)SheetButton(menuPage,orderAccepted?"REQUEST INSPECTION":"ACCEPT ORDER",orderAccepted?"Request inspection":"Accept this order",28,355,336,58,OrderAction,true);
            SheetButton(menuPage,"RETURN TO SITE","Return to site",done?28:400,355,300,58,()=>{tutorialPaused=tutorial>=0;showOrderInField=true;CloseMenuUI();});
        }

        void DrawWorkshops()
        {
            Fill(menuPage,"Site register",0,0,800,438,Paper);
            BookText(menuPage,"Register heading","Workshop register",28,16,550,63,44,PaperInk,true);
            SheetButton(menuPage,"BACK","Shift book",627,24,142,44,()=>{menuTab=0;DrawMenuPage();});
            BookText(menuPage,"Register note","Switching sites saves your current work.",29,83,737,34,19,Pencil);
            for(int i=0;i<3;i++){
                int slot=i;float y=140+i*90;
                string path=SlotPath(i);bool exists=File.Exists(path);
                Fill(menuPage,"Entry rule",28,y,744,1,PaperRule);
                BookText(menuPage,"Site","Workshop "+(i+1),29,y+6,245,40,27,PaperInk,true);
                string state=exists?"Saved "+File.GetLastWriteTime(path).ToString("d MMM, HH:mm"):"Empty site";
                BookText(menuPage,"Save date",(i==workshopSlot?"Current � ":"")+state,30,y+43,367,32,17,Pencil);
                SheetButton(menuPage,exists?"LOAD":"START HERE",exists?"Load site":"Start here",413,y+14,157,56,()=>ChooseWorkshop(slot,false),true);
                if(File.Exists(path+".bak"))SheetButton(menuPage,"USE BACKUP","Use backup",601,y+14,165,56,()=>ChooseWorkshop(slot,true));
            }
        }

        void ChooseWorkshop(int slot,bool backup)
        {
            if(slot==workshopSlot && (backup || File.Exists(SavePath))){
                pendingBackup=backup;menuTab=7;DrawMenuPage();
                return;
            }
            SwitchWorkshop(slot,backup);
        }

        void DrawReloadConfirmation()
        {
            DispatchHeader("Reload this site?","WORKSHOP "+(workshopSlot+1));
            Label(menuPage,"Reload source",pendingBackup?"Restore the previous backup":"Return to the last save",26,170,745,58,28,UiCream,FontStyle.Bold);
            Label(menuPage,"Reload effect","Loading replaces the work currently on site. Any changes since that save will be lost.",26,245,745,75,21,UiMute);
            UiButton(menuPage,"KEEP WORKING",26,349,301,55,()=>{menuTab=6;DrawMenuPage();},true);
            UiButton(menuPage,"RELOAD SITE",347,349,301,55,()=>SwitchWorkshop(workshopSlot,pendingBackup));
        }

        void SwitchWorkshop(int slot,bool backup)
        {
            if(slot!=workshopSlot && !unreadableSlot && !TrySaveWorkshop()){AlertMenu(notice);return;}
            if(File.Exists(SlotPath(slot)) || backup)
            {
                if(!ReadWorkshop(slot,backup)){AlertMenu(notice);return;}
            }
            else if(slot!=workshopSlot)
            {
                // Reserve the empty slot before replacing the current in-memory world.
                try{
                    Directory.CreateDirectory(Path.GetDirectoryName(SlotPath(slot)));
                    var temporary=SlotPath(slot)+".new";
                    File.WriteAllText(temporary,JsonUtility.ToJson(new WorldData()));
                    File.Move(temporary,SlotPath(slot));
                }
                catch(System.Exception e) when(e is IOException || e is System.UnauthorizedAccessException){AlertMenu("Could not create workshop. Current site kept.");return;}
                ResetWorkshop();SelectSlot(slot);unreadableSlot=restoredBackup=false;
            }
            else if(!TrySaveWorkshop()){AlertMenu(notice);return;}
            menuTab=0;DrawMenuPage();AlertMenu("Workshop "+(slot+1)+" ready.");
        }
    }
}

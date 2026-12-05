using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        static readonly string[] Orders={"Bench repair","Guard rail","Masonry plinth"};
        static readonly string[] Briefs={
            "Mark timber with the pencil. Cut a rail between 0.35 and 0.75 m long and fasten it to another timber piece. Leave a pencil mark on the rail.",
            "Order steel at the rack. Place two lengths beside one another and weld them. Together they must measure at least 1.75 m.",
            "Build a single connected run of three bricks. Set each joint with the trowel.",

        };
        int signedOrders;
        bool orderAccepted,restoredBackup;
        static readonly string[] FieldTasks={"Bench repair - Mark and cut a 35-75 cm rail.","Guard rail - Weld two steel lengths together.","Masonry plinth - Join three bricks with the trowel."};
        string OrderHint=>signedOrders<Orders.Length?FieldTasks[signedOrders]:"All work orders signed";

        void SelectSlot(int slot)
        {
            workshopSlot=slot;
            if(saveDirectory!=null)return;
            PlayerPrefs.SetInt("Foundation.workshopSlot",slot);PlayerPrefs.Save();
        }

        void ResetWorkshop()
        {
            ExitWorkshopVehicle();
            ResetSurvey();ResetConcrete();SetShutterTravel(0);
            crewRevision++;Release(ref held);Release(ref leftHeld);Recall();CloseSupply();
            foreach(var tool in tools)if(tool && tool.PaletteManaged){tool.PaintCharge=0;tool.gameObject.SetActive(false);}
            paintDip=null;paintSurface=null;ClearWeldSeams();ClearGrinderScuffs();freshMortar.Clear();mortarDip=null;
            ClearWorkshopHinges();placedNails.Clear();ResetFastenerToolState();ResetToolModes();hammerHeadKnown=false;ResetPencilStroke();ResetShovelStroke();ResetWeldContact();ResetManualScrewdriver();nextBladeDig=0;
            foreach(var old in pieces){old.gameObject.SetActive(false);Destroy(old.gameObject);}
            ResetEarthwork();pieces.Clear();joints.Clear();digs.Clear();signedOrders=0;orderAccepted=false;tutorial=-1;tutorialPaused=false;
            int res=soil.heightmapResolution;
            var h=new float[res,res];
            for(int z=0;z<res;z++)for(int x=0;x<res;x++)h[z,x]=.5f;
            soil.SetHeights(0,0,h);
        }

        bool InspectOrder()
        {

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

                orderAccepted=true;tutorialPaused=tutorial>=0;
                showOrderInField=true;CloseMenuUI();Tell(OrderHint);return;
            }
            if(!InspectOrder()){AlertMenu(InspectionNote());return;}
            signedOrders++;orderAccepted=false;
            DrawMenuPage();AlertMenu("Inspection passed.");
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

        void DrawWorkshops()=>DrawSlotList(false);
        void DrawReloadConfirmation()=>DrawSlotList(false);
    }
}

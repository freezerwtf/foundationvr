using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int FoundationShopPage = 33;
        const int CommercePlus = 6, CommerceMonthly = 7, CommerceFirstPaidColor = 6;
        const string PlusPlanSuffix = ":SUBSCRIPTION__MONTHLY";
        const string WardrobeShirtKey = "Foundation.ShirtStyle";
        const string WardrobePantsKey = "Foundation.TrousersStyle";
        const string WardrobeGloveKey = "Foundation.GloveStyle";

        [Serializable] sealed class CommerceActivation
        {
            public bool enableReviewedCatalog, enableMonthlyPlus;
            public string shirts, trousers, gloves, bundle, hiVis, overalls, plusTier;
            public string[] Skus() => enableMonthlyPlus
                ? new[]{ shirts, trousers, gloves, bundle, hiVis, overalls, plusTier, plusTier + PlusPlanSuffix }
                : new[]{ shirts, trousers, gloves, bundle, hiVis, overalls };
        }

        struct VerifiedOffer
        {
            public string sku, price;
        }

        sealed class CommerceState
        {
            public HashSet<string> durable = new HashSet<string>(StringComparer.Ordinal);
            public Dictionary<string,VerifiedOffer> products = new Dictionary<string,VerifiedOffer>(StringComparer.Ordinal);
            public DateTime plusUntilUtc;
        }

        static readonly string[] CommerceNames = {"Work Shirts","Work Trousers","Work Gloves","Starter Workwear","Hi-Vis Crew","Workshop Overalls","Foundation Plus"};
        static readonly string[] CommerceDescriptions = {
            "Red flannel, navy workshop tee and green polo finishes.",
            "Olive cargo, blue denim and reinforced work trousers.",
            "Tan leather, black rubber-grip and work fabric gloves.",
            "Shirt, trouser and glove collections in one one-off purchase.",
            "Reflective orange and yellow sets; matching tops and trousers.",
            "Matching navy, charcoal and tan utility finishes.",
            "Monthly membership with toolbelt access."
        };
        CommerceActivation commerceConfig;
        CommerceState commerceState;
        bool commerceInitialized, commerceBusy, commerceWardrobe, commercePlatformReady;
        int commerceGeneration;
        bool commerceWasOffline;
        float commerceFreshUntil, commerceDeadline, commerceNextRefresh, wardrobeNextCheck;
        string commerceStatus = "Store not available in this build.";
        int equippedShirt = -1, equippedPants = -1, equippedGloves = -1;

        bool CommerceVerified => commerceState != null && Time.realtimeSinceStartup < commerceFreshUntil &&
            Application.internetReachability != NetworkReachability.NotReachable;
        bool HasFoundationPremium => IsVerifiedFoundationStaff || IsVerifiedFoundationPlus || (CommerceVerified && commerceConfig != null && commerceConfig.enableMonthlyPlus && commerceState.plusUntilUtc > DateTime.UtcNow);
        bool OwnsFoundationCollection(int item)
        {
            if (item < 0 || item > CommercePlus) return false;
            if (IsVerifiedFoundationOwner || IsVerifiedFoundationStaff) return true;
            if (item == CommercePlus) return HasFoundationPremium;
            if (!CommerceVerified || commerceConfig == null) return false;
            if (item >= 3) return commerceState.durable.Contains(commerceConfig.Skus()[item]);
            return commerceState.durable.Contains(commerceConfig.bundle) || commerceState.durable.Contains(commerceConfig.Skus()[item]);
        }

        bool CanUseFoundationShirt(int index) => (index>=0 && index<CommerceFirstPaidColor) ||
            CanUseWardrobePack(FoundationShirtPacks,index-5);
        bool CanUseFoundationTrousers(int index) => (index>=0 && index<CommerceFirstPaidColor) ||
            CanUseWardrobePack(FoundationPantsPacks,index-5);
        bool CanUseWardrobePack(int[] packs,int variant) => variant>0 && variant<packs.Length &&
            OwnsFoundationCollection(packs[variant]);
        bool CanUseFoundationGloves(int index) => index==0 || (index>=1 && index<=3 && OwnsFoundationCollection(2));
        bool IsValidCommerceConfig(CommerceActivation settings)
        {
            if (settings == null || !settings.enableReviewedCatalog) return false;
            var unique = new HashSet<string>(StringComparer.Ordinal);
            var skus=settings.Skus();
            int count=settings.enableMonthlyPlus?CommercePlus+1:CommercePlus;
            for(int index=0;index<count;index++)
            {
                string sku=skus[index];
                if (string.IsNullOrEmpty(sku) || sku.Length > 50 || !unique.Add(sku)) return false;
                foreach(char c in sku)
                    if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '_' || c == '-' || c == '.')) return false;
            }
            return true;
        }

        void TickFoundationCommerce()
        {
            if (!commerceInitialized)
            {
                commerceInitialized = true;
#if UNITY_ANDROID && !UNITY_EDITOR && FOUNDATION_META_COMMERCE
                var config = Resources.Load<TextAsset>("FoundationCommerceActivation");
                if (config)
                {
                    try
                    {
                        var result = JsonUtility.FromJson<CommerceActivation>(config.text);
                        if (IsValidCommerceConfig(result)) commerceConfig = result;
                    }
                    catch (ArgumentException) { }
                }
#endif
            }
            var now = Time.realtimeSinceStartup;
            bool offline = Application.internetReachability == NetworkReachability.NotReachable;
            if (offline != commerceWasOffline)
            {
                commerceWasOffline = offline;
                if (commerceConfig != null)
                {
                    if (offline) commerceState = null;
                    commerceNextRefresh = now;
                    RefreshFoundationShopUI();
                }
            }
            if (commerceBusy && now >= commerceDeadline)
            {
                commerceGeneration++;
                commerceBusy = false;
                commerceStatus = "Could not confirm store access. Try restoring purchases.";
                commerceState = null;
                commerceNextRefresh = now + 25f;
                RefreshFoundationShopUI();
            }
            if (commerceConfig != null && Application.isFocused &&
                !commerceBusy && now >= commerceNextRefresh)
            {
                commerceNextRefresh = now + 60f;
                if (Application.internetReachability != NetworkReachability.NotReachable) RefreshFoundationCommerce();
                else if (commerceState != null) { commerceState = null; RefreshFoundationShopUI(); }
            }
            if (now >= wardrobeNextCheck) { wardrobeNextCheck = now + .25f; ApplyEquippedFoundationWardrobe(); }
        }

        void OpenFoundationShop()
        {
            menuTab = FoundationShopPage;
            commerceWardrobe = false;
            wardrobeConfirmPreset=-1;wardrobeStatus="";
            DrawMenuPage();
            if (!CommerceVerified && !commerceBusy) RefreshFoundationCommerce();
        }

        void RefreshFoundationCommerceIfStale()
        {
            if (!CommerceVerified && !commerceBusy && Time.realtimeSinceStartup >= commerceNextRefresh)
                RefreshFoundationCommerce();
        }

        void RefreshFoundationShopUI()
        {
            if (menuTab == FoundationShopPage && IsMainMenuOpen()) DrawMenuPage();
        }

        void RestoreFoundationCommerce() => RefreshFoundationCommerce(true);

        void RefreshFoundationCommerce(bool restoring = false)
        {
            if (commerceBusy || commerceConfig == null || IsVerifiedFoundationOwner || IsVerifiedFoundationStaff) return;
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                commerceState = null;
                commerceStatus = "Connect to Meta to verify paid extras. The workshop is still playable.";
                RefreshFoundationShopUI();
                return;
            }
#if UNITY_ANDROID && !UNITY_EDITOR && FOUNDATION_META_COMMERCE
            commerceBusy = true;
            commerceDeadline = Time.realtimeSinceStartup + 22f;
            commerceNextRefresh = Time.realtimeSinceStartup + 60f;
            commerceStatus = restoring ? "Restoring purchases from Meta." : "Checking Meta store and ownership.";
            RefreshFoundationShopUI();
            RefreshFoundationMetaStore(++commerceGeneration);
#endif
        }

        int OwnedPacks()
        {
            int count = 0;
            for (int i = 0; i < 3; i++) if (OwnsFoundationCollection(i)) count++;
            return count;
        }

        bool MayDisplayCheckout(int i, out VerifiedOffer offer)
        {
            offer = default;
            if (i<0 || i>CommercePlus || IsVerifiedFoundationOwner || IsVerifiedFoundationStaff || commerceBusy || !CommerceVerified || commerceConfig == null || (i == CommercePlus && !commerceConfig.enableMonthlyPlus) || OwnsFoundationCollection(i) ||
                (i == 3 && OwnedPacks() > 0)) return false;
            string sku = commerceConfig.Skus()[i == CommercePlus ? CommerceMonthly : i];
            return commerceState.products.TryGetValue(sku,out offer) && !string.IsNullOrWhiteSpace(offer.price);
        }

        void BuyFoundationOffer(int item)
        {
            if (!MayDisplayCheckout(item, out var offer)) return;
#if UNITY_ANDROID && !UNITY_EDITOR && FOUNDATION_META_COMMERCE
            commerceBusy = true;
            commerceDeadline = Time.realtimeSinceStartup + 180f;
            commerceStatus = "Complete or cancel checkout in Meta.";
            RefreshFoundationShopUI();
            OpenFoundationMetaCheckout(++commerceGeneration, offer.sku);
#endif
        }

        void DrawFoundationShop()
        {
            Fill(menuPage,"Studio store background",0,0,800,438,UiInk);
            Label(menuPage,"Shop title",commerceWardrobe?"Workshop wardrobe":"Workshop extras",22,16,555,40,31,UiCream,FontStyle.Bold);
            UiButton(menuPage,"FOUNDATION STORE TAB",520,19,126,35,()=>{commerceWardrobe=!commerceWardrobe;wardrobeConfirmPreset=-1;DrawMenuPage();},display:commerceWardrobe?"Store":"Wardrobe");
            UiButton(menuPage,"FOUNDATION STORE BACK",655,19,122,35,()=>{menuTab=0;DrawMenuPage();},display:"Back");
            if (commerceWardrobe) { DrawFoundationWardrobe(); return; }

            bool preview = commerceConfig == null;
            bool offline = Application.internetReachability == NetworkReachability.NotReachable;
            bool showOffers = !preview && !offline && CommerceVerified && !commerceBusy;
            Label(menuPage,"Foundation store disclaimer",preview ? "Catalogue preview  /  No purchases in this build" :
                "Optional extras. Building materials, free colours, multiplayer and saves stay free.",24,60,751,28,15,UiMute);
            for (int item = 0; item < CommerceNames.Length; item++)
            {
                int choice = item, y = 88 + 41 * item;
                Fill(menuPage,"Offer row",24,y,751,37,new Color32(28,33,38,255));
                Label(menuPage,"Offer name",CommerceNames[item],34,y+1,530,19,16,UiCream,FontStyle.Bold);
                Label(menuPage,"Offer details",CommerceDescriptions[item],34,y+18,548,18,12,UiMute);
                if (MayDisplayCheckout(choice,out var offer))
                    UiButton(menuPage,"FOUNDATION BUY "+choice,583,y+2,181,33,()=>BuyFoundationOffer(choice),true,true,
                        display:item==CommercePlus?offer.price+" / month":offer.price);
                else if (OwnsFoundationCollection(item) || (showOffers && commerceState.products.Count > 0))
                {
                    string state = OwnsFoundationCollection(item) ? (IsVerifiedFoundationOwner?"Studio access":IsVerifiedFoundationStaff?"Staff access":item==CommercePlus?"Active":"Owned") :
                        (item==3 && OwnedPacks()>0?"Own parts separately":"Not offered");
                    Label(menuPage,"Offer status",state,580,y+2,184,32,15,UiMute,FontStyle.Normal,TextAnchor.MiddleCenter);
                }
            }
            string feedback = IsVerifiedFoundationOwner ? "Verified studio account: all extras included." :
                IsVerifiedFoundationStaff ? "Verified staff account: all in-game extras included." :
                preview ? "The free wardrobe is available. This build cannot buy or restore paid extras." :
                offline ? "You're offline. Go online to check purchases; the free wardrobe still works." : commerceStatus;
            Label(menuPage,"Store feedback",feedback,25,379,550,46,15,UiMute);
            if (!preview && !offline && !commerceBusy && !IsVerifiedFoundationOwner && !IsVerifiedFoundationStaff)
                UiButton(menuPage,"FOUNDATION RESTORE",580,384,185,34,RestoreFoundationCommerce,display:"Restore purchases");
        }

        static readonly string[][] FoundationWardrobeNames = {
            new[]{ "Original shirt", "Red flannel", "Green polo", "Workshop tee", "Orange hi-vis", "Charcoal overalls", "Yellow hi-vis", "Navy overalls", "Tan overalls" },
            new[]{ "Original trousers", "Olive cargo", "Blue denim", "Orange hi-vis", "Charcoal overalls", "Reinforced", "Yellow hi-vis", "Navy overalls", "Tan overalls" },
            new[]{ "Bare hands", "Rubber grip", "Tan leather", "Work fabric" }
        };
        static readonly int[] FoundationShirtPacks={-1,0,0,0,4,5,4,5,5};
        static readonly int[] FoundationPantsPacks={-1,1,1,4,5,1,4,5,5};
        int wardrobeCategory, wardrobeConfirmPreset=-1;
        const int WardrobePresetCount=5;
        string wardrobeStatus="";

        void DrawFoundationWardrobe()
        {
            string[] sections={"Shirts","Trousers","Gloves","Outfit presets"};
            for(int group=0;group<sections.Length;group++)
            {
                int select=group;
                UiButton(menuPage,"WARDROBE GROUP "+group,25+188*group,70,177,37,()=>{
                    wardrobeCategory=select;wardrobeConfirmPreset=-1;wardrobeStatus="";DrawMenuPage();
                },wardrobeCategory==group,true,display:sections[group]);
            }
            if(wardrobeCategory==3){DrawWardrobePresets();return;}
            int category=wardrobeCategory;
            var names=FoundationWardrobeNames[category];
            int effective=category==2?equippedGloves:category==1?equippedPants:equippedShirt;
            for(int item=0;item<names.Length;item++)
            {
                int selected=item, x=25+(item%3)*250, y=135+(item/3)*74;
                bool available=CanEquipFoundationFinish(category,item);
                Fill(menuPage,"Wardrobe swatch",x+5,y+6,28,32,FoundationFabric.Sample(category,selected));
                if(available)
                    UiButton(menuPage,"WARDROBE "+category+" "+selected,x+41,y,196,46,()=>{
                        SetWardrobeSelection(category,selected);
                    },effective==item,true,display:names[item]);
                else
                {
                    Fill(menuPage,"Locked card",x+41,y,196,46,new Color32(27,31,35,255));
                    Label(menuPage,"Locked finish",names[item]+" · Locked",x+47,y+3,183,40,14,UiMute);
                }
            }
            Label(menuPage,"Wardrobe feedback",string.IsNullOrEmpty(wardrobeStatus)?
                "Finishes are visible on your local avatar. Hi-vis and overalls equip matching tops and trousers.":
                wardrobeStatus,25,371,743,47,16,UiMute);
        }

        bool CanEquipFoundationFinish(int group,int variant)
        {
            if(group<0 || group>=FoundationWardrobeNames.Length || variant<0 || variant>=FoundationWardrobeNames[group].Length)return false;
            if(variant==0)return true;
            return group==0?CanUseFoundationShirt(variant+5):group==1?CanUseFoundationTrousers(variant+5):CanUseFoundationGloves(variant);
        }

        void SetWardrobeSelection(int category,int variant)
        {
            if(!CanEquipFoundationFinish(category,variant))return;
            int shirt=category==0?variant:category==1?variant switch{3=>4,4=>5,6=>6,7=>7,8=>8,_=>-1}:-1;
            int pants=category==1?variant:category==0?variant switch{4=>3,5=>4,6=>6,7=>7,8=>8,_=>-1}:-1;
            if(shirt>=0 && CanEquipFoundationFinish(0,shirt))PlayerPrefs.SetInt(WardrobeShirtKey,shirt);
            if(pants>=0 && CanEquipFoundationFinish(1,pants))PlayerPrefs.SetInt(WardrobePantsKey,pants);
            if(category==2)PlayerPrefs.SetInt(WardrobeGloveKey,variant);
            PlayerPrefs.Save();ApplyEquippedFoundationWardrobe();
            wardrobeStatus=FoundationWardrobeNames[category][variant]+" equipped.";DrawMenuPage();
        }

        static string WardrobePresetKey(int slot)=>"Foundation.WardrobePreset.v1."+slot;
        static bool TryReadWardrobePreset(int slot,out int shirt,out int pants,out int gloves)
        {
            shirt=pants=gloves=0;
            if(slot<0||slot>=WardrobePresetCount)return false;
            string value=PlayerPrefs.GetString(WardrobePresetKey(slot),"");
            if(value.Length!=5 || value[1]!=':' || value[3]!=':')return false;
            shirt=value[0]-'0';pants=value[2]-'0';gloves=value[4]-'0';
            return shirt>=0 && shirt<FoundationWardrobeNames[0].Length && pants>=0 && pants<FoundationWardrobeNames[1].Length &&
                gloves>=0 && gloves<FoundationWardrobeNames[2].Length;
        }

        bool WardrobeCanUse(int shirt,int pants,int gloves)=>
            CanEquipFoundationFinish(0,shirt) && CanEquipFoundationFinish(1,pants) && CanEquipFoundationFinish(2,gloves);

        void DrawWardrobePresets()
        {
            if(!HasFoundationPremium)
            {
                Label(menuPage,"Preset locked","Outfit presets require Foundation Plus. Any saved presets stay on this headset.",25,135,743,70,22,UiCream);
                return;
            }
            for(int i=0;i<WardrobePresetCount;i++)
            {
                int slot=i,y=124+i*50;
                bool exists=TryReadWardrobePreset(slot,out var shirt,out var pants,out var gloves);
                string name="Outfit "+(slot+1);
                string details=exists?FoundationWardrobeNames[0][shirt]+" / "+FoundationWardrobeNames[1][pants]+" / "+FoundationWardrobeNames[2][gloves]:"Empty slot";
                Fill(menuPage,"Preset row",25,y,746,44,new Color32(27,31,35,255));
                Label(menuPage,"Preset name",name,35,y+2,372,19,17,UiCream,FontStyle.Bold);
                Label(menuPage,"Preset contents",details,35,y+20,406,19,13,UiMute);
                if(wardrobeConfirmPreset==slot)
                {
                    UiButton(menuPage,"WARDROBE PRESET KEEP "+i,452,y+4,143,36,()=>{
                        wardrobeConfirmPreset=-1;DrawMenuPage();
                    },display:"Keep saved");
                    UiButton(menuPage,"WARDROBE PRESET REPLACE "+i,606,y+4,155,36,()=>SaveWardrobePreset(slot,true),true,compact:true,display:"Replace outfit");
                }
                else
                {
                    if(exists && WardrobeCanUse(shirt,pants,gloves))
                        UiButton(menuPage,"WARDROBE PRESET LOAD "+i,452,y+4,143,36,()=>LoadWardrobePreset(slot),display:"Equip");
                    if(exists && !WardrobeCanUse(shirt,pants,gloves))
                        Label(menuPage,"Preset content inaccessible","Finish locked",452,y+4,143,36,14,UiMute,FontStyle.Normal,TextAnchor.MiddleCenter);
                    UiButton(menuPage,"WARDROBE PRESET SAVE "+i,606,y+4,155,36,()=>SaveWardrobePreset(slot,false),compact:true,display:"Save current");
                }
            }
            Label(menuPage,"Preset feedback",string.IsNullOrEmpty(wardrobeStatus)?
                "Save your current shirt, trousers and gloves together. Saved outfits never grant ownership.":
                wardrobeStatus,25,380,745,40,16,UiMute);
        }

        void SaveWardrobePreset(int slot,bool confirmedOverwrite)
        {
            if(!HasFoundationPremium || slot<0 || slot>=WardrobePresetCount ||
                (confirmedOverwrite && wardrobeConfirmPreset!=slot))return;
            if(!confirmedOverwrite && TryReadWardrobePreset(slot,out _,out _,out _)){
                wardrobeConfirmPreset=slot;wardrobeStatus="Replace this outfit with your current wardrobe?";DrawMenuPage();return;
            }
            ApplyEquippedFoundationWardrobe();
            if(!WardrobeCanUse(equippedShirt,equippedPants,equippedGloves))return;
            PlayerPrefs.SetString(WardrobePresetKey(slot),equippedShirt+":"+equippedPants+":"+equippedGloves);
            PlayerPrefs.Save();wardrobeConfirmPreset=-1;wardrobeStatus="Outfit "+(slot+1)+" saved on this headset.";DrawMenuPage();
        }

        void LoadWardrobePreset(int slot)
        {
            if(!HasFoundationPremium || !TryReadWardrobePreset(slot,out var shirt,out var pants,out var gloves) ||
               !WardrobeCanUse(shirt,pants,gloves))return;
            PlayerPrefs.SetInt(WardrobeShirtKey,shirt);PlayerPrefs.SetInt(WardrobePantsKey,pants);PlayerPrefs.SetInt(WardrobeGloveKey,gloves);
            PlayerPrefs.Save();wardrobeConfirmPreset=-1;ApplyEquippedFoundationWardrobe();
            wardrobeStatus="Outfit "+(slot+1)+" equipped.";DrawMenuPage();
        }

        void ApplyEquippedFoundationWardrobe()
        {
            int shirt=Mathf.Clamp(PlayerPrefs.GetInt(WardrobeShirtKey,0),0,FoundationWardrobeNames[0].Length-1);
            int pants=Mathf.Clamp(PlayerPrefs.GetInt(WardrobePantsKey,0),0,FoundationWardrobeNames[1].Length-1);
            int gloves=Mathf.Clamp(PlayerPrefs.GetInt(WardrobeGloveKey,0),0,FoundationWardrobeNames[2].Length-1);
            if(!CanEquipFoundationFinish(0,shirt))shirt=0;
            if(!CanEquipFoundationFinish(1,pants))pants=0;
            if(!CanEquipFoundationFinish(2,gloves))gloves=0;
            if(equippedShirt!=shirt || equippedPants!=pants){
                equippedShirt=shirt;equippedPants=pants;
                riggedBody?.SetFoundationClothingFinishes(shirt,pants);
            }
            if(equippedGloves!=gloves){
                equippedGloves=gloves;
                leftGlove?.SetFoundationGloveFinish(gloves);rightGlove?.SetFoundationGloveFinish(gloves);
            }
        }

    }
}

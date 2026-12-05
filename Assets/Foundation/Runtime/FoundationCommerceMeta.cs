#if UNITY_ANDROID && !UNITY_EDITOR && FOUNDATION_META_COMMERCE
using System;
using Oculus.Platform;
using Oculus.Platform.Models;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const string FoundationMetaAppId = "1407756639095581";
        const int CommercePageLimit = 12;

        bool CommerceRequestCurrent(int generation) => this && commerceGeneration == generation && commerceBusy;

        void FailFoundationMetaStore(int generation, string reason)
        {
            if (!CommerceRequestCurrent(generation)) return;
            commerceState = null;
            commerceBusy = false;
            commerceStatus = reason;
            RefreshFoundationShopUI();
        }

        void RefreshFoundationMetaStore(int generation)
        {
            try
            {
                if (!commercePlatformReady)
                {
                    if (Core.IsInitialized()) { CheckFoundationMetaOwner(generation); return; }
                    var start = Core.AsyncInitialize(FoundationMetaAppId);
                    if (start == null) { FailFoundationMetaStore(generation,"Meta store is unavailable on this install."); return; }
                    start.OnComplete(result =>
                    {
                        if (!CommerceRequestCurrent(generation)) return;
                        if (result.IsError) { FailFoundationMetaStore(generation,"Meta store is unavailable on this install."); return; }
                        CheckFoundationMetaOwner(generation);
                    });
                    return;
                }
                CheckFoundationMetaOwner(generation);
            }
            catch (Exception) { FailFoundationMetaStore(generation,"Meta store is unavailable on this install."); }
        }

        void CheckFoundationMetaOwner(int generation)
        {
            try
            {
                var appEntitlement = Entitlements.GetIsViewerEntitled();
                if (appEntitlement == null) { FailFoundationMetaStore(generation,"Could not verify this Meta install."); return; }
                appEntitlement.OnComplete(result =>
                {
                    if (!CommerceRequestCurrent(generation)) return;
                    if (result.IsError) { FailFoundationMetaStore(generation,"Use your eligible Meta Store installation for paid extras."); return; }
                    commercePlatformReady = true;
                    var state = new CommerceState();
                    try { ReadFoundationPurchasePage(generation,state,IAP.GetViewerPurchases(),0); }
                    catch (Exception) { FailFoundationMetaStore(generation,"Could not verify purchases. Your free workshop is unchanged."); }
                });
            }
            catch (Exception) { FailFoundationMetaStore(generation,"Could not verify this Meta install."); }
        }

        void ReadFoundationPurchasePage(int generation, CommerceState state, Request<PurchaseList> request, int page)
        {
            const string message = "Could not verify purchases. Your free workshop is unchanged.";
            if (request == null || page >= CommercePageLimit) { FailFoundationMetaStore(generation,message); return; }
            request.OnComplete(result =>
            {
                if (!CommerceRequestCurrent(generation)) return;
                if (result.IsError || result.Data == null) { FailFoundationMetaStore(generation,message); return; }
                try
                {
                    var offers = commerceConfig.Skus();
                    DateTime now = DateTime.UtcNow;
                    foreach (var purchase in result.Data)
                    {
                        if(purchase==null || string.IsNullOrEmpty(purchase.ID) || Array.IndexOf(offers,purchase.Sku)<0)continue;
                        if(purchase.Type==ProductType.Durable && Array.IndexOf(offers,purchase.Sku)<CommercePlus)
                            state.durable.Add(purchase.Sku);
                        else if(purchase.Type==ProductType.Subscription &&
                            (purchase.Sku==commerceConfig.plusTier || purchase.Sku==commerceConfig.plusTier+PlusPlanSuffix) &&
                            purchase.ExpirationTime.HasValue)
                        {
                            DateTime expiry = purchase.ExpirationTime.Value.ToUniversalTime();
                            if(expiry>now && expiry>state.plusUntilUtc)state.plusUntilUtc=expiry;
                        }
                    }
                    if (result.Data.HasNextPage)
                        ReadFoundationPurchasePage(generation,state,IAP.GetNextPurchaseListPage(result.Data),page+1);
                    else ReadFoundationCatalogPage(generation,state,IAP.GetProductsBySKU(offers),0);
                }
                catch(Exception) { FailFoundationMetaStore(generation,message); }
            });
        }

        void ReadFoundationCatalogPage(int generation, CommerceState state, Request<ProductList> request, int page)
        {
            if (request == null || page >= CommercePageLimit) { CompleteFoundationMetaStore(generation,state,false); return; }
            request.OnComplete(result =>
            {
                if (!CommerceRequestCurrent(generation)) return;
                if (result.IsError || result.Data == null) { CompleteFoundationMetaStore(generation,state,false); return; }
                try
                {
                    string[] offers=commerceConfig.Skus();
                    foreach (var product in result.Data)
                    {
                        if(product==null || string.IsNullOrWhiteSpace(product.FormattedPrice) ||
                            product.FormattedPrice.Length>48 || string.IsNullOrWhiteSpace(product.Description))continue;
                        int i=Array.IndexOf(offers,product.Sku);
                        // Never interpret a billing-tier/base SKU as monthly. Only expose Meta's exact monthly
                        // plan so an incorrectly configured annual tier cannot look like a monthly product.
                        if((i>=0 && i<CommercePlus && product.Type==ProductType.Durable) || (i==CommerceMonthly && product.Type==ProductType.Subscription))
                            state.products[product.Sku]=new VerifiedOffer{sku=product.Sku,price=product.FormattedPrice};
                    }
                    if(result.Data.HasNextPage)
                        ReadFoundationCatalogPage(generation,state,IAP.GetNextProductListPage(result.Data),page+1);
                    else CompleteFoundationMetaStore(generation,state,true);
                }
                catch(Exception) { CompleteFoundationMetaStore(generation,state,false); }
            });
        }

        void CompleteFoundationMetaStore(int generation,CommerceState state,bool catalogComplete)
        {
            if(!CommerceRequestCurrent(generation))return;
            if(!catalogComplete)state.products.Clear();
            commerceState=state;
            commerceFreshUntil=Time.realtimeSinceStartup+90f;
            commerceBusy=false;
            commerceStatus = !catalogComplete ? "Ownership checked, but the Meta catalogue did not load. Try restoring purchases." :
                state.products.Count > 0 ? "Purchases open in Meta's checkout." : "No offers are available on this Meta account.";
            RefreshFoundationShopUI();
        }

        void OpenFoundationMetaCheckout(int generation,string sku)
        {
            const string notCompleted="Checkout was cancelled or couldn’t be confirmed. Restore purchases to check again.";
            try
            {
                var checkout=IAP.LaunchCheckoutFlow(sku);
                if(checkout==null){ FailFoundationMetaStore(generation,notCompleted);return; }
                checkout.OnComplete(result=>
                {
                    if(!CommerceRequestCurrent(generation))return;
                    commerceBusy=false;
                    if(result.IsError){ commerceStatus=notCompleted; RefreshFoundationShopUI();return; }
                    // Checkout success is not a grant. Re-fetch ownership and the subscription expiry.
                    commerceState=null;
                    RefreshFoundationCommerce();
                });
            }
            catch(Exception){ FailFoundationMetaStore(generation,notCompleted); }
        }
    }
}
#endif

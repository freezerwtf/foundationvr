# Foundation commerce readiness

The game has a Store and Wardrobe page, six one-off cosmetic offers (Work Shirts, Work Trousers, Work Gloves, Hi-Vis Crew, Workshop Overalls, and Starter Workwear including the first three), and Foundation Plus wired to the toolbelt access check. The wardrobe variants are original fabric/material designs on the existing real geometry. The main construction game, base materials/tools, base wardrobe, multiplayer and ordinary saves do not need commerce. First-person clothes and gloves are locally selected; the relay currently only synchronizes the free multiplayer palette. Never use appearance, a username, or a local preference to establish server permissions or ownership.

No purchase is enabled in a default build, and there are no hard-coded prices, owner entitlements, or mock payment routes. Starting the game offline/sideloaded leaves ordinary content available. `PlayerPrefs` stores selections only, not entitlement records. The Android store path is deliberately compiled only under `FOUNDATION_META_COMMERCE` and is dormant without an activation asset. Later store enablement is separate from Beta publication.

## Official references and verified package prerequisite

- https://developers.meta.com/vr/documentation/unity/ps-iap/
- https://developers.meta.com/vr/resources/add-ons-setup/
- https://developers.meta.com/vr/documentation/unity/ps-migrate-to-horizon-platform-sdk/
- https://npm.developer.oculus.com/-/web/detail/com.meta.xr.sdk.platform

Verified `com.meta.xr.sdk.platform@210.0.0` at Meta's npm registry. It declares Unity 6000.0, Unity UI, Input System and Newtonsoft 3.2.1. The shipped `Oculus.Platform.asmdef` also references `Oculus.VR`, which is absent in Foundation's existing OpenXR-only project and not declared as a dependency in the registry metadata. For a **separate disposable candidate**, add and verify compatible official Meta Core and Meta Platform SDK 210 packages using Unity Package Manager, with existing Input System/OpenXR versions retained and no duplicate OpenXR loader. Inspect the exact Android manifest, startup, tracking, and existing Beta multiplayer on Quest before enabling the define or committing dependency changes. The v210 package needs Unity 6, and Meta notes v207+ for working async initialization.

## Rollout checklist

1. Obtain authorization for required platform shopping and creator settings; have the authorized owner finish the payment/tax/age and Data Use Checkup requirements. Do not ask anyone for a Meta secret or store private information in Unity. The app ID is public configuration; the build must stay the entitled Meta testing/distribution package.
2. Use the following matching draft SKU mapping, which is not proof that any product is configured or approved: Work Shirts `foundation_work_shirts`, Trousers `foundation_work_trousers`, Gloves `foundation_work_gloves`, Hi-Vis `foundation_hi_vis_crew`, Overalls `foundation_workshop_overalls`, Starter Workwear `foundation_starter_workwear`. All six are durable; the bundle must grant no other SKUs. The Foundation Plus SKU still needs a verified monthly configuration, all advertised benefits tested, and approval before it can sell. Planned benefits such as expanded saves or blueprint libraries are not claimed in this version's shop.
3. **Test only after products are eligible.** Use Meta’s approved test users and test transactions to verify checkout cancellation, real ownership restore, no duplicate bundle purchases, subscriber expiry/cancellation, offline defaults, fresh-account behaviour, account swaps, and Quest 2/3 controls. Recurring payments and charges are never tested from a real payer account by automation.
4. Once reviewed, add an intentionally configured Resources text asset named `FoundationCommerceActivation.json` (the asset is deliberately absent from this candidate) with keys `enableReviewedCatalog`, `shirts`, `trousers`, `gloves`, `bundle`, `hiVis`, `overalls` and `plusTier`; use exact values from the reviewed dashboard. Until Plus itself is cleared, additionally keep `enableMonthlyPlus` false and leave `plusTier` unset; one-offs can be approved separately. Set the Android-only compile define only in the approved commerce candidate. Use actual locale-formatted Meta prices. Ensure Meta returns an exact monthly virtual plan, or a separate verified monthly-only design before supporting the base SKU. Never show a base SKU as a monthly charge by assumption.
5. Refresh uses live paginated Meta ownership after app entitlement, refuses remote catalog data with unknown product type, never restores paid benefits from local settings, and re-reads ownership after checkout. A successful checkout callback alone cannot grant benefits. Locally gated access has no server-economy authority. Use the official verified server-side path before adding paid multiplayer capabilities or proof of ownership to shared state.

Use a signed and legally authorised release process and make no paid products available until their promised cosmetics/benefits and easy account management work end to end.


## Shop states in this candidate

The current sideload has a catalogue preview, not checkout. It shows one preview notice and keeps the free wardrobe accessible. It does not display invented prices, repeated availability badges, or an inert Restore purchases button. An approved, eligible commerce build shows separate offline, ownership-check, restore, and catalogue-failure messages; only current verified Meta offers enable checkout.

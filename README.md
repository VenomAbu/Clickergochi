# Clickergochi

![Unity](https://img.shields.io/badge/Unity-6000.3.10f1-black?logo=unity)
![Render Pipeline](https://img.shields.io/badge/Rendering-URP_17.3-blue)
![Language](https://img.shields.io/badge/Language-C%23-green?logo=csharp)
![Platform](https://img.shields.io/badge/Platform-Android-blue?logo=android)
![Orientation](https://img.shields.io/badge/Orientation-Portrait-lightgrey)
![Ads](https://img.shields.io/badge/Ads-LevelPlay_9.6-orange)

**Clickergochi** (in-game name: **Slime Clicker!!**) is a mobile idle/clicker pet-care game built in Unity. Tap the slime to earn **goo**, keep its **hunger / fun / hygiene** meters alive, evolve three rooms (**Bedroom → Kitchen → Bathroom**), upgrade furniture that boosts clicking, passive production and crits, feed it special foods, collect sticker packs, unlock slime and furniture skins, and come back to offline goo production.

---

## Screenshots

<img width="406" height="721" alt="Clickergochi" src="https://github.com/user-attachments/assets/cd7c32fb-6845-42e8-8160-8b6136f77532" />

---

## Tech Stack

| | |
|---|---|
| **Engine** | Unity 6000.3.10f1 (Unity 6) |
| **Rendering** | Universal Render Pipeline (URP 17.3) |
| **Language** | C# |
| **UI** | uGUI + TextMeshPro |
| **Input** | Unity Input System (touch + mouse) |
| **Ads** | Unity LevelPlay 9.6 (banner / interstitial / rewarded) |
| **Persistence** | JSON via `JsonUtility` in `Application.persistentDataPath` |
| **Platform** | Android, portrait (min SDK 26, target 34) |

## Main Scene

Only one scene is used by the game — it is the single entry in **Build Settings**:

| Scene | Purpose |
|---|---|
| `Assets/_Project/Scene/MainScene.unity` | Whole game: rooms, slime, HUD, shops, popups, ads |

## Running the Project

1. Open the project folder in Unity Hub.
2. Use **Unity 6000.3.10f1** or a compatible Unity 6 version.
3. Open `Assets/_Project/Scene/MainScene.unity`.
4. Press **Play**.

> **Ads in the Editor:** LevelPlay never shows real ads in the Editor. The rewarded flow automatically falls back to a full-screen **test ad overlay** (must be watched to the end). Real ads only run in Android/iOS builds, and the app key / ad unit IDs in `AdsManager` must be replaced with your own LevelPlay dashboard values.

> **Save file:** `save.json` in `Application.persistentDataPath`. Delete it (or use the in-game reset buttons) to start from zero.

---

## Controls

| Action | Input |
|---|---|
| Earn goo | Tap / click the slime |
| Change room | Horizontal swipe, or the on-screen arrows (once a second room is unlocked) |
| Open a HUD panel | Tap **Album**, **Shop**, **Food**, **Room Lvl**, **AD** buttons |
| Buy / equip | Tap a card, then confirm in the popup |
| Squash a cockroach | Tap it 3 times |
| Catch the parachute gift | Tap the falling box before it lands |

---

## Gameplay Loop

1. **Tap the slime** to earn goo. Click value scales with the current room's level, the click-bonus furniture, crits and temporary multipliers.
2. **Care for the slime** — feed it, play with it and keep it clean. The three meters decay by real (wall-clock) time, even while the app is closed.
3. **Evolve the current room** with goo. Each new room level resets *only that room's* furniture and raises its maximum furniture level.
4. **Unlock new rooms:** the Kitchen opens at **Bedroom Lv.30**, the Bathroom at **Kitchen Lv.30**.
5. **Upgrade furniture** — producers generate goo/s (online and offline), click pieces add bonus per tap, crit pieces raise critical chance.
6. **Buy food** for instant rewards, timed buffs, discounts, extra stickers or extra hunger.
7. **Open sticker packs** for permanent multiplicative bonuses; duplicates upgrade a sticker's rarity.
8. **Watch rewarded ads** for the daily reward ladder (Euphoria boost → Golden Pack → Common Packs → click goo).
9. **Collect skins** for the slime and for the furniture.
10. **Close the app** and come back later to a goo production payout, capped at 8 hours.

---

## Main Structure

```
Assets/
├── Scripts/
│   ├── SaveManager.cs          # JSON save, debounced writes, lifecycle flush
│   ├── SaveData.cs             # Serialized schema + Normalize() migrations
│   ├── ClickerManager.cs       # (legacy prototype)
│   ├── ObjectStats.cs          # (legacy prototype)
│   └── LevelUpManager.cs       # (legacy prototype)
└── _Project/
    ├── Scene/
    │   └── MainScene.unity     # only scene in Build Settings
    ├── Scripts/
    │   ├── SlimeManager.cs         # goo, clicks, care stats, euphoria, multipliers
    │   ├── FurnitureManager.cs     # room/furniture progression, effects, AFK
    │   ├── FoodBonusManager.cs     # food effects, timed buffs, discounts
    │   ├── FoodItemData.cs         # food ScriptableObject model
    │   ├── StickerManager.cs       # sticker effects (catalog)
    │   ├── StickerCollection.cs    # sticker ownership/rarity in the save
    │   ├── ParachuteEventManager.cs# random parachute gift event
    │   ├── Audio/                  # GameAudioManager (SFX/music/mute)
    │   ├── Ads/                    # LevelPlay + rewarded bridge + daily flow
    │   ├── Feels/                  # UI transitions, juice, effects
    │   ├── Navegation/             # horizontal rooms + vertical panels
    │   ├── Popups/                 # PopupController + furniture/skin/sticker popups
    │   ├── UI/                     # HUD, shops, album, roaches, backgrounds
    │   └── Resources/
    │       ├── Food/               # 10 food assets
    │       ├── Furniture/          # 9 furniture assets
    │       ├── FurnitureSkins/     # 18 furniture skin assets
    │       ├── SlimeSkins/         # 3 slime skin assets
    │       └── Stickers/           # 10 sticker assets
    ├── UI/                     # Fonts, sprites, videos, render textures
    └── Shader/                 # Background scroll / dissolve / UI shaders
```

### Script Breakdown

| Script | Responsibility |
|---|---|
| `SaveManager.cs` | Singleton JSON save: debounced writes (`0.75 s`, max `3 s`), `BeforeSave`/`SaveDataChanged` events, flush on pause/quit |
| `SaveData.cs` | Serialized schema for goo, care stats, rooms, furniture, skins, stickers, food buffs, ad rewards; `Normalize()` sanitizes and migrates old saves |
| `SlimeManager.cs` | Goo wallet, click calculation, care-stat decay, mood, Euphoria, Fun bonus, global multipliers |
| `FurnitureManager.cs` | Per-room levels, room unlocks, furniture upgrades, effect aggregation, online/offline production |
| `FoodBonusManager.cs` | Food purchases, timed buffs, instant rewards, discounts, AFK/crit/event bonuses |
| `FoodItemData.cs` | `ScriptableObject` food catalog with per-rarity tiers and effect descriptions |
| `StickerManager.cs` | Loads the sticker catalog and sums effect values by type |
| `StickerCollection.cs` | Ownership and per-sticker rarity in the save; duplicate upgrade rules |
| `StickerData.cs` | Sticker `ScriptableObject` (rarity, effect kind and per-tier values) |
| `ParachuteEventManager.cs` | Random parachute event: roll, fall animation and claim reward |
| `HygieneCockroachManager.cs` | Cockroach spawning tied to hygiene, tap damage, squash rewards |
| `HorizontalNavegationController.cs` | Room carousel: swipes, locked-room gates, arrow visibility, viewport clipping |
| `VerticalNavegationController.cs` | HUD panel stack (Album/Shop/Food/skins/room levels) and transitions |
| `RoomController.cs` | Per-room level bar and the room's `Number LVL Text` |
| `RoomLevelPanelController.cs` | Room upgrade cards, prices, unlock requirements and confirmed purchase |
| `MainHUDUGUIController.cs` | Main HUD: click relay, goo counter, care gauges, bubbles, Euphoria visuals, audio icons |
| `PopupController.cs` | Popup hub: furniture, furniture-skin, sticker and confirm popups, plus the offline-gain toast |
| `PopupMovelController.cs` | Furniture popup: level, price, effect, upgrade with confirmation |
| `PopupSkinMovelController.cs` | Furniture skin shop popup (owned/buy/equip) |
| `PopupStickerController.cs` | Sticker detail popup |
| `FurnitureShopUI.cs` | Runtime furniture shop cards, compact/percent number formatting |
| `FoodShopUGUIController.cs` | Food shop panel/cards, purchase and hunger rules |
| `PackShopUGUIController.cs` | Sticker pack UI: gacha odds, pack animation, reveal, duplicate rewards |
| `StickerAlbumUGUIController.cs` | Sticker album grid and unseen badges |
| `SkinShopUGUIController.cs` | Furniture skin shop (cards, buy, equip) |
| `SlimeSkinShopUGUIController.cs` | Slime skin shop and equipped-model switching |
| `GameAudioManager.cs` | Central audio: SFX/music volumes, independent mutes, fallback synthesis, pack/Euphoria sequences |
| `AdsManager.cs` | LevelPlay init, banner/interstitial/rewarded ads, test-suite flag |
| `RewardedAdBridge.cs` / `LevelPlayRewardedProvider.cs` | Rewarded-ad abstraction and LevelPlay adapter |
| `AdRewardGoldenPackFlow.cs` | Daily rewarded-ad ladder, room capture/restore and pack reveal |
| `UITransitionController.cs` / `UIFeelGeral.cs` | Panel transitions and UI juice |
| `CanvasVideoBackground.cs` / `ScrollingBackgroundController.cs` | Animated/video backgrounds per room |

> The three `Assets/Scripts` prototype scripts (`ClickerManager`, `ObjectStats`, `LevelUpManager`) belong to the early 3D raycast prototype and are not used by `MainScene`.

---

## Systems in Detail

### Save & Persistence (`SaveManager.cs`, `SaveData.cs`)

A single `SaveData` object serialized to `save.json`, with all gameplay systems sharing the same source of truth:

- `RequestSave()` debounces disk writes (`saveDebounceSeconds = 0.75`, forced after `maxSaveWaitSeconds = 3`).
- `BeforeSave` lets `SlimeManager` settle pending care decay before the file is written; `SaveDataChanged` refreshes the UI.
- `OnApplicationPause(true)` and `OnApplicationQuit` force a flush, so an OS kill cannot lose the last actions.
- `Normalize()` runs on every load: clamps levels/costs, removes null or duplicated IDs, fills lists missing from old saves, and migrates the legacy `comodoLevel` into `quartoLevel`.
- Time-sensitive systems store **UTC strings** (`lastSaveUtc`, `lastCareDecayUtc`, `lastAfkUtc`, `euphoriaEndUtc`) so timezone changes cannot distort decay or offline production.

### Rooms & Furniture Progression (`FurnitureManager.cs`)

Each of the three rooms levels up independently:

```
room upgrade cost = 1000 × 2^(nextLevel − 2)     // max level 100
```

- **Bedroom** starts unlocked at Lv.1.
- **Kitchen** unlocks when Bedroom reaches **Lv.30**.
- **Bathroom** unlocks when Kitchen reaches **Lv.30**.
- Unlocks are *derived from levels*, so an old save that already reached the requirement unlocks automatically — no manual flags.

Upgrading a room:

- resets **only that room's** three furniture pieces back to level 0;
- raises their maximum furniture level by **+5** per room level (global cap 100).

Furniture unlocks at room level **2 / 5 / 10** and costs:

```
furniture cost = ceil(base[5 | 42 | 1185] × 1.4^level)
```

Each room repeats the same trio of roles:

| Role | Bedroom | Bathroom | Kitchen | Effect |
|---|---|---|---|---|
| Producer | Bed | Toilet | Fridge | `5 × 2^(level − 1)` goo/s |
| Click bonus | Wardrobe | Bathtub | Microwave | `1.2^level − 1` extra per click |
| Crit | Dresser | Sink | Table | `0.35%` crit chance per level (35% cap) |

Effects **sum across unlocked rooms** (e.g. all three producers add to the AFK rate). Furniture in a locked room contributes **0**, but its saved level is preserved and returns when the room unlocks.

### Click Economy (`SlimeManager.RegisterClick`)

```
base      = baseGooPerClick × currentRoomLevel × (1 + Walkman sticker)
normal    = base × (1 + wardrobeBonus) × (1 + RetroController sticker) × globalMultiplier
critical  = base × 5 × (1 + RetroController sticker) × globalMultiplier
global    = euphoriaMultiplier × funBonusMultiplier
```

- Crit chance = crit furniture + Omelette buff + Dino sticker, clamped to 100%.
- Crits use the **5×** multiplier without the wardrobe bonus.
- Clicking also refills **Fun**; reaching 100% starts the **Fun bonus** (×2 for 20 clicks / 30 s, extended by the Virtual Pet sticker).

### Care Stats, Mood & Euphoria (`SlimeManager.cs`)

- **Hunger, Fun and Hygiene** live in `0..1` and decay by **wall-clock time** (per-hour rates configured in the Inspector), including while the app is closed.
- The slime's face is driven by the **lowest** meter (5 mood tiers): `:(`, `:|`, `:0`, `:P`, `:)`.
- **Euphoria** triggers automatically when all three meters are ≥ **95%**:
  - lasts **4 hours** and charges down over that time;
  - multiplier scales with remaining charge: `1 + 0.25 × tier` (up to **×2**);
  - the first rewarded ad doubles it (up to **×4**).

### Hygiene & Cockroaches (`HygieneCockroachManager.cs`)

| Hygiene | Cockroaches |
|---|---|
| 80–100% | none |
| 60–79% | 1 |
| 30–59% | 2 |
| 0–29% | 3 |

Each cockroach bounces around the HUD, needs **3 taps**, and grants **+35% hygiene** (the last one sets it to 100%).

### Food & Buffs (`FoodBonusManager.cs`, `FoodItemData.cs`)

Ten foods, each with Caseira / Artesanal / Gourmet tiers:

| Food | Effect |
|---|---|
| Pizza | +% AFK goo for a limited time |
| Omelette | +% crit chance for a limited time |
| Macarrão | +% random-event chance for a limited time |
| Cookie | Instant goo equal to X clicks |
| Pudim | Instant goo equal to X minutes of production |
| Fruit | Restores Hunger |
| Sandwich | −% on the **next** furniture upgrade |
| Milkshake | −% on the **next** room upgrade |
| Pancakes | +X stickers on the **next** pack |
| Cake | Instant goo equal to X% of the next room cost |

- Eating requires Hunger below 100% and costs goo.
- Timed buffs of *different* foods stack; timed buffs expire by wall clock too.
- **Discounts never stack** — the biggest one is kept and consumed on the next successful purchase.
- Food bonuses are applied **multiplicatively** over furniture/room values, not added to them.

### Sticker Packs & Album (`PackShopUGUIController.cs`, `StickerCollection.cs`)

- **Common Pack** odds: 60% Common / 30% Epic / 10% Legendary.
- **Golden Pack** odds: 30% Common / 40% Epic / 30% Legendary.
- 10 stickers, each tied to a system effect (AFK, click, click-base, furniture discount, room discount, crit, fun duration, food duration, Euphoria AFK, and a reserved event-chance slot).
- Duplicates upgrade the sticker: **Common → Epic → Legendary**. A duplicate Legendary converts into goo equal to **300 clicks**.
- The actual rarity lives in the save (not in the asset), so upgrades persist.
- Sticker effects of the same type **sum together**, then apply as multiplicative factors on top of furniture/room/food bonuses.
- The album tracks "new" badges per sticker and on the HUD album button.

> The pack price labels (`2.000` / `10.000`) are presentation-only in the current prototype: opening a pack does not debit goo yet.

### Skins (`SkinShopUGUIController.cs`, `SlimeSkinShopUGUIController.cs`)

- **Slime skins:** 3 assets; the 3D models are stacked under `Slimes3D` and only the equipped one is active. The default skin is free; purchases are confirmed.
- **Furniture skins:** 18 assets for the bathroom/kitchen furniture. Index 0 is the original sprite and is always free.
- Owned skins are stored by stable ID in the save. Old saves open with the default skin — nothing is unlocked automatically.

### Rewarded Ads (`Ads/*`)

A daily reward ladder keys off the player's **local day**:

| Ad of the day | Reward |
|---|---|
| 1st | Euphoria multiplier ×2 (→ up to ×4) |
| 2nd | Golden Pack |
| 3rd and 4th | Common Pack |
| 5th+ | Goo equal to 300 clicks |

- Only a **watched-to-the-end** ad credits the reward; skip/fail gives nothing.
- The flow captures the current room, plays the ad, reveals the pack, and returns to the same room on exit.
- Editor builds use a 10-second full-screen test overlay; device builds use LevelPlay.
- Make sure the app key / ad unit IDs in `AdsManager` match your LevelPlay dashboard before shipping (the iOS IDs are empty).

### Offline / AFK Production (`FurnitureManager.cs`)

- `lastAfkUtc` is the UTC baseline. On `Start` and on resume, the elapsed time is credited at the full production rate (producers + food/sticker/Euphoria multipliers).
- Cap: **8 hours** per return; efficiency: **100%** (both configurable).
- Going to background flushes pending production and saves the `(goo, timestamp)` pair, so an OS kill cannot double-credit or lose time.
- Returning from a meaningful gap shows a **fade-in toast** with the compact amount (`+1.23K goo offline!`), managed by `PopupController`.
- Expired food buffs are pruned *before* the offline rate is computed, so buffs that ended during the absence do not pay out.

### Navigation & Panels (`Navegation/*`)

- **Horizontal:** three room panels in a carousel; swipes commit at 25% of the viewport (with a 1.35× boost when starting in the center third). Locked rooms are skipped, and the navigation arrows only appear once a room beyond the Bedroom is unlocked.
- **Vertical:** panel stack for Album, Shop and Food (plus shop sub-panels: slime skins, sticker packs, furniture skins, room levels), with transitions and the current room captured/restored on close.
- Viewport clipping keeps each room's large background from bleeding into the next screen on narrow devices.

### UI, Popups & Audio

- `PopupController` is the single hub for the scene's popups; **every purchase asks for confirmation** through `PopUpConfirm`.
- Several controllers (`FoodShopUGUIController`, `SkinShopUGUIController`, `StickerAlbumUGUIController`, `SlimeSkinShopUGUIController`, `RoomLevelPanelController`) are attached at runtime to existing scene panels, so the scene keeps only the layout.
- `GameAudioManager` owns SFX/music volumes and independent mutes, synthesizes fallback clips when an asset is missing, and orchestrates the pack-opening and Euphoria music sequences.
- Numbers are abbreviated everywhere (`999`, `1.23K`, `45.6M`, `789B`, …) in the HUD, shop prices and toasts.

### Random Parachute Event (`ParachuteEventManager.cs`)

- Every **30 s**, a **25%** roll may drop a gift on a parachute.
- The box falls for **5 s**; tapping it before it lands grants `currentProductionPerSecond × 500` goo instantly. Missing it loses the reward.
- Only runs while the game is open; the Macarrão buff multiplies the event chance.

---

## Quick Configuration Points

| System | Where to tune |
|---|---|
| Room unlock levels | `FurnitureManager.cozinhaUnlockLevel` / `banheiroUnlockLevel` (30) |
| Room max level | `FurnitureManager.maxComodoLevel` (100) |
| Room upgrade base cost | `FurnitureManager.comodoBaseCost` (1000, ×2 per level) |
| Furniture cap gain per room level | `FurnitureManager.maxLevelGainPerComodo` (5) |
| Crit multiplier | `FurnitureManager.critMultiplier` (5×) |
| Bed tick / passive save | `FurnitureManager.bedTickSeconds`, `passiveSaveIntervalSeconds` |
| Offline cap / efficiency | `FurnitureManager.maxOfflineHours` (8) / `offlineEfficiency` (1) |
| Care decay rates | `SlimeManager` Inspector (per-hour rates) |
| Euphoria duration / trigger | `SlimeManager.euphoriaDurationHours` (4) / `euphoriaTriggerThreshold` (0.95) |
| Fun bonus | `SlimeManager.funBonusClickCount` (20), `funBonusClickMultiplier` (2), `funBonusDurationSeconds` (30) |
| Food catalog & prices | `Resources/Food` assets (`FoodItemData.tiers`) |
| Sticker catalog & effects | `Resources/Stickers` assets (`StickerData`) |
| Pack odds | `PackShopUGUIController.comumPackChances` / `goldenPackChances` |
| Legendary duplicate reward | `PackShopUGUIController.legendaryDuplicateClicks` (300) |
| Parachute event | `ParachuteEventManager.checkIntervalSeconds` (30), `spawnChance` (0.25), `bonusMultiplier` (500) |
| Slime skins | `Resources/SlimeSkins` assets |
| Furniture skins | `Resources/FurnitureSkins` assets |
| Ad IDs | `AdsManager` app key / banner / interstitial / rewarded fields |
| Save debounce | `SaveManager.saveDebounceSeconds` (0.75) / `maxSaveWaitSeconds` (3) |

---

## Development Notes

- **One scene, runtime wiring:** `MainScene` is the only build scene. Many UI controllers are attached to existing panels at runtime (`Install()` / `OpenRoomLvlPanel()`), which keeps scene YAML edits to a minimum.
- **Per-room progression with derived unlocks:** rooms own their levels; kitchen/bathroom unlocks are computed from those levels, so old saves migrate without flags or freebies.
- **Mobile-first lifecycle:** `OnApplicationPause` and `OnApplicationQuit` both flush production and save; the AFK clock is UTC so timezone changes and DST are harmless.
- **Multiplicative vs additive:** food and stickers multiply on top of furniture/room values; same-type sticker effects sum first. Discounts are exclusive (largest wins, consumed on use).
- **Safe old saves:** `SaveData.Normalize()` is the single gate for hand-edited/legacy JSON — it clamps, dedupes and migrates the old `comodoLevel` into `quartoLevel`.
- **Legacy scripts:** `ClickerManager`, `ObjectStats` and `LevelUpManager` are kept only as the early 3D prototype and are not referenced by the current scene.
- **Prototype caveats:** pack prices are labels only, furniture-skin placeholders may be generated at runtime until final art arrives, and LevelPlay IDs must be replaced before release.
- Code comments are written in Portuguese (pt-BR) as learning documentation.

## About

Clickergochi / **Slime Clicker!!** is a mobile idle clicker developed by **Too Many Stickers!!** as a portfolio project. It covers the full loop of a modern clicker — click economy, pet-care decay, per-room progression, gacha stickers, cosmetic skins, rewarded ads and offline production — built entirely around one UGUI scene.

---
*Built with Unity 6 · URP · C# · LevelPlay*

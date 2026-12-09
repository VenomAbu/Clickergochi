# Slime Clicker!!

![Unity](https://img.shields.io/badge/Unity-6000.3.10f1-black?logo=unity)
![Render Pipeline](https://img.shields.io/badge/Rendering-URP_17.3-blue)
![Language](https://img.shields.io/badge/Language-C%23-green?logo=csharp)
![Platform](https://img.shields.io/badge/Platform-Android%20%7C%20WebGL-blue?logo=android)
![Orientation](https://img.shields.io/badge/Orientation-Portrait-lightgrey)
![Ads](https://img.shields.io/badge/Ads-LevelPlay_9.6-orange)
![Balance](https://img.shields.io/badge/Balance-JSON-blueviolet)

**Slime Clicker!!** is a mobile idle/clicker pet-care game built in Unity. Tap the slime to earn **goo**, keep its **hunger / fun / hygiene** meters alive, evolve three rooms (**Bedroom → Kitchen → Bathroom**), upgrade furniture that boosts clicking, passive production and crits, feed it special foods, collect daily sticker packs, unlock slime and furniture skins, and come back to offline goo production. Game balance is data-driven through a single `balance.json` that can also be tuned live in the GD WebGL build.

---

## Screenshots

<img width="347" height="464" alt="image" src="https://github.com/user-attachments/assets/2eae1cf9-ee90-4010-ab94-d8f829b65e78" />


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
| **Balance** | JSON (`Resources/Balance/balance.json`) + runtime override bridge |
| **Platform** | Android, portrait (min SDK 26, target 34); WebGL build for the GD balance site |

## Main Scene

Only one scene is used by the game — it is the single entry in **Build Settings**:

| Scene | Purpose |
|---|---|
| `Assets/_Project/Scene/MainScene.unity` | Whole game: loading screen, rooms, slime, HUD, shops, popups, present event, ads |

## Running the Project

1. Open the project folder in Unity Hub.
2. Use **Unity 6000.3.10f1** or a compatible Unity 6 version.
3. Open `Assets/_Project/Scene/MainScene.unity`.
4. Press **Play**.

> **Balance data:** the game loads `Assets/_Project/Resources/Balance/balance.json` on startup. If the file is missing, the Inspector values in the managers are used as fallbacks. Use **Tools → Clickergochi → Importar Balanceamento (JSON) para Android** to bring a JSON exported by the GD site into the project, and **Exportar Balanceamento Atual** to generate one.

> **WebGL / GD site:** **Tools → Clickergochi → Build WebGL para Site GD** configures a GitHub Pages-compatible WebGL build (Gzip + decompression fallback) and writes it to the balance-site folder. The WebGL build exposes a live bridge (`WebBalanceBridge`) so the GD page can push balance JSON and read telemetry without rebuilding.

> **Ads in the Editor:** LevelPlay never shows real ads in the Editor. The rewarded flow automatically falls back to a full-screen **test ad overlay** (must be watched to the end). Real ads only run in Android/iOS builds, and the app key / ad unit IDs in `AdsManager` must be replaced with your own LevelPlay dashboard values.

> **Save file:** `save.json` in `Application.persistentDataPath`. Delete it (or use the in-game reset buttons) to start from zero. The daily cycle turns over at **07:00 local time**.

---

## Controls

| Action | Input |
|---|---|
| Earn goo | Tap / click the slime |
| Change room | Horizontal swipe, or the on-screen arrows |
| Open a HUD panel | Tap **Album**, **Shop**, **Food**, **Room Lvl**, **AD** buttons |
| Buy / equip | Tap a card, then confirm in the popup |
| Squash a cockroach | Tap it 3 times |
| Catch the present | Tap the falling gift **5 times** before it lands |

---

## Gameplay Loop

1. **Tap the slime** to earn goo. Click value scales with the current room's level, the click-bonus furniture, stickers, crits and temporary multipliers.
2. **Care for the slime** — feed it, play with it and keep it clean. The three meters decay by real (wall-clock) time, even while the app is closed.
3. **Evolve the current room** with goo. Each new room level resets *only that room's* furniture and raises its maximum furniture level.
4. **Unlock new rooms:** the Kitchen opens at **Bedroom Lv.30**, the Bathroom at **Kitchen Lv.30**.
5. **Upgrade furniture** — producers generate goo/s (online and offline), click pieces add bonus per tap, crit pieces raise critical chance.
6. **Buy food** for instant rewards, timed buffs, discounts, extra stickers or a higher hunger cap.
7. **Open sticker packs** for daily multiplicative bonuses; duplicates upgrade a sticker's rarity.
8. **Watch rewarded ads** for the daily reward ladder (Euphoria boost → Golden Pack → Common Packs → click goo).
9. **Collect skins** for the slime and for the furniture.
10. **Close the app** and come back later to a goo production payout, capped at 8 hours.
11. **Catch the present** while the game is open to trigger a temporary click multiplier.

---

## Main Structure

```
Assets/
├── Scripts/
│   ├── SaveManager.cs          # JSON save, debounced writes, daily 07:00 reset
│   ├── SaveData.cs             # Serialized schema + Normalize() migrations
│   ├── DailyResetSchedule.cs   # Local-day cycle that turns at 07:00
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
    │   ├── Balance/                # GameBalanceConfig, runtime, WebGL bridge
    │   ├── Editor/                 # balance JSON importer + WebGL build menu
    │   ├── Audio/                  # GameAudioManager (SFX/music/mute)
    │   ├── Ads/                    # LevelPlay + rewarded bridge + daily flow
    │   ├── Feels/                  # UI transitions, juice, effects
    │   ├── Navegation/             # horizontal rooms + vertical panels
    │   ├── Popups/                 # PopupController + furniture/skin/sticker popups
    │   ├── UI/                     # HUD, shops, album, loading, present, FX
    │   └── Resources/
    │       ├── Food/               # 10 food assets
    │       ├── Furniture/          # 9 furniture assets
    │       ├── FurnitureSkins/     # 18 furniture skin assets
    │       ├── SlimeSkins/         # 3 slime skin assets
    │       └── Stickers/           # 10 sticker assets
    ├── Resources/
    │   ├── Balance/balance.json    # single source of tuning
    │   ├── Materials/              # runtime grayscale/outline materials
    │   └── *Visuals.asset          # room lock / click FX / food rarity refs
    ├── UI/                         # Fonts, sprites, videos, render textures
    └── Shader/                     # Background scroll / dissolve / UI shaders
```

### Script Breakdown

| Script | Responsibility |
|---|---|
| `SaveManager.cs` | Singleton JSON save: debounced writes (`0.75 s`, max `3 s`), `BeforeSave`/`SaveDataChanged` events, flush on pause/quit, daily reset check |
| `SaveData.cs` | Serialized schema for goo, care stats, rooms, furniture, skins, stickers, food buffs, ad rewards; `Normalize()` sanitizes and migrates old saves |
| `DailyResetSchedule.cs` | Local-day key that turns at **07:00**; shared by the ad ladder and the sticker album reset |
| `SlimeManager.cs` | Goo wallet, click calculation, care-stat decay, mood, Euphoria, Fun bonus, global multipliers |
| `FurnitureManager.cs` | Per-room levels, room unlocks, furniture upgrades, effect aggregation, online/offline production |
| `FoodBonusManager.cs` | Food purchases, timed buffs, instant rewards, discounts, AFK/crit/event bonuses |
| `FoodItemData.cs` | `ScriptableObject` food catalog with per-rarity tiers and effect descriptions |
| `StickerManager.cs` | Loads the sticker catalog and sums effect values by type |
| `StickerCollection.cs` | Ownership and per-sticker rarity in the save; duplicate upgrade rules |
| `StickerData.cs` | Sticker `ScriptableObject` (rarity, effect kind and per-tier values) |
| `GameBalanceConfig.cs` | Serializable schema for the complete balance JSON (global, rooms, furniture, foods, stickers, packs, skins) |
| `GameBalanceRuntime.cs` | Loads `Resources/Balance/balance.json`, applies overrides, rebuilds lookups and notifies every system |
| `WebBalanceBridge.cs` | WebGL bridge: receives live balance JSON, sends telemetry/heartbeat to the GD page, keeps the game running in background |
| `BalanceJsonImporterMenu.cs` | Editor menu to import/export/remove the Android balance JSON |
| `WebGLBuildMenu.cs` | Editor menu to configure and build the WebGL version for GitHub Pages / GD site |
| `ParachutePresentController.cs` | Falling present: sway, tilt, 5 taps, success/miss destruction animation |
| `PresentClickBonusController.cs` | Temporary click multiplier, Euphoria visuals and HUD timer for the present reward |
| `LoadingScreenController.cs` | Startup loading screen: progress bar, fade, input block and audio gate |
| `HygieneCockroachManager.cs` | Cockroach spawning tied to hygiene, tap damage, squash rewards |
| `HorizontalNavegationController.cs` | Room carousel: swipes, room panels, arrow visibility, viewport clipping |
| `VerticalNavegationController.cs` | HUD panel stack (Album/Shop/Food/skins/room levels) and transitions |
| `RoomController.cs` | Per-room level bar, `Number LVL Text`, locked-room grayscale and lock overlay |
| `RoomLevelPanelController.cs` | Room upgrade cards, prices, unlock requirements and confirmed purchase |
| `MainHUDUGUIController.cs` | Main HUD: click relay, goo counter, care gauges, current-room level, bubbles, Euphoria visuals, audio icons |
| `PopupController.cs` | Popup hub: furniture, furniture-skin, sticker and confirm popups, plus the offline-gain toast |
| `PopupMovelController.cs` | Furniture popup: level, price, effect, upgrade with confirmation |
| `PopupSkinMovelController.cs` | Furniture skin shop popup (owned/buy/equip) |
| `PopupStickerController.cs` | Sticker detail popup |
| `FurnitureShopUI.cs` | Runtime furniture shop cards, compact/percent number formatting |
| `FoodShopUGUIController.cs` | Food shop panel/cards, purchase and hunger rules |
| `PackShopUGUIController.cs` | Sticker pack UI: prices, gacha odds, pack animation, reveal, duplicate rewards |
| `StickerAlbumUGUIController.cs` | Sticker album grid and unseen badges |
| `SkinShopUGUIController.cs` | Furniture skin shop (cards, buy, equip) |
| `SlimeSkinShopUGUIController.cs` | Slime skin shop and equipped-model switching |
| `RoomLockVisualsAsset.cs` / `UIGrayscaleMaterial.cs` | Locked room/furniture grayscale and lock-label assets |
| `SlimeClickFeedbackFX.cs` | Slash, slime-colored particles and floating goo text on every click |
| `PurchaseFeedbackFX.cs` | Green flash + goo particles on successful purchases |
| `GameAudioManager.cs` | Central audio: SFX/music volumes, independent mutes, fallback synthesis, pack/Euphoria sequences |
| `AdsManager.cs` | LevelPlay init, banner/interstitial/rewarded ads, test-suite flag |
| `RewardedAdBridge.cs` / `LevelPlayRewardedProvider.cs` | Rewarded-ad abstraction and LevelPlay adapter |
| `AdRewardGoldenPackFlow.cs` | Daily rewarded-ad ladder (resets at 07:00), room capture/restore and pack reveal |
| `UITransitionController.cs` / `UIFeelGeral.cs` | Panel transitions and UI juice |
| `CanvasVideoBackground.cs` / `ScrollingBackgroundController.cs` | Animated/video backgrounds per room |

> The three `Assets/Scripts` prototype scripts (`ClickerManager`, `ObjectStats`, `LevelUpManager`) belong to the early 3D raycast prototype and are not used by `MainScene`. `ParachuteEventManager` is an older UI Toolkit parachute prototype, also unused by the current scene.

---

## Systems in Detail

### Save & Persistence (`SaveManager.cs`, `SaveData.cs`)

A single `SaveData` object serialized to `save.json`, with all gameplay systems sharing the same source of truth:

- `RequestSave()` debounces disk writes (`saveDebounceSeconds = 0.75`, forced after `maxSaveWaitSeconds = 3`).
- `BeforeSave` lets `SlimeManager` settle pending care decay before the file is written; `SaveDataChanged` refreshes the UI.
- `OnApplicationPause(true)` and `OnApplicationQuit` force a flush, so an OS kill cannot lose the last actions.
- `Normalize()` runs on every load: clamps levels/costs, removes null or duplicated IDs, fills lists missing from old saves, and migrates the legacy `comodoLevel` into `quartoLevel`.
- Time-sensitive systems store **UTC strings** (`lastSaveUtc`, `lastCareDecayUtc`, `lastAfkUtc`, `euphoriaEndUtc`) so timezone changes cannot distort decay or offline production.
- The **daily cycle turns at 07:00 local time** (`DailyResetSchedule.ResetHour`): the ad-reward ladder resets, and the sticker album is cleared. The check runs on load, every 5 s while the game is open, and on pause/resume.

### Balance & Live Tuning (`Balance/*`, `balance.json`)

`Assets/_Project/Resources/Balance/balance.json` is the single tuning source at runtime:

- **Global:** base goo per click, crit multiplier, care-decay rates, Euphoria threshold/duration, present interval/multiplier/duration.
- **Rooms:** max level, unlock requirement, furniture-cap gain, cost curve or manual level table, click-base per level.
- **Furniture:** unlock level, level cap, cost curve or manual table, effect curve or manual table.
- **Foods:** per-rarity prices, hunger restore, effect kind/value/duration.
- **Stickers:** per-rarity effect values.
- **Packs:** prices, rarity odds, Legendary-duplicate reward.
- **Skins:** furniture and slime skin prices.

If the JSON is absent, every system falls back to the Inspector values. The Editor tools under **Tools → Clickergochi** import/export/remove the JSON, and the WebGL bridge can push a new JSON live to the GD balance site without a rebuild. The shipped global tuning is:

| Parameter | Shipped value |
|---|---|
| Base goo per click | `1` |
| Crit multiplier | `5×` |
| Hunger / Fun / Hygiene decay | `0.1` per hour each |
| Euphoria trigger / duration | `95%` / `4 h` |
| Present enabled / interval | `true` / `60 s` |
| Present click buff | `×15` for `7 s` |
| Hunger eat margin | `4%` (eat below `96%`) |

### Rooms & Furniture Progression (`FurnitureManager.cs`)

Each of the three rooms levels up independently (max **100**):

| Room | Unlock | Upgrade cost to level *n* |
|---|---|---|
| **Bedroom** | Starts at Lv.1 | `500 × 5^(n−2)` (Lv.2 = 500, Lv.3 = 2.5K, Lv.4 = 12.5K) |
| **Kitchen** | Bedroom **Lv.30** | `10,000 × 5^(n−2)` |
| **Bathroom** | Kitchen **Lv.30** | `100,000 × 5^(n−2)` |

> If `balance.json` is missing, the Inspector fallback is `1000 × 2^(n−2)`.

Upgrading a room:

- resets **only that room's** three furniture pieces back to level 0;
- raises their maximum furniture level by **+5** per room level (`(roomLevel − unlock + 1) × 5`, capped at 100).

Furniture unlocks at room level **2 / 5 / 10**:

| Role | Bedroom | Bathroom | Kitchen | Effect at level *n* |
|---|---|---|---|---|
| Producer | Bed | Toilet | Fridge | Bed `2.5^(n−1)` goo/s · Toilet `5 × 2^(n−1)` · Fridge `8 × 2^(n−1)` |
| Click bonus | Wardrobe | Bathtub | Microwave | `1.2^n − 1` · `1.4^n − 1` · `1.6^n − 1` extra per click |
| Crit | Dresser | Sink | Table | `+0.35%` crit chance per level each |

Upgrade costs (to reach level *n*):

- **Producers:** Bed `2 × 3^(n−1)`, Toilet `2,500 × 2^(n−1)`, Fridge `12,000 × 2^(n−1)`.
- **Click:** Wardrobe `40 × 2^(n−1)`, Bathtub `2,800 × 2^(n−1)`, Microwave `14,000 × 2^(n−1)`.
- **Crit:** Dresser `1,200 × 2^(n−1)`, Sink `3,000 × 2^(n−1)`, Table `16,000 × 2^(n−1)`.

All values come from `balance.json` and can be replaced by manual level tables. Effects **from all unlocked rooms** contribute: producers and crit chances sum; click bonuses compose multiplicatively per unlocked room. Furniture in a locked room contributes **0**, but its saved level is preserved and returns when the room unlocks.

### Click Economy (`SlimeManager.RegisterClick`)

```
roomBase  = Bedroom: level · Kitchen: 1.5 × level · Bathroom: 2 × level
base      = roomBase + (Walkman owned ? 10 : 0)
normal    = base × (1 + wardrobeBonus) × (1 + clickGooBonus) × globalMultiplier
critical  = base × (1 + wardrobeBonus) × critMultiplier × (1 + clickGooBonus) × globalMultiplier
global    = euphoriaMultiplier × funBonusMultiplier × presentBonusMultiplier
```

- `clickGooBonus` is the sum of the Click-Goo and Click-Base sticker effects (Retro Controller, Walkman).
- Crit chance = crit furniture (Dresser + Sink + Table) + Omelette buff + Dino sticker, clamped to **100%**.
- The crit multiplier is `5×` from the balance JSON.
- Clicking also refills **Fun**; reaching 100% starts the **Fun bonus** (×2 for 20 clicks / 30 s, extended by the Virtual Pet sticker).
- The present grants **×15** for **7 s**; Euphoria adds up to **×2** (up to **×4** with the rewarded-ad boost).

### Care Stats, Mood & Euphoria (`SlimeManager.cs`)

- **Hunger, Fun and Hygiene** live in `0..1` and decay by **wall-clock time** (`0.1` per hour each in the shipped balance), including while the app is closed.
- **Fruta Estranha** raises the hunger cap by **+50%** (up to 150%) for **4 hours**.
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

Ten foods, each with Caseira / Artesanal / Gourmet tiers (some only start at higher rarities). Prices and values come from `balance.json`:

| Food | Effect |
|---|---|
| Pizza de Abacaxi | `+15 / 35 / 80%` AFK goo for 15 min |
| Cookie | Instant goo equal to `50 / 150 / 300` clicks |
| Pudim de Frutas | Instant goo equal to `5 / 15 / 30` minutes of production |
| Sanduíche de Queijo | `5 / 10 / 20%` off the **next** furniture upgrade |
| Milk-shake de Morango | `3 / 7 / 15%` off the **next** room upgrade |
| Omelete de Cogumelos | `+2 / 5 / 10%` crit chance for 15 min |
| Panquecas com Mel | `+2 / +3` stickers on the **next** pack |
| Macarrão Cremoso | Shortens the present interval by `12 / 25%` for 15 min |
| Bolo de Chocolate | Instant goo equal to `20%` of the next room upgrade cost |
| Fruta Estranha | `+50%` hunger cap (up to 150%) for **4 h** |

- Eating requires Hunger below **96%** (or **146%** while Fruta Estranha is active) and costs goo.
- Timed buffs of *different* foods stack; timed buffs expire by wall clock too.
- **Discounts never stack** — the biggest one is kept and consumed on the next successful purchase.
- Food bonuses are applied **multiplicatively** over furniture/room values, not added to them.

### Sticker Packs & Album (`PackShopUGUIController.cs`, `StickerCollection.cs`)

- **Common Pack:** `2K` goo — 65% Common / 30% Epic / 5% Legendary.
- **Golden Pack:** `10K` goo — 30% Common / 40% Epic / 30% Legendary.
- Opening a pack **debits the goo** after confirmation.
- 10 stickers, each tied to a system effect (AFK, click, click-base, furniture discount, room discount, crit, fun duration, food duration, Euphoria AFK, present interval).
- Duplicates upgrade the sticker: **Common → Epic → Legendary**. A duplicate Legendary converts into goo equal to **300 clicks**.
- The actual rarity lives in the save (not in the asset), so upgrades persist for the current daily cycle.
- Sticker effects of the same type **sum together**, then apply as multiplicative factors on top of furniture/room/food bonuses.
- `Panquecas com Mel` adds extra stickers to the next pack.
- **Daily cycle:** at **07:00 local time** the album is cleared (owned stickers, rarities and unseen badges), and the ad-reward ladder resets. Re-open packs to rebuild the multipliers for the new day.
- The album tracks "new" badges per sticker and on the HUD album button; a confirmed reset button can clear it manually.

### Skins (`SkinShopUGUIController.cs`, `SlimeSkinShopUGUIController.cs`)

- **Slime skins:** 3 assets (default free, then `750` / `1,500` goo). The 3D models are stacked under `Slimes3D` and only the equipped one is active.
- **Furniture skins:** 18 assets for the bathroom/kitchen furniture (default free, then `300` / `1,500` / `6,000` goo). Index 0 is the original sprite and is always free.
- Owned skins are stored by stable ID in the save. Old saves open with the default skin — nothing is unlocked automatically.

### Rewarded Ads (`Ads/*`)

A daily reward ladder keys off the **07:00 local cycle**:

| Ad of the day | Reward |
|---|---|
| 1st | Euphoria multiplier ×2 (→ up to ×4) |
| 2nd | Golden Pack |
| 3rd and 4th | Common Pack |
| 5th+ | Goo equal to 300 clicks |

- Only a **watched-to-the-end** ad credits the reward; skip/fail gives nothing.
- The flow captures the current room, plays the ad, reveals the pack, and returns to the same room on exit.
- The counter is saved immediately after a watched ad, so closing the app cannot replay the same day's pack.
- Editor builds use a full-screen test overlay; device builds use LevelPlay.
- Make sure the app key / ad unit IDs in `AdsManager` match your LevelPlay dashboard before shipping (the iOS IDs are empty).

### Offline / AFK Production (`FurnitureManager.cs`)

- `lastAfkUtc` is the UTC baseline. On `Start` and on resume, the elapsed time is credited at the full production rate (producers + food/sticker/Euphoria multipliers).
- Cap: **8 hours** per return; efficiency: **100%** (both configurable).
- AFK production never crits.
- Going to background flushes pending production and saves the `(goo, timestamp)` pair, so an OS kill cannot double-credit or lose time.
- Returning from a meaningful gap shows a **fade-in toast** with the compact amount (`+1.23K goo offline!`), managed by `PopupController`.
- Expired food buffs are pruned *before* the offline rate is computed, so buffs that ended during the absence do not pay out.

### Navigation & Panels (`Navegation/*`)

- **Horizontal:** three room panels in a carousel. Swipes commit at 25% of the viewport (with a 1.35× boost when starting in the center third). All rooms are reachable, including locked ones: a locked room is previewed in **grayscale** with a lock badge and its unlock requirement, so the player can see what is next.
- The navigation arrows are visible whenever the carousel has more than one room configured; they also let the player visit locked rooms.
- **Vertical:** panel stack for Album, Shop and Food (plus shop sub-panels: slime skins, sticker packs, furniture skins, room levels), with transitions and the current room captured/restored on close.
- Viewport clipping keeps each room's large background from bleeding into the next screen on narrow devices.

### UI, Popups, Loading & Audio

- `PopupController` is the single hub for the scene's popups; **every purchase asks for confirmation** through `PopUpConfirm`.
- Several controllers (`FoodShopUGUIController`, `SkinShopUGUIController`, `StickerAlbumUGUIController`, `SlimeSkinShopUGUIController`, `RoomLevelPanelController`) are attached at runtime to existing scene panels, so the scene keeps only the layout.
- `LoadingScreenController` covers the game at startup, fills a progress bar for ~2 s, fades out, blocks input and gates gameplay audio until it finishes.
- `SlimeClickFeedbackFX` adds a slash, slime-colored particles and floating goo text (yellow on crits); `PurchaseFeedbackFX` flashes cards green and emits goo particles on successful purchases.
- `GameAudioManager` owns SFX/music volumes and independent mutes, synthesizes fallback clips when an asset is missing, and orchestrates the pack-opening, Euphoria and present-bonus music sequences.
- Numbers are abbreviated everywhere (`999`, `1.23K`, `45.6M`, `789B`, …) in the HUD, shop prices and toasts.

### Present Event (`ParachutePresentController.cs`, `PresentClickBonusController.cs`)

- A present falls from the top of the screen every **60 s** (balance JSON), swaying and tilting like wind.
- It takes **5 taps**; each tap plays squash/stretch, a white flash and star particles.
- Destroying it triggers a **×15 goo-per-click multiplier for 7 s**, using the same golden border/star visuals as Euphoria, with a timer in the HUD.
- Letting it reach the ground dissolves it with no reward.
- Macarrão Cremoso and the Trevo da Sorte sticker shorten the interval.
- The event only runs while the game is open. `ParachuteEventManager` is the older, unused prototype.

---

## Quick Configuration Points

| System | Where to tune |
|---|---|
| Global balance | `Resources/Balance/balance.json` → `global` |
| Rooms (levels, unlocks, costs, click base) | `balance.json` → `rooms` |
| Furniture (unlocks, caps, costs, effects) | `balance.json` → `furniture` |
| Food prices/effects | `balance.json` → `foods` (fallback: `Resources/Food` assets) |
| Sticker values | `balance.json` → `stickers` (fallback: `Resources/Stickers` assets) |
| Pack prices/odds | `balance.json` → `packs` |
| Skin prices | `balance.json` → `furnitureSkins` / `slimeSkins` |
| AFK cap / efficiency | `FurnitureManager.maxOfflineHours` (8) / `offlineEfficiency` (1) |
| Bed tick / passive save | `FurnitureManager.bedTickSeconds`, `passiveSaveIntervalSeconds` |
| Care decay rates | `balance.json` → `global` (fallback: `SlimeManager` Inspector) |
| Euphoria duration / trigger | `balance.json` → `global` (fallback: `SlimeManager`) |
| Fun bonus | `SlimeManager.funBonusClickCount` (20), `funBonusClickMultiplier` (2), `funBonusDurationSeconds` (30) |
| Present interval / buff | `balance.json` → `global.present*` (fallback: present controllers) |
| Daily reset hour | `DailyResetSchedule.ResetHour` (7) |
| Save debounce | `SaveManager.saveDebounceSeconds` (0.75) / `maxSaveWaitSeconds` (3) |
| Loading screen timing | `LoadingScreenController.fillDuration` / `holdAtFull` / `fadeDuration` |
| Ad IDs | `AdsManager` app key / banner / interstitial / rewarded fields |
| Editor tools | **Tools → Clickergochi → Importar/Exportar/Build WebGL** |

---

## Development Notes

- **One scene, runtime wiring:** `MainScene` is the only build scene. Many UI controllers are attached to existing panels at runtime (`Install()` / `OpenRoomLvlPanel()`), which keeps scene YAML edits to a minimum.
- **Data-driven balance:** `balance.json` is the source of truth; Inspector values are fallbacks. The GD site can push new values into a running WebGL build through `WebBalanceBridge`, and the Editor can import/export the same JSON for Android builds.
- **Daily 07:00 cycle:** the ad-reward ladder and the sticker album reset together at 07:00 local time. This is a deliberate daily loop, not a permanent collection — keep it in mind when tuning sticker power.
- **Per-room progression with derived unlocks:** rooms own their levels; kitchen/bathroom unlocks are computed from those levels, so old saves migrate without flags or freebies.
- **Mobile-first lifecycle:** `OnApplicationPause` and `OnApplicationQuit` both flush production and save; the AFK clock is UTC so timezone changes and DST are harmless.
- **Multiplicative vs additive:** food and stickers multiply on top of furniture/room values; same-type sticker effects sum first. Discounts are exclusive (largest wins, consumed on use).
- **Safe old saves:** `SaveData.Normalize()` is the single gate for hand-edited/legacy JSON — it clamps, dedupes, migrates `comodoLevel` into `quartoLevel`, and fills the daily-reset fields.
- **Legacy scripts:** `ClickerManager`, `ObjectStats`, `LevelUpManager` and `ParachuteEventManager` are kept only as early prototypes and are not referenced by the current scene.
- **GD test tools:** `SlimeDebugPanel`, `StickerResetButton`, `SlimeSkinResetButton` and `SaveManager.ForceSimulateDailyReset7h()` are development helpers exposed in the scene/save; remove or hide them before a public build.
- **Prototype caveats:** furniture-skin art may still be placeholder, and LevelPlay IDs must be replaced before release.
- Code comments are written in Portuguese (pt-BR) as learning documentation.

## About

**Slime Clicker!!** is a mobile idle clicker developed by **Too Many Stickers!!** as a portfolio project. It covers the full loop of a modern clicker — click economy, pet-care decay, per-room progression, gacha stickers, cosmetic skins, rewarded ads and offline production — built entirely around one UGUI scene, with a data-driven balance pipeline shared between the Android build and a WebGL tuning site.

---
*Built with Unity 6 · URP · C# · LevelPlay*

# Android — ค้างหน้า SMAPI log overlay ("game mod loading") เพราะ title intro ค้างที่จอขาว

> หมายเหตุ 2026-12-21: วิธีแก้เดิม (retype `MainActivity.instance` + redirect field access
> + `MainActivityPatcher` Harmony prefix) ถูกแทนที่แล้วด้วย instruction substitution
> (`ldsfld MainActivity::instance` → `SMAPIActivity.Instance`), และ `MainActivityPatcher.cs`
> ถูกลบออกแล้ว — ดู `android-activity-instance.md` และ
> `../SMAPI-Android-Launcher/Launcher/docs/android-activity-bridge.md` (ด้านล่างเป็นบันทึกประวัติ)

อัปเดต: 2026-12-21 (**แก้แล้ว** — instruction substitution `ldsfld MainActivity::instance` → `SMAPIActivity.Instance`; รายละเอียดดู § Fix สุดท้าย)
Branch: `develop` (fork อยู่บน SMAPI 4.5.2)
ไฟล์ที่เกี่ยวข้อง (สถานะปัจจุบัน):
`../SMAPI-Android-Launcher/Launcher/Game/Rewriter/StardewGameRewriter.cs`,
`../SMAPI-Android-Launcher/Launcher/Game/SMAPIActivity.cs`,
`../SMAPI-Android-Launcher/Launcher/UI/GameCloner.cs`,
`src/SMAPI/Android/Platform/GameActivity.cs`,
`docs/android-activity-instance.md`,
`../SMAPI-Android-Launcher/Launcher/docs/android-activity-bridge.md`,
`../Android Source Code/StardewValley.Menus/TitleMenu.cs` (decompiled Android game),
`../Android Source Code/StardewValley/MainActivity.cs` (decompiled Android game),
`src/SMAPI/Android/UI/VersionOverlay.cs`,
`src/SMAPI/Android/Loading/ModLoadCoordinator.cs`,
`src/SMAPI/Android/Bootstrap/AndroidBootstrap.cs`

เอกสารนี้บันทึกการสืบ **อาการค้างที่หน้า "game mod loading"** (จริง ๆ คือ SMAPI log
overlay ไม่ถูกซ่อน) ที่เกิดแบบสุ่ม ตั้งแต่หลักฐานจนถึงสาเหตุที่พบ

---

## TL;DR

- หน้าจอดำที่มี log SMAPI เขียนอยู่ = `ModLoadCoordinator` log overlay ซึ่งจะถูกซ่อนเมื่อ
  `VersionOverlay` เห็นว่า TitleMenu พร้อมแล้ว (`Title menu ready: Load/New Game buttons are available.`)
- อาการค้าง: `TitleMenu` ถูกสร้างและวาดทุกเฟรม แต่ **`fadeFromWhiteTimer` ค้างที่ 2000 ตลอด**
  → intro ไม่จบ → `titleInPosition`/`buttonsToShow` ไม่เปลี่ยน → `Title menu ready` ไม่ถูก log
  → overlay ไม่ถูกซ่อน → ดูเหมือน "โหลด mod ค้าง" (ทั้งที่โหลด 0 mods และ game loop ยังรันปกติ)
- สาเหตุ: launcher rewriter เปลี่ยน type ของ static field `MainActivity.instance`
  เป็น `SMAPIActivity` (คลาสพี่น้อง ไม่ได้สืบทอด `MainActivity`) แต่ IL ของเกมยังอ่าน
  instance field `MainActivity.IsDoingStorageMigration` จาก object นั้น → อ่าน memory เลยขอบ object → ได้ค่า bool แบบสุ่ม
- ถ้าค่าที่อ่านได้เป็น `true` → `TitleMenu.update` ข้าม `fadeFromWhiteTimer -= elapsed` ตลอด
  (deterministic หลัง flag อ่านได้ true) → ค้างถาวรจนปิดเกม
- **แก้แล้ว (2026-12-21, สุดท้าย)**: เปลี่ยนจากวิธี field redirect เป็น **instruction substitution** —
  ไม่ retype `MainActivity.instance` (field คงชนิด `MainActivity` และเป็น `null`), rewrite ทุก
  `ldsfld MainActivity::instance` → `call SMAPIActivity::get_Instance()` และ retarget member refs/
  local ไป `SMAPIActivity` (contract ครบ) + validation fail-closed + atomic write; `MainActivityPatcher`
  ถูกลบ; SMAPI `GameActivity.Current` fallback ไป `SMAPIActivity.Instance` — ดู § Fix สุดท้าย
- (ประวัติ) วิธี interim ก่อนหน้านี้: เพิ่ม `public bool IsDoingStorageMigration` ใน `SMAPIActivity`
  แล้ว rewrite เฉพาะ `MainActivity::IsDoingStorageMigration` (6 จุด) — ยืนยัน 6/6 launch ที่
  `SkipIntro: false` ผ่าน `Title menu ready` แต่ยังเหลือ member อื่นที่ type ไม่ตรง จึงถูกแทนที่

---

## อาการ

- เปิดเกม (launcher Dev → Play Game) แล้วค้างที่จอ overlay ของ SMAPI (หน้าดำ + log
  ไล่ไปจนถึง `Mods loaded and ready!`, `setGameMode( 'titleScreenGameMode (0)' )`)
- `SMAPI-latest.txt` หยุดที่หลัง `setGameMode('titleScreenGameMode (0)')` — ไม่มี
  `Title menu ready` ต่อ, ไม่มี exception ใด ๆ
- เมื่อก่อนหน้านี้ `.smapi/settings.json` ตั้ง `"SkipIntro": false` และ mods ถูก disable
  ทั้งหมด (`Loaded 0 mods`) — แต่ disabling mods ไม่ใช่สาเหตุ
- mobile-mcp screenshot ยืนยันว่าหน้าจอเป็น log overlay (ไม่ใช่จอดำของเกม)
- เกมยังทำงานอยู่เบื้องหลัง: `pidof` มี, thread เกม (`.NET Long Runni`) ใช้ CPU ~30%
  และวาดเฟรมต่อเนื่อง, `ResumedActivity` เป็น `SMAPIActivity`
- เกิดแบบ **สุ่ม**: รอบเดียวกันเปิดซ้ำได้ทั้งHealthy (intro ~21–22 วิแล้ว `Title menu ready`)
  และค้างถาวร — ในการทดสอบ 2026-12-21 เจอค้าง 2 รอบจาก ~5 รอบ
- ถ้าไม่ค้าง: `Title menu ready` จะขึ้นที่ ~21–22 วิหลัง `setGameMode` (intro ปกติเมื่อ
  `SkipIntro=false`: logoFade 5 วิ + fade ขาว 2 วิ + emergency check + pause 3.5 วิ +
  viewport rise + logoSwipe 1 วิ + ปุ่ม 2 ปุ่ม ~0.7 วิ)

---

## หลักฐาน (2026-12-21, POCO F3 Android 13 arm64, device `2cd8cc45`)

### 1) probe ชั่วคราวใน `VersionOverlay.OnRenderedStep` (log สถานะ TitleMenu ทุก 2 วิ)

รอบที่ค้าง (จำลองได้ที่ 01:54, และอาการเดิมตอน 01:39 ก่อนมี probe):

```
[01:54:19 TRACE SMAPI] [PROBE] step=OverlayTemporarySprites calls=473 gameMode=0 paused=False
  isActive=True activeNoOverlay=True pauseOutOfFocus=True menu=TitleMenu
  titleInPos=False buttonsToShow=0/2 transitioningButtons=False transitioningChar=False
  logoFade=3064 fadeWhite=2000 birds=2 subMenu=null
[01:54:21 ...] logoFade=1144 fadeWhite=2000
[01:54:23 ...] logoFade=-8  fadeWhite=2000
[01:54:25 ...] logoFade=-8  fadeWhite=2000
[01:54:27 ...] logoFade=-8  fadeWhite=2000   ...ค้างแบบนี้ตลอดไป ไม่มี "Title menu ready"
```

รอบที่Healthy (01:49, 01:51:00, 01:51:37):

```
[01:49:41 ...] fadeWhite=0  titleInPos=False
... (pause + viewport rise + swipe) ...
[01:49:54 INFO  SMAPI] Title menu ready: Load/New Game buttons are available.
[01:49:55 TRACE SMAPI] [PROBE] ... titleInPos=True buttonsToShow=2/2 logoFade=-8 fadeWhite=0
```

ข้อสังเกต: ฟิลด์อื่น ๆ ปกติ (`paused=False`, `isActive=True`, `activeNoOverlay=True`,
`subMenu=null`, draw calls เพิ่มต่อเนื่อง) — ค้างเฉพาะ `fadeWhite` เท่านั้น

### 2) โค้ดเกม Android (`TitleMenu.cs` จาก `../Android Source Code`)

Constructor (บรรทัด ~261): `fadeFromWhiteTimer = 2000; logoFadeTimer = 5000;`

`TitleMenu.update` (บรรทัด ~1482):

```csharp
else if (fadeFromWhiteTimer > 0)
{
    if (!MainActivity.instance.IsDoingStorageMigration)
    {
        fadeFromWhiteTimer -= time.ElapsedGameTime.Milliseconds;
    }
    if (fadeFromWhiteTimer <= 0)
    {
        pauseBeforeViewportRiseTimer = 3500;
    }
}
```

Constructor (บรรทัด ~393) มีอีกจุด:

```csharp
if (!startupPreferences.androidDoneStrorageMigration)
{
    MainActivity.instance.CheckStorageMigration();
}
if (!MainActivity.instance.IsDoingStorageMigration)
{
    startupPreferences.savePreferences(async: false);
}
```

→ `fadeWhite` ไม่ลด = เงื่อนไข `!MainActivity.instance.IsDoingStorageMigration` ประเมินเป็น
false นั่นคือ field `IsDoingStorageMigration` อ่านได้ `true` (ทั้งที่การ bypass migration ทำงานอยู่)

### 3) logcat แสดงว่า object ที่ใส่ใน `MainActivity.instance` เป็น `SMAPIActivity`

```
01:49:29 I DOTNET : try get instance field
01:49:29 I DOTNET : try set field
01:49:29 I DOTNET : done setup MainActivity.instance with: crc6472bb9b2f12ced040.SMAPIActivity@7f8ab64
01:49:32 I DOTNET : bypass CheckStorageMigration
```

`bypass CheckStorageMigration` มาจาก Harmony prefix `MainActivityPatcher.PrefixCheckStorageMigration`
(patched บน `MainActivity.CheckStorageMigration`) — patch ทำงาน จึงไม่ได้ไปตั้ง
`IsDoingStorageMigration = true` ตรง ๆ

### 4) launcher rewriter (`StardewGameRewriter.cs:33-39`)

```csharp
var mainActivityTypeDef = stardewModule.Types.First(t => t.Name == "MainActivity");
var instance_FieldDef = mainActivityTypeDef.Fields.First(f => f.Name == "instance");
//change FieldType MainActivity to SMAPIActivity;
instance_FieldDef.FieldType = stardewModule.ImportReference(typeof(SMAPIActivity));
TaskTool.NewLine("Redirected MainActivity to SMAPIActivity");
```

- `SMAPIActivity : AndroidGameActivity` (`Launcher/Game/SMAPIActivity.cs:32`)
- `MainActivity : AndroidGameActivity` (`../Android Source Code/StardewValley/MainActivity.cs:25`)
  → เป็นคลาสพี่น้องกัน ไม่ใช่ subclass/override
- `MainActivity.instance` ถูก set เป็น `SMAPIActivity` (`SMAPIActivity.IntegrateStardewMainActivity()`)
- แต่ IL ของเกมที่อ่าน `MainActivity.instance.IsDoingStorageMigration` ยังเป็น `ldfld`
  ของ field ที่ประกาศบน `MainActivity` (instance field `public bool IsDoingStorageMigration;`
  `MainActivity.cs:39`) บน object ที่เป็น `SMAPIActivity` → Mono อ่าน memory ที่ offset ของ
  `MainActivity`'s field ใน layout ของ `SMAPIActivity` (เลยขอบ field ของ object) →
  ได้ byte ขยะแบบสุ่ม → **บางรอบได้ `false` (ทำงาน), บางรอบได้ `true` (ค้าง)**
- method calls อื่น ๆ (`CheckStorageMigration`, `HasPermissions`, ฯลฯ) ยังทำงานได้เพราะเป็น
  method/property และถูก patch/ใช้ base `Activity` — ต่างจาก field read

---

## Fix สุดท้าย (2026-12-21 — ปัจจุบัน)

-**launcher rewriter (`StardewGameRewriter`)** — instruction substitution แทนการ retype field:
  - ไม่แตะ `MainActivity` + nested (dead code valid เดิม); `MainActivity.instance` ยัง typed
    `StardewValley.MainActivity` และเป็น `null` ตลอด
  - ทุก type นอก `MainActivity` (+ nested): `ldsfld MainActivity::instance` (13 จุด) →
    `call SMAPIActivity::get_Instance()`; retarget member refs (10 จุด: field
    `IsDoingStorageMigration` + `HasPermissions` getter, `PromptForPermissionsIfNecessary(Action)`,
    `LogPermissions`, `ShowDiskFullDialogue`, `GetBuild`, `CheckStorageMigration`) และ local
    (`MobileDisplay.SetupDisplaySettings`) → `SMAPIActivity`
  - validation fail-closed: ถ้าเหลือ/เจอ ref `MainActivity` แปลก ๆ นอก type → throw (ไม่เซฟไฟล์พัง);
    `GameCloner` เขียน `.new` → readback `Validate()` → atomic `File.Move`; error ไม่ mark clone done
- **`SMAPIActivity`** — เพิ่ม contract ที่ขาด: `PromptForPermissionsIfNecessary(Action)` + `_callback`,
  `ShowDiskFullDialogue()`, `OnRequestPermissionsResult` override (`OpenAppSettingsOnPhone`),
  คง `IsDoingStorageMigration`, `HasPermissions`, `LogPermissions`, `GetBuild`,
  `CheckStorageMigration`; เลิก set `MainActivity.instance`
- **`MainActivityPatcher`** — ลบออกทั้งไฟล์ (game IL เรียก `SMAPIActivity.CheckStorageMigration` ตรงแล้ว)
- **SMAPI (`GameActivity.Current`)** — `MainActivity.instance` (reflection) เป็น null → fallback
  ไป `Launcher.SMAPIActivity.Instance` ผ่าน reflection (`Launcher.SMAPIActivity, SMAPIGameLoader`)
  + AppDomain scan; จุดที่ใช้: `Program.cs`, `SCore.cs` (SetContentView ตอนเริ่มเกม),
  `GameUpdateDispatcher.cs` (diagnostic), `LogManager.cs` (Exit Game)
- **verify บนเครื่อง (POCO F3 `2cd8cc45`)**: log rewrite `instance=13, members=10, locals=1` +
  `Patched assembly verified`; pull DLL มาเช็ก Cecil: field ยังเป็น `MainActivity`, `get_Instance`
  13 จุด, member `SMAPIActivity` 10 จุด, remaining `MainActivity` ref = 0; launch clone ใหม่ +
  cache path ถึง `Title menu ready`; Home/`OnPause` ผ่าน; fallback `GameActivity.Current`
  ถูกใช้จริงตอนเริ่มเกม (`SCore.cs:334` SetContentView)
- รายละเอียด/checklist: `../SMAPI-Android-Launcher/Launcher/docs/android-activity-bridge.md`
  และ `docs/android-activity-instance.md`

---

## Fix รอบแรก (2026-12-21, ถูกแทนที่แล้ว)

เลือกทางแก้ที่ 1 (launcher rewriter):

- `../SMAPI-Android-Launcher/Launcher/Game/SMAPIActivity.cs` — เพิ่ม public field
  `IsDoingStorageMigration` (mirror ของ `MainActivity`)
- `../SMAPI-Android-Launcher/Launcher/Game/Rewriter/StardewGameRewriter.cs` — หลัง retype
  `MainActivity.instance` เป็น `SMAPIActivity` แล้ว ไล่ทุก type/method/instruction ใน module:
  ถ้า operand เป็น `FieldReference` ของ `StardewValley.MainActivity` ชื่อ
  `IsDoingStorageMigration` → เปลี่ยนเป็น `FieldReference` ชื่อเดียวกันที่ประกาศบน
  `SMAPIActivity` (import reference `typeof(SMAPIActivity)`)
- log ที่เห็นตอน rewrite: `Redirected IsDoingStorageMigration accesses to SMAPIActivity: 6`
- ต้อง rebuild + install launcher APK (`tools.cmd build dev` → `tools.cmd install dev`);
  launcher build code ใหม่ทำให้ `GameCloner` extract + rewrite `StardewValley.dll` ใหม่เอง
- verify: 6/6 launch (1 initial + 5 loop) ที่ `SkipIntro: false` ได้ `Title menu ready`
  ทุกครั้ง (~22 วิหลัง `setGameMode`), `SMAPI-latest.txt` 0 errors, screenshot เห็น
  New/Load buttons
- `Dev` build ที่ติดตั้งคือ `Launcher/bin/Dev/net9.0-android/abc.smapi.gameloader-Signed.apk`

## ทางแก้ที่เป็นไปได้ (บันทึกไว้ — ตัวเลือกที่ยังไม่ได้ใช้)

1. **แก้ที่ launcher rewriter (แนะนำ)** — `StardewGameRewriter` เป็นคนทำให้ layout ผิด
   - rewrite ทุก instruction `ldfld MainActivity::IsDoingStorageMigration` →
     ให้อ่าน field ของ `SMAPIActivity` แทน (เช่น เพิ่ม `public bool IsDoingStorageMigration;`
     ใน `SMAPIActivity` แล้ว rewrite `FieldReference` เป็น `SMAPIActivity::IsDoingStorageMigration`
     — ต้อง rewrite ทั้ง `ldfld` และ `stfld`/operator refs ถ้ามี)
   - หรือ rewrite เป็นการเรียก helper/const (ค่านี้ใช้เพื่อกันไม่ให้ทำ migration/save ระหว่าง
     storage migration — launcher bypass migration อยู่แล้ว จึง fix ที่ `false` ได้)
   - ตรวจ instruction อื่นที่อ้าง member ของ `MainActivity` ผ่าน `MainActivity.instance` ด้วย
     (inventory: `MainActivity.instance.*` = `CheckStorageMigration`, `LogPermissions`,
     `PromptForPermissionsIfNecessary`, `ShowDiskFullDialogue`, `PromptForPermissions...`,
     `GetBuild`, `HasPermissions`, `IsDoingStorageMigration`, `StartActivity`)
     — เน้น field/private state ของ `MainActivity` (เช่น `_callback`, `_game1`) ที่ method
     เหล่านั้นอาจใช้; `IsDoingStorageMigration` คือตัวที่ยืนยันแล้วว่าเป็นสาเหตุ
   - ต้อง rebuild launcher APK (`tools.cmd build dev` / `install dev` ใน
     `../SMAPI-Android-Launcher/Launcher`) — ไม่ใช่แค่ push SMAPI DLL
2. **แก้ที่ฝั่ง SMAPI (ทางเลือก)** — Harmony patch `TitleMenu.update`/constructor หรือ
   patch `TitleMenu.update` แทนการอ่าน field นั้น (เช่น prefix แทน `fadeFromWhiteTimer`
   decrement) — แต่จุดที่ถูกต้องกว่าคือที่ launcher เพราะต้นเหตุคือ field type mismatch
   - **ห้าม** เขียน `MainActivity.instance.IsDoingStorageMigration` ตรง ๆ จาก SMAPI:
     ตอน probe ลองแล้ว Mono crash `SIGSEGV` (fault addr `0x0`, `.NET Long Runni`) ทันที
     ที่ JIT/execute

---

## Workaround ชั่วคราว (ระหว่างยังไม่แก้)

- ตั้ง `"SkipIntro": true` ใน `.smapi/settings.json` (หรือผ่าน launcher toggle)
  → `VersionOverlay` เรียก `titleMenu.skipToTitleButtons()` ซึ่งตั้ง `fadeFromWhiteTimer = 0`
  เอง → ไม่เข้า branch ที่พัง (ยืนยันกลไกจาก code: `skipToTitleButtons()` set
  `fadeFromWhiteTimer = 0`, `titleInPosition = false`, `logoSwipeTimer = 1f`)
- ถ้าเจอค้างอยู่: force-stop ผ่าน launcher / `push-smapi.ps1 -StopApp -PlayGame` แล้วเปิดใหม่
  (รอบถัดไปอาจไม่ค้างเพราะเป็นการสุ่ม)

---

## วิธีตรวจ / reproduce

- ดูหน้าจอ: `mobile-mcp` `mobile_take_screenshot` (device `2cd8cc45`)
- เปิดเกมซ้ำแล้วเช็ก log:
  ```powershell
  .\scripts\push-smapi.ps1 -StopApp -PlayGame
  # รอ ~35 วิ (intro ปกติ ~22 วิ)
  adb shell 'f=/storage/emulated/0/Android/data/abc.smapi.gameloader/files/ErrorLogs/SMAPI-latest.txt; grep -E "setGameMode|Title menu ready" "$f" | tail -2'
  ```
  ถ้ามี `setGameMode` แต่ไม่มี `Title menu ready` → ค้าง (เปิดซ้ำไปเรื่อย ๆ จนเจอ; รอบที่ทดสอบเจอ ~2/5)
- probe ชั่วคราวที่ใช้: เพิ่มใน `VersionOverlay.OnRenderedStep` (draw path จะรันแม้ update ค้าง)
  log `titleInPosition`, `buttonsToShow`, `logoFadeTimer`, `fadeFromWhiteTimer`,
  `TitleMenu.subMenu`, `Game1.paused`, `Game1.game1.IsActive`, `IsActiveNoOverlay`,
  ทุก ~2 วิ ผ่าน `SCore.Instance.SMAPIMonitor.Log(..., LogLevel.Trace)` — **revert ออกแล้ว**
  หลังวินิจฉัย (`git status` clean)
- ดู logcat ประกอบ: `adb logcat -d --pid=<pid> | grep SMAPI-Tag`

---

## Known pitfalls / หมายเหตุ

- **log overlay บัง intro (แก้แล้ว 2026-12-21)**: เดิม `VersionOverlay` hide overlay เฉพาะตอน
  `Title menu ready` (หลัง intro จบ) → กับ `SkipIntro: false` ผู้ใช้เห็นหน้าโหลดค้าง ~22 วิ
  แล้วโผล่ title menu ทันที ไม่เห็น intro (logoFade → fadeFromWhite → viewport/birds → logo swipe)
  - แก้: `VersionOverlay.TrackTitleIntro()` hide overlay เมื่อ TitleMenu render ต่อเนื่อง
    ~750ms (`TitleIntroSmoothMs`) — ถ้า game thread stall เกิน 250ms (`TitleRenderStallMs`,
    เช่น Content Patcher parse content packs) จะ reset timer แล้วรอ render ต่อเนื่องอีกครั้ง
    ก่อนเปิด intro เพื่อไม่ให้เห็นเฟรมขาวค้างแทน overlay (ยืนยัน: overlay hide ~1 วิหลัง
    `setGameMode` ด้วย log `Title intro started: hiding the mod loading overlay.`, intro และ
    viewport/nกแสดงตามปกติ, `Title menu ready` ~22 วิ, 0 error; `SkipIntro: true` ยังใช้ ready branch เดิม)
- **หน้าดำ + log ค้าง ≠ mod ค้าง**: overlay ถูก hide ผ่าน ref-count
  (`ModLoadCoordinator.Show/HideLogOverlay`, commit `a2cfdcd0`) และ hide จาก
  `VersionOverlay` — ถ้า TitleMenu ไม่ถึงสถานะนั้น overlay จะอยู่ตลอดแม้โหลด 0 mods
  และเกมยังวาดอยู่
- **`EMERGENCY_SAVE` trap — แก้แล้ว (2026-12-21)**: เคยมีไฟล์ `files/Saves/EMERGENCY_SAVE`
  (53 bytes, 2026-12-20) และ `TitleMenu.releaseLeftClick` (tap ระหว่างจอขาว
  `logoFadeTimer <= 100 && fadeFromWhiteTimer > 0`) เรียก
  `SaveGame.checkForAndLoadEmergencySave()` (คนละ method กับ `TitleMenu.checkForAndLoadEmergencySave`
  ที่ SMAPI patch) → เปิด `ConfirmationDialog` แล้ว `Game1.exitActiveMenu()` เซ็ต
  `activeClickableMenu = null` → TitleMenu หายถาวร; ตอนนี้เพิ่ม prefix
  `AndroidBootstrap.SkipSaveGameEmergencySavePrompt` patch `SaveGame.checkForAndLoadEmergencySave`
  คืน `false` แล้ว (คู่กับตัว `TitleMenu`) — ทดสอบบนเครื่องจริง: tap กลาง intro ตอน
  `fadeFromWhiteTimer > 0` → `skipToTitleButtons()` → `Title menu ready` ใน ~10 วิ
  (แทน ~22 วิ), หน้า title + NEW/LOAD ปกติ, 0 error (ไฟล์ `EMERGENCY_SAVE` ยังอยู่แต่ถูก ignore)
- **`TitleMenu.SkipSplashScreens`/`PromptedEmergencySave`** เป็น static — TitleMenu
  constructor รอบแรกจะเล่น intro (SkipSplashScreens=false→true); รอบสร้างซ้ำจะ
  `skipToTitleButtons()` ทันที (สาเหตุที่เข้า TitleMenu ครั้งที่สองเร็ว)
- **ห้ามเข้าถึง field `IsDoingStorageMigration` จาก SMAPI โดยตรง** (crash Confirmed:
  SIGSEGV in Mono); ถ้าต้องเช็กค่าจริงให้ใช้ reflection อย่างระวัง หรือดีกว่าคือไม่แตะ
- ตอนเจอค้างครั้งแรก (01:39) ยังไม่มี probe และ build เดิมเป็น buildcode `1797791917`
  (Unix timestamp แบบเดิม ก่อนเปลี่ยนมาใช้ git commit label; ก่อน commit `3aa8a3d7`); หลัง rebuild ปัจจุบัน (`3aa8a3d7` + probe → revert) อาการ
  เดิม reproduce ได้ที่ 01:54 ด้วย probe → ยืนยันว่าไม่เกี่ยวกับ VirtualKeyboard fix
  (`VirtualKeyboard` ถูก disable อยู่)

---

## References

- `../SMAPI-Android-Launcher/Launcher/Game/Rewriter/StardewGameRewriter.cs` — rewriter
  instruction substitution (`ldsfld MainActivity::instance` → `SMAPIActivity::get_Instance()`,
  member/local → `SMAPIActivity`, validation fail-closed)
- `../SMAPI-Android-Launcher/Launcher/Game/SMAPIActivity.cs` — host activity +
  activity contract members (`IsDoingStorageMigration`, `HasPermissions`, etc.)
- `../SMAPI-Android-Launcher/Launcher/UI/GameCloner.cs` — transactional `.new` +
  readback verify + atomic move
- `src/SMAPI/Android/Platform/GameActivity.cs` — `Current` fallback ไป `SMAPIActivity.Instance`
- `docs/android-activity-instance.md` — บันทึกฝั่ง SMAPI/launcher ปัจจุบัน
- (`../SMAPI-Android-Launcher/Launcher/Game/MainActivityPatcher.cs` — ลบออกแล้ว)
- `../Android Source Code/StardewValley.Menus/TitleMenu.cs:396,1486` — จุดอ่าน
  `IsDoingStorageMigration`; `TitleMenu.update` branch `fadeFromWhiteTimer`
- `../Android Source Code/StardewValley/MainActivity.cs:39,536-580` — field
  `IsDoingStorageMigration` + `CheckStorageMigration()`
- `src/SMAPI/Android/UI/VersionOverlay.cs` — ready log + `HideLogOverlay()`
- `src/SMAPI/Android/Loading/ModLoadCoordinator.cs` — ref-counted overlay
- `src/SMAPI/Android/Bootstrap/AndroidBootstrap.cs:96-106` — `SkipEmergencySavePrompt`
  (patch เฉพาะ `TitleMenu.checkForAndLoadEmergencySave`)
- `docs/android-render-thread.md` — thread model / `GameThreadAffinity` (บริบทที่ทำให้ต้องมี probe ใน draw path)
- `docs/android-settings.md` — `.smapi/settings.json` (`SkipIntro`, `DisabledMods`)

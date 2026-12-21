# Android activity instance (`Launcher.SMAPIActivity`)

คู่กับ `../SMAPI-Android-Launcher/Launcher/docs/android-activity-bridge.md`

## สถานะ

2026-12-21: **ทำแล้ว** — launcher เปลี่ยนเป็น rewrite `ldsfld StardewValley.MainActivity::instance`
→ `call Launcher.SMAPIActivity::get_Instance()` และไม่ set `MainActivity.instance` อีก
(ไม่ retype field; field คงชนิด `MainActivity` แต่เป็น `null` ตลอด)

- `GameActivity.Current` เพิ่ม `ResolveHostActivity()` fallback ไป `Launcher.SMAPIActivity.Instance`
  แล้ว (คืน `MainActivity.instance` ก่อนถ้ามี; ถ้า null ค่อย fallback)
- build: `dotnet build src/SMAPI/SMAPI.csproj -c Android -p:Platform=ARM64 -p:BuildType=Debug`
  (รันจาก repo root เพื่อให้ `global.json` ใช้ SDK 9.0.312) — 0 errors
- ทดสอบกับ launcher Dev บน POCO F3 (`2cd8cc45`): ลง SMAPI DLL ใหม่ทับตัวเดิมบนเครื่อง,
  launch เข้า title menu ได้ทั้ง clone ใหม่และ cache path; **fallback `GameActivity.Current`
  ถูกใช้จริงตอนเริ่มเกม** (`SCore.cs:334` เรียก `activity.SetContentView(gameView)` ขณะ
  `MainActivity.instance == null`); ส่วน trigger `FinishGame` ตรง ๆ ผ่าน UI ยังไม่ได้ทดสอบ
- ทดสอบ version guard: SMAPI `4.5.2.1-Debug` ถูกบล็อกด้วย dialog
  `SMAPI 4.5.2.2 or newer is required (installed: 4.5.2.1-Debug)…`; push SMAPI `4.5.2.2`
  (Debug, `RawApiVersionForAndroid = 4.5.2.2`) แล้ว launch ผ่านถึง `Title menu ready`
- ต้องออกรุ่น SMAPI คู่กับ launcher — launcher บังคับขั้นต่ำ `SMAPI >= 4.5.2.2`
  (`SMAPIInstaller.MinimumRequiredVersion`; SMAPI bump `EarlyConstants.AndroidPatchNumber`
  `"1"` → `"2"` แล้ว) ทั้ง cached fast path และ task launch path; SMAPI เก่าจะถูกบล็อก
  ก่อนเปิด `SMAPIActivity` พร้อมบอกเวอร์ชันที่ติดตั้งอยู่ (ไม่ปล่อยให้เกมเริ่มไม่ขึ้นเงียบ ๆ)

## สิ่งที่ SMAPI ต้องทำ

`src/SMAPI/Android/Platform/GameActivity.cs` — `GameActivity.Current`:

1. อ่าน `MainActivity.instance` ผ่าน `AccessTools.Field(typeof(MainActivity), "instance")`
   เหมือนเดิม (เผื่อ launcher รุ่นเก่าที่ยัง set field นี้)
2. ถ้าได้ `null` → fallback ไป `Launcher.SMAPIActivity.Instance` ผ่าน reflection:
   - `Type.GetType("Launcher.SMAPIActivity, SMAPIGameLoader")` (assembly name จริงของ
     launcher คือ `SMAPIGameLoader` ไม่ใช่ `Launcher`; ดู `Launcher/Launcher.csproj`)
   - ถ้าไม่เจอ ให้สแกน `AppDomain.CurrentDomain.GetAssemblies()` หา
     `GetType("Launcher.SMAPIActivity")`
   - อ่าน static property `Instance` (`BindingFlags.Public | BindingFlags.Static`)
3. cache ไว้ใน `activity` เหมือนเดิม

ทุก consumer ของ `GameActivity.Current` ใช้ผ่าน property เดียวกันนี้:
`Program.cs` (Exit Game), `Framework/SCore.cs`, `Android/Threading/GameUpdateDispatcher.cs`,
`Framework/Logging/LogManager.cs`

## ข้อควรรู้

- launcher + SMAPI ต้องออกรุ่นคู่กัน; SMAPI เก่าที่ติดตั้งค้างอยู่จะเห็น
  `MainActivity.instance == null` → Exit Game/activity-dependent paths พัง (NRE)
- mod ที่ compile กับ game DLL แล้วอ้าง `MainActivity.instance` ตรง ๆ จะได้ `null`
  (fail loud) — ถ้าเจอจริงค่อยเพิ่ม ModFix ใน `src/SMAPI/Android/ModFixes/` ผ่าน
  `ModFixRegistry.RegisterAssemblyLoaded(...)` (Harmony patch หรือ IL rewrite เฉพาะ mod)
- ห้ามเปลี่ยน `GameActivity.cs` ให้ hard-reference type `SMAPIActivity` (คนละ assembly;
  ใช้ reflection เพื่อกัน dependency วน)

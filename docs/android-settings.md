# Android — SMAPI settings (`.smapi/settings.json`)

อัปเดต: 2026-12-22
Branch: `sync/4.5.2`
ไฟล์ที่เกี่ยวข้อง:
`src/SMAPI/Android/Configuration/AndroidSettings.cs`,
`src/SMAPI/Android/ModLoading/DisabledModFilter.cs`,
`src/SMAPI/Android/Commands/ModsCommand.cs`,
`src/SMAPI/Android/Loading/…` (ผู้ใช้ค่า `Adb`)

ไฟล์นี้เก็บค่าตั้งเฉพาะ Android ที่ไม่เกี่ยวกับ `smapi-internal/config.json` ของ upstream
เพื่อให้ merge รุ่นใหม่ได้ง่าย — เกมจะสร้างไฟล์นี้พร้อมค่า default ให้เองตอนเปิดครั้งแรก

---

## Path

```
/storage/emulated/0/Android/data/abc.smapi.gameloader/files/.smapi/settings.json
```

ค่าเริ่มต้น (single source of truth อยู่ที่ `src/SMAPI/Android/Configuration/AndroidSettingsDefaults.cs` —
ทั้ง `AndroidSettings` และ `PackSMAPIZip` ใช้ค่าจากคลาสนี้; packer serialize `.smapi/settings.json` ด้วย `System.Text.Json` จากค่าเหล่านี้):

```json
{
  "Adb": false,
  "SkipIntro": false,
  "NoMods": false,
  "JoystickTextureStyle": "vanilla",
  "JoypadOpacity": 40,
  "RewriteCache": {
    "Enabled": true,
    "MaxSizeBytes": 536870912
  },
  "DisabledMods": []
}
```

ไฟล์ถูกสร้าง/ติดตั้ง 2 ทาง: pack zip แนบ `.smapi/settings.json` ไว้ด้วยและ launcher
(`SMAPIInstaller.InstallSMAPIFromZipFile`) จัดการที่ `files/.smapi/settings.json`:
- ถ้ายังไม่มีไฟล์ → แตก template จาก zip ลงไป
- ถ้ามีไฟล์อยู่แล้ว → merge แบบ root-level: key ที่ชื่อและ JSON type ตรงกันเก็บค่าเดิม
  (`DisabledMods`, `RewriteCache` ทั้ง object), key ใหม่ได้ default จาก zip, key เก่าที่
  template ไม่มีถูกตัดออก, type ไม่ตรงใช้ default ใหม่ — เก็บไฟล์เดิมเป็น `settings.json.bak`
  ก่อนเขียนทับแบบ atomic
- ถ้าไฟล์เดิม parse ไม่ได้ → backup เป็น `settings.json.bak` แล้วเขียน template ใหม่

และถ้าไม่มีไฟล์อยู่เลย SMAPI จะสร้างด้วยค่า default ตอนเปิดเกมครั้งแรก.

แก้ไฟล์ได้ขณะเกมปิดอยู่; ค่าที่เกี่ยวกับ mod loading / startup จะมีผลตอนเปิดเกมครั้งถัดไป

---

## Fields

| Field | Default | ความหมาย |
|---|---|---|
| `Adb` | `false` | เปิด ADB integration: logcat mirroring (`SMAPI-Tag`) + console command bridge (`adb-commands.txt`) |
| `SkipIntro` | `false` | ตั้ง `true` เพื่อข้าม title-screen intro (อนิเมชันนก/โลโก้) แล้วขึ้นปุ่ม title ทันที — default เล่น intro ปกติ |
| `NoMods` | `false` | ตั้ง `true` เพื่อข้าม mod ทั้งหมดในโฟลเดอร์ `Mods` (ไม่ validate/load mod ใด ๆ) — launcher แสดง toggle "Disable All Mods" ในหน้า Settings |
| `JoystickTextureStyle` | `"vanilla"` (ค่าว่าง/ไม่รู้จัก → `vanilla`) | สไตล์ไอคอนปุ่มลอยของ virtual joypad: `vanilla` (ใช้ texture เดิมของเกม ไม่มี badge overlay — ค่า default), `xbox` (X = ใช้เครื่องมือ, A = check), `nintendoSwitch` (Y = ใช้เครื่องมือ, A = check), `ab` (A = ใช้เครื่องมือ, B = check), `ps5` (Square = ใช้เครื่องมือ, Cross = check) — ปุ่ม Move ใช้ badge 4-way arrow สี coral (`MoveGlyph`/`MoveAccent`) ร่วมกันทุก style ที่เปิด badge เพื่อให้ทั้ง 3 ปุ่มหน้าตา/ความทึบเท่ากัน — เปลี่ยนได้จาก Options → Joystick texture style ในเกม (บันทึกทันที); ค่าที่ไม่ตรงกับ style ไหนเลยจะ fallback ไป `vanilla` |
| `JoypadOpacity` | `40` | ความทึบของปุ่ม virtual joypad ทั้ง 3 ปุ่ม (Move, A, B) เป็นเปอร์เซ็นต์ (10–100) — ตรงกับ `VirtualJoypad.buttonAlpha` ของเกม (default 0.4 = 40%) เปลี่ยนได้จาก Options → Adjust Joypad Controls → สไลเดอร์ `Joypad Opacity` (บันทึกตอนปล่อยนิ้ว/กด OK, กด Cancel คืนค่าเดิม, กด Default กลับเป็น 40) |
| `RewriteCache.Enabled` | `true` | เปิด cache ของ mod assembly ที่ rewrite แล้ว (ดู `docs/android-rewrite-cache.md`) |
| `RewriteCache.MaxSizeBytes` | `536870912` (512 MiB) | เพดานขนาด cache; เกินแล้วลบ entry เก่าสุดจนเหลือ 80% |
| `DisabledMods` | `[]` | รายการ mod ที่ให้ข้ามตอน load |

`MaxSizeBytes` ≤ 0 หมายถึงใช้ค่า default

---

## Disabled mods

ค่าใน `DisabledMods` จับแบบ **case-insensitive** และรับได้ 3 แบบ:

1. **UniqueID** จาก `manifest.json` — เช่น `Pathoschild.ContentPatcher`
2. **ชื่อโฟลเดอร์** ของ mod — เช่น `ContentPatcher`
3. **path สัมพัทธ์จากโฟลเดอร์ `Mods`** — เช่น `Group/ContentPatcher`

ตัวอย่าง:

```json
{
  "DisabledMods": [
    "Pathoschild.ContentPatcher",
    "Immersive Farm 2 Remastered"
  ]
}
```

mod ที่ตรงจะถูกกรองออกก่อน validate/load จึงไม่เกิด warning และไม่ถูกโหลด — แต่ mod อื่นที่
**require** mod ที่ถูกปิดจะ load ไม่ได้ตาม dependency ปกติ (SMAPI จะรายงานว่า dependency
missing/failed) ถ้าต้องการเก็บไว้เป็น optional dependency ให้แก้ manifest ของ mod นั้นเอง

ตอน load ถ้ามี entry ที่ไม่ตรงกับ mod ที่ติดตั้ง SMAPI จะ log warning ให้เห็น

---

## คำสั่งในเกม / ผ่าน ADB bridge

```
mods list                          # ดูรายการที่ปิดอยู่
mods disable <id หรือ folder>      # เพิ่มเข้า DisabledMods
mods enable <id หรือ folder>       # ลบออกจาก DisabledMods
rewrite_cache status               # ดูสถานะ cache + path ของ settings.json
rewrite_cache on | off             # เปลี่ยน RewriteCache.Enabled
```

เปลี่ยนแล้วมีผลตอนเปิดเกมครั้งถัดไป (mod ถูกโหลดก่อนคำสั่งจะทำงาน)

---

## Migration

เดิม rewrite cache เก็บค่าของตัวเองที่ `.smapi/rewrite-cache/settings.json`
ถ้าไฟล์ใหม่ยังไม่มี ระบบจะ import `{ Enabled, MaxSizeBytes }` จากไฟล์เก่าเข้า
`RewriteCache` แล้วลบไฟล์เก่าทิ้ง เพื่อให้เหลือ source of truth เดียว

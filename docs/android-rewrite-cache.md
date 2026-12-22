# Android — Rewrite cache (ข้ามการ rewrite mod ตอนเปิดเกมรอบถัดไป)

อัปเดต: 2026-12-14
Branch: `sync/4.5.2` (fork อยู่บน SMAPI 4.5.2)
ไฟล์ที่เกี่ยวข้อง:
`src/SMAPI/Android/ModLoading/RewrittenAssemblyCache.cs`,
`src/SMAPI/Android/ModLoading/RewrittenAssemblyCacheEntry.cs`,
`src/SMAPI/Android/ModLoading/AssemblyLoader.Android.cs`,
`src/SMAPI/Android/Commands/RewriteCacheCommand.cs`

เอกสารนี้อธิบายว่า cache นี้ทำอะไร, เก็บที่ไหน, อะไรทำให้ cache ถูก invalidate,
และวิธีปิด/ล้างเมื่อมีปัญหา อ่านก่อนแก้ `AssemblyLoader.cs` หรือไฟล์ใน `Android/ModLoading/`

---

## TL;DR

เดิม `AssemblyLoader` ต้อง rewrite mod DLL ทุกตัวทุกครั้งที่เปิดเกม (Cecil `RecursiveRewriter`
ไล่ทุก instruction + serialize ลง `MemoryStream`) แล้วทิ้งผลไป — ContentPatcher ใช้ ~1.3 วินาที
ต่อครั้ง และ mod ใหญ่ ๆ รวมกันหลายวินาที

ตอนนี้ผลลัพธ์ถูก cache ลงดิสก์ต่อ assembly:

- **รอบแรก (miss)** rewrite ตามปกติ แล้วเขียน DLL/PDB ที่ rewrite แล้ว + sidecar JSON ลง cache
- **รอบถัดไป (hit)** โหลด bytes จาก cache ตรง ๆ ข้าม rewriter ทั้งหมด และ replay warning +
  log message ที่เคยเกิด (log จึงเหมือน rewrite สด)
- parse ด้วย Cecil ยังต้องทำ (เพื่อเดิน dependency + assembly resolver) แต่ส่วนที่แพงคือ
  rewrite/serialize ถูกตัดออก

ตัวอย่าง log รอบที่สอง:

```
[SMAPI] Loading mods...
      Loaded ContentPatcher.dll from rewrite cache (saved ~1.3s).
      Rewrote ContentPatcher.dll to fix Game1.get_locations method...
...
[SMAPI] Rewrite cache: 42/58 assemblies loaded from cache (saved ~12.4s), 0 written to cache.
```

> `Rewrote ... to fix ...` ยังขึ้นเหมือนเดิม เพราะถูก replay จาก cache — ไม่ได้หมายความว่า
> rewrite ใหม่

---

## เก็บที่ไหน

```
/storage/emulated/0/Android/data/abc.smapi.gameloader/files/.smapi/
  settings.json                                  { Adb, RewriteCache: { Enabled, MaxSizeBytes }, DisabledMods }
  rewrite-cache/
    v1/<AndroidBuildInfo.BuildCacheKey>/
      ContentPatcher.<sha256-key>.dll            DLL ที่ rewrite แล้ว
      ContentPatcher.<sha256-key>.pdb            portable PDB ที่ match กัน
      ContentPatcher.<sha256-key>.json           sidecar metadata
```

- ค่าของ cache อยู่ใน `.smapi/settings.json` (`RewriteCache.Enabled`, `RewriteCache.MaxSizeBytes`)
  — ดู `docs/android-settings.md`; ไฟล์เก่าที่ `rewrite-cache/settings.json` ถูก import
  และลบทิ้งอัตโนมัติเมื่อเปิดรุ่นนี้ครั้งแรก
- `<AndroidBuildInfo.CommitHash>` คือ git short SHA ของ commit ที่ build (`nogit` ถ้าไม่มี git) และ
  `<AndroidBuildInfo.IsDirty>` คือ working tree มีการแก้ค้างหรือไม่ (generate ใน `SMAPI.csproj`
  target `GenerateAndroidBuildInfo` / `ResolveAndroidCommitInfo`); `<AndroidBuildInfo.CommitLabel>`
  คือ `CommitHash` + `-dirty` เมื่อ `IsDirty`
- `<AndroidBuildInfo.BuildTimestamp>` คือ Unix timestamp ของ build — cache key/dir ใช้
  `<AndroidBuildInfo.BuildCacheKey>` (`BuildTimestamp`) **build ใหม่ = cache ใหม่ทั้งชุด**
  แม้ commit เดิม dir ของ build เก่าจะถูกลบตอนเริ่ม mod loading
- `settings.json` อยู่นอก build dir จึงไม่หายเมื่อ build ใหม่
- เขียนแบบ atomic: `*.tmp` แล้ว `File.Move(overwrite)` — sidecar JSON เขียนเป็นไฟล์สุดท้าย
  ถ้า crash กลางทางจะไม่มี entry ที่ดูใช้ได้แต่ DLL ไม่ครบ

---

## Cache key (สิ่งที่ทำให้ invalidate)

SHA-256 ของ:

| component | ทำไม |
|---|---|
| `FormatVersion` (1) | เปลี่ยน layout แล้วต้องทิ้งของเก่า |
| `AndroidBuildInfo.BuildCacheKey` | `BuildTimestamp` (Unix build time) — ทุก build ของ SMAPI (รวมถึงการแก้ rewriter ของ fork และ build ซ้ำจาก commit เดิม) |
| `Constants.ApiVersionForAndroid` | 4.5.2.x |
| `Constants.GameVersion` + `Constants.GetBuildVersionLabel()` | เกมแพตช์แล้ว rewrite semantics อาจเปลี่ยน |
| `StardewValley.dll` (length + mtime) | กันกรณี DLL เกมเปลี่ยนโดยไม่ bump version |
| Platform / GameFramework | `Android` / `MonoGame` |
| `RewriteMods` / `ParanoidWarnings` / `LogTechnicalDetailsForBrokenMods` | เปลี่ยน handler set และข้อความ log |
| SHA-256 ของ DLL ต้นฉบับ | mod อัปเดต = miss เฉพาะตัวนั้น |
| `.pdb` (length + mtime) | symbol ที่เขียนลง cache ต้องตรงกับ DLL |
| directory stamp: ทุก `*.dll` ในโฟลเดอร์เดียวกัน (`name\|length\|mtime`) | การ rewrite อาจ resolve type จาก assembly ข้างเคียง (เช่น bundled dependency) |

ทั้งหมดนี้ประกอบเป็น session ต่อ assembly name รอบเดียวต่อ loader

---

## Flow ใน `AssemblyLoader`

hooks ทั้งหมดอยู่ใน `AssemblyLoader.Android.cs` + `#if SMAPI_FOR_ANDROID` ใน `AssemblyLoader.cs`
(~1–5 บรรทัดต่อจุด) เพื่อให้ merge upstream ง่าย

1. `GetReferencedLocalAssemblies` อ่าน bytes ของ DLL แล้วเรียก `TryUseRewriteCache`:
   - hit + `changed` → ใช้ bytes/PDB จาก cache เป็น input ของ Cecil
     (สำคัญ: definition ที่เห็น downstream เหมือนหลัง rewrite สด เช่นการถอด XNA refs)
   - hit + ไม่เปลี่ยน → parse ต้นฉบับต่อ (ไม่มี payload)
   - miss → parse ต้นฉบับ แล้วเริ่มจับเวลา/ข้อความ
2. `RewriteAssembly` ต้นทางเรียก `Cache.TryReplay`:
   - hit → `mod.SetWarning(...)` + replay messages ผ่าน `Monitor.LogOnce` แล้ว return
     `changed` จาก cache โดยไม่เข้า rewriter เลย
   - miss → เริ่ม session (จับ message ที่ `ProcessInstructionHandleResult` log)
3. ตอน load:
   - hit + `changed` → `Assembly.Load(cachedDll, cachedPdb)`
   - miss + `changed` → serialize definition แล้ว `SaveRewritten` + `Assembly.Load(bytes, pdb)`
   - ไม่เปลี่ยน → `SaveUnchanged` (sidecar บอกว่าไม่ต้อง rewrite) + `UnsafeLoadFrom`
4. `Dispose` → `Flush()`: prune ตามขนาด + log สรุป

### Safety

- cache DLL ผิดรูป/ตัดขาด (size ไม่ตรง, ไม่ใช่ `MZ`) → ลบ entry แล้ว rewrite สด
- `Assembly.Load` จาก cache โยน exception → ลบ entry แล้ว serialize definition ที่ parse
  จาก cache (ซึ่ง rewrite แล้ว) แทน — mod ไม่พัง
- อ่าน/เขียน cache ไม่ได้ → ปิด cache พร้อม log warning ครั้งเดียว ไม่ทำให้ mod load fail
- `ModFixRegistry` (Android pass หลัง rewrite) ยังรันทุกครั้งเหมือนเดิม; ปัจจุบันยังไม่มี fix
  ที่ลงทะเบียน `RegisterAssemblyRewriter` จึงไม่มีผลกับ cache

---

## คำสั่ง

ใช้ได้ทั้ง console ในเกม และผ่าน ADB bridge (`scripts/smapi-adb.ps1`):

```
rewrite_cache status      # เปิด/ปิด, จำนวน entry, ขนาด, สรุปผลรอบล่าสุด
rewrite_cache clear       # ลบ cache ทั้งหมด (สร้างใหม่รอบหน้า)
rewrite_cache off         # ปิดถาวร (มีผลรอบเปิดเกมถัดไป)
rewrite_cache on          # เปิดกลับ
```

ปิดชั่วคราวเพื่อ debug ได้ด้วย environment variable `SMAPI_NO_REWRITE_CACHE=1`

ขนาดสูงสุดตั้งได้ใน `.smapi/settings.json` (`RewriteCache.MaxSizeBytes`, default 512 MiB) —
เกินแล้วลบ entry เก่าสุด (ตาม mtime ของ sidecar) จนเหลือ 80% ของเพดาน

---

## ข้อควรรู้เมื่อแก้โค้ด

- แก้ rewriter/handler/`ModFixRegistry` ใน SMAPI → ไม่ต้องล้าง cache เอง เพราะ `BuildCacheKey`
  (`BuildTimestamp`) เปลี่ยนทุก build (cache dir ใหม่)
- **อย่า** ลด `BuildCacheKey` ออกจาก key หรือทำ cache ข้าม build — จะได้ผล rewrite ของโค้ดเก่า
  มาทับ mod
- ถ้าเพิ่มข้อมูลใหม่ที่ `RewriteAssembly` ใช้ตัดสินใจ (config, ค่าคงที่ใหม่) ต้องเพิ่มใน
  `GetCacheKey` ด้วย ไม่งั้น cache จะ stale ข้ามการเปลี่ยนค่านั้น
- อย่าเขียนทับ DLL ต้นฉบับใน `Mods/` — cache เป็นสำเนาแยกเสมอ

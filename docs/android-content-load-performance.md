# Android — Content load performance (Content Patcher / asset loading)

อัปเดต: 2026-12-20
Branch: `develop` (fork อยู่บน SMAPI 4.5.2)
ไฟล์ที่เกี่ยวข้อง:
`src/SMAPI/Framework/ContentManagers/ModContentManager.cs`,
`src/SMAPI/Framework/ContentManagers/ModContentManager.Android.cs`,
`src/SMAPI/Android/Content/AndroidImageDecoder.cs`,
`src/SMAPI/Android/Content/RawImageCache.cs`,
`src/SMAPI/Framework/ContentManagers/BaseContentManager.cs`,
`src/SMAPI/Framework/ContentManagers/GameContentManager.cs`,
`src/SMAPI/Framework/Content/AssetDataForImage.cs`,
`src/SMAPI/Framework/ModHelpers/GameContentHelper.cs`,
`src/SMAPI/Android/Threading/MainThreadDispatcher.cs`,
`src/SMAPI/Android/Threading/AsyncTaskDispatcher.cs`,
`src/SMAPI/Framework/Logging/LogFileManager.cs`,
`src/SMAPI/Framework/Monitor.cs`

เอกสารนี้บันทึกผลการวิเคราะห์ว่า **ทำไมการโหลด asset ตอนโหลดเซฟ (โดยเฉพาะ Content Patcher)
ถึงช้า ~50–100ms ต่อ asset และบางตัว 500–800ms** พร้อมแผน optimize
(สถานะ 2026-12-20: วิเคราะห์เสร็จ + ทำ **P0.1–P0.3 แล้ว** และวัดผลแล้ว, P1/P2 ยังไม่ทำ)

---

## TL;DR

ช่องว่าง ~100ms ระหว่างบรรทัด `Content Patcher loaded/edited ...` **ไม่ใช่ log ช้า** —
log ถูกพิมพ์ *หลัง* SMAPI โหลด/แก้ asset นั้นเสร็จแล้ว ช่องว่างจึงคือเวลาของ asset ถัดไป:
`AssetRequested` → `RawLoad`/CP loader → decode/parse → apply editors → texture upload → log

วัดจาก logcat (millisecond) ของ run 2026-12-20 11:48 บน POCO F3 (SVE + Content Patcher 2.9.1,
SMAPI 4.5.2.1): task `Load_LoadForNewGame` ใช้ **17,073ms** (run 12:11 ใช้ 18,225ms)

| หมวด | จำนวน event | เวลารวม | สัดส่วน |
|---|---:|---:|---:|
| `Content Patcher loaded asset ...` | 314 | 15,002ms | 87.9% |
| `Content Patcher edited ...` | 40 | 2,040ms | 11.9% |
| อื่น ๆ (เริ่ม/จบ task) | 1 | 31ms | 0.2% |

- median gap = **16ms**, 200/355 gaps < 20ms
- แต่มี 46 gaps > 100ms และ 12 gaps > 250ms (heavy tail = ภาพ PNG ใหญ่ของ SVE)
- top 20 assets กินเวลา 50.4% ของทั้งหมด
- 314 load events แต่ชื่อไม่ซ้ำ 240 ชื่อ → **73 asset ถูกโหลดซ้ำ 2 ครั้ง**
  (first occurrence ของชื่อที่ซ้ำ = 7,351ms, repeat occurrence = 4,136ms)

ต้นเหตุหลักเป็นของฝั่ง SMAPI Android ไม่ใช่ Content Patcher โดยตรง:

1. **PNG decode ช้า** — `ModContentManager.LoadRawImageData` ทำ 3–4 full-image copy/alloc
   (`SKBitmap.Decode` → `bitmap.Pixels` → `SKPMColor.PreMultiply` → managed loop เป็น `Color[]`)
2. **โหลดซ้ำหลาย content manager** — แต่ละ `GameContentManager` cache แยกกัน (main / `xTileContent` /
   per-mod content helper / temporary) และ `FixTilesheetPaths` โหลด tilesheet เต็มภาพแค่เพื่อเช็ก existence
3. **`PatchImage` ถูก marshal ไป main thread ต่อ 1 patch** — background thread `task.Wait()` รอ frame
   + GL `GetData`/`SetData` ต่อ patch
4. **Logging เป็นตัวประกอบรอง** — `AutoFlush=true` + logcat JNI ต่อบรรทัด (~0.5–1 วิรวมทั้ง load)

---

## วิธีวัด / reproduce

-logcat ของ Android มี millisecond precision (log file SMAPI เองมีแค่ระดับวินาที) ใช้:
  ```bash
  MSYS_NO_PATHCONV=1 adb logcat -d -s SMAPI-Tag > tmp/logcat.txt
  ```
- แยกช่วง task `Starting Task On Background id: 'Load_LoadForNewGame'` ถึง
  `Completed Task On Background id: Load_LoadForNewGame`
- คำนวณ delta ระหว่างบรรทัด แล้วถือว่า delta นั้นเป็นค่าใช้จ่ายของ asset ที่บรรทัดปลายทางระบุ
  (เช่น gap ก่อน `loaded asset 'X'` = เวลาโหลด X)
- สคริปต์วิเคราะห์ที่ใช้รอบนี้อยู่ใน `tmp/` (scratch, ไม่ commit) — ดูตัวเลขตารางด้านบน

ตัวอย่าง gap ที่วัดได้ (run 11:48):

| asset | ขนาดภาพ | gap ครั้งแรก | gap ครั้งที่ 2 |
|---|---:|---:|---:|
| `Maps/ForbiddenMaze_Darkness` | 2496×2496 (6.23M px, 24.9MB raw) | 783ms | 234ms |
| `Maps/Highlands_CanopyTreeShadows` | 1254×1764 (2.21M px, 8.9MB raw) | 654ms | 93ms |
| `Maps/spring_SVE_Tilesheet2` | 1216×1200 (1.46M px, 5.8MB raw) | 138ms | 120ms |
| `Maps/z_CastleVillage` | ~471KB PNG | 316ms | 288ms |
| `Maps/ForestWest_Shadow` | ~1.16MB PNG | 274ms | 217ms |
| `Maps/HighlandsCavern_LightingTilesheet` | ~1.35MB PNG | 250ms | 251ms |
| `Maps/spring_town` (edited) | vanilla XNB ~115KB | 685ms | 57ms |

---

## สาเหตุที่ 1 — PNG decode ทำ 3–4 ชุดต่อภาพ

`src/SMAPI/Framework/ContentManagers/ModContentManager.cs:224-257` (`LoadRawImageData`, upstream code
ที่ fork สืบทอดมา):

```csharp
using SKBitmap bitmap = SKBitmap.Decode(stream);
rawPixels = SKPMColor.PreMultiply(bitmap.Pixels);   // alloc/copy SKColor[] + SKPMColor[]
var pixels = GC.AllocateUninitializedArray<Color>(rawPixels.Length);
for (int i = 0; i < pixels.Length; i++)             // managed loop ทุก pixel
    pixels[i] = ...;
```

- ภาพ 2496×2496 มี 6.23M pixels → 1 ครั้ง allocate ราว `SKColor[]` 25MB + `SKPMColor[]` 25MB +
  `Color[]` 25MB + native bitmap 25MB ≈ **~100MB ต่อการโหลด 1 ภาพ** → LOH/GC pressure
- `bitmap.Pixels` + `SKPMColor.PreMultiply` + managed loop เป็น CPU หนักบนมือถือ
- Content Patcher ใช้ path นี้ทั้ง `Load` (Texture2D) และ `EditImage` source (`IRawTextureData`)
  จึงกระทบทุก content pack (SVE, Ridgeside ฯลฯ)
- `LoadImageFile` ยังสร้าง `Texture2D` + `SetData` ต่อจาก decode เดิม

---

## สาเหตุที่ 2 — asset เดียวกันถูกโหลดซ้ำ (73 asset)

SMAPI สร้าง `GameContentManager` หลายตัวที่ cache (`LoadedAssets`) แยกกัน:

- `Game1.content` — main (`SCore.CreateContentManager`)
- `Game1.xTileContent` — `CreateContentManager` คืน manager `(generated)` ใหม่
  (`src/SMAPI/Framework/SCore.cs:1649-1690`)
- per-mod `GameContentHelper` — `contentCore.CreateGameContentManager(prefix + ".content")`
  (`src/SMAPI/Framework/ModHelpers/GameContentHelper.cs:58`) → manager ของ content pack แต่ละ pack
- temporary managers

โดยเฉพาะ `ModContentManager.TryGetTilesheetAssetName` (`ModContentManager.cs:470`):

```csharp
this.GameContentManager.LoadLocalized<Texture2D>(contentKey, this.GameContentManager.Language, useCache: true);
```

- เรียกแค่ **เพื่อเช็กว่า tilesheet มีอยู่** แต่โหลด/ decode PNG เต็มภาพเข้า cache ของ
  per-mod manager (comment บอก "not storing the asset" แต่ในทางปฏิบัติมัน cache ไว้)
- เกมจริงค่อยโหลด tilesheet เดิมซ้ำผ่าน manager ของเกม (`updateSeasonalTileSheets` +
  `map.LoadTileSheets`) → decode เต็มภาพซ้ำ 2 รอบ + CP loader/editor รันซ้ำ
- ดูจาก log: ชุด `loaded 'Maps/spring_SVE_Tilesheet2'` … `loaded 'Maps/Town'` รอบแรกเกิดตอน
  `FixTilesheetPaths` ระหว่าง CP load map, รอบสองเกิดตอนเกมโหลด tilesheet จริง

ผลกระทบ: first occurrence ของชื่อที่ซ้ำ **7,351ms** + repeat occurrence **4,136ms**
(out of 15,002ms loaded)

---

## สาเหตุที่ 3 — `PatchImage` รอ main thread ต่อ patch

`src/SMAPI/Framework/Content/AssetDataForImage.cs:43, 99, 174` (block `#if SMAPI_FOR_ANDROID`):

- background loader thread (`Load_LoadForNewGame`) เรียก `MainThreadDispatcher.RunOnMainThread(...)`
  (`src/SMAPI/Android/Threading/MainThreadDispatcher.cs:31-35`) → enqueue + `task.Wait()`
- main thread drain queue ใน `AsyncTaskDispatcher.OnGameUpdate`
  (`src/SMAPI/Android/Threading/AsyncTaskDispatcher.cs:114-142`) หนึ่งครั้งต่อ `Game.Update`
  และจำกัด 32ms/เฟรม → อย่างน้อย 1 frame wait ต่อ patch
- `PatchImageImpl` ยังทำ `target.GetData` (GL readback) + `target.SetData` (upload) ต่อ patch
- CP `EditImage` แต่ละรายการ = 1 `PatchImage` call → ภาพที่มีหลาย edit จะเสียหลาย frame
  (เช่น `Maps/spring_town` edited 685ms — มี 2 patch เล็ก ๆ จาก SVE `DustyTop/DustyBottom` แต่ gap
  รวม XNB texture load ของ `spring_town` ด้วย; **ยังต้อง instrument แยก** ว่าเป็น decode XNB
  หรือ main-thread wait เท่าไร)

รวมกลุ่ม `edited` = 2,040ms (11.9% ของ load)

---

## สาเหตุที่ 4 — Logging (secondary)

- `LogFileManager` (`src/SMAPI/Framework/Logging/LogFileManager.cs:44`):
  `new StreamWriter(path, append: false) { AutoFlush = true }` → ทุกบรรทัด flush ลง
  `/storage/emulated/0/.../SMAPI-latest.txt` (FUSE/emulated storage)
- `Monitor.LogImpl` (`src/SMAPI/Framework/Monitor.cs:188-197`) ถือ `Monitor._lock` ขณะเขียนไฟล์
  แล้วเรียก `AndroidLog.Write` (JNI `Android.Util.Log.Debug`) + callback ต่อบรรทัด
- 356 บรรทัดในช่วง 17 วิ → ประเมิน ~0.5–1 วิ (~ไม่ใช่สาเหตุหลักของ gap 100ms) แต่แย่ง lock
  กับ main thread ได้ง่ายและแก้ไม่ยาก

---

## ผลวัดหลังทำ P0 (2026-12-20)

วัดบน POCO F3 (id `2cd8cc45`), SMAPI build `Debug`, SVE + Content Patcher 2.9.1,
save เดียวกันทุก run: **`yiyvvy_393252417`** (Day 3 Summer Y1, 500g — row 4 ใน load menu)
ทุก phase วัด 3 รอบ (force-stop → Play Game → title ready → Load → tap save → รอ
`Completed Task ... Load_Locations`) ค่าที่แสดงเป็น **median (min–max) ms**

| phase | `ReadSave` | `LoadForNewGame` | `Locations` | ผลรวม 3 task | CP loaded events | dup names |
|---|---:|---:|---:|---:|---:|---:|
| baseline (ก่อน P0.1) | 3,995 (3,994–4,094) | **19,107** (18,991–19,125) | 2,386 (2,236–2,437) | **25,471** | 416 | 81 |
| P0.1 fast decode | 4,054 (4,004–4,193) | **15,447** (15,040–15,461) | 2,269 (2,120–2,270) | **21,770** | 415–416 | 81 |
| P0.2 raw image cache | 4,023 (4,015–4,121) | **14,713** (14,447–14,797) | 2,320 (2,303–2,348) | **21,030** | 414–416 | 81 |
| P0.3 prewarm main cache | 4,075 (3,997–4,109) | **11,580** (11,086–11,766) | 2,262 (2,236–2,269) | **17,925** | 334–335 | **0** |

สรุปการเปลี่ยนแปลง (median):

- **P0.1**: `LoadForNewGame` 19,107 → 15,447ms (**-19.2%**) — cut decode copies/loop
- **P0.2**: 15,447 → 14,713ms (**-4.8%** เทียบ P0.1) — repeat load cost 3,303 → 1,947ms
- **P0.3**: 14,713 → 11,580ms (**-21.3%** เทียบ P0.2, **-39.4%** เทียบ baseline) —
  loaded events 416 → 334, duplicate asset loads 81 → **0**
- overall: `LoadForNewGame` **19.1s → 11.6s**, total 3 tasks **25.5s → 17.9s (-29.6%)**
- `ReadSave` ~4.0s ไม่เปลี่ยน (จุดนี้ไม่ใช่ bottleneck ของ PNG/map load)
- ทุก 12 run: `errors=0`, `warns=0`, โหลด save เดิมทุกครั้ง, save file ไม่ถูกแก้
  (mtime ยังเป็น 2026-12-02), ไม่มี `Save` task ระหว่างวัด

ตัวอย่าง per-asset (logcat ms, first/repeat occurrence):

| asset | baseline | P0.1 | P0.2 | P0.3 |
|---|---:|---:|---:|---:|
| `Maps/ForbiddenMaze_Darkness` (2496×2496) | 692 / 194 | 594 / 106 | 652 / 25 | 643 (once) |
| `Maps/z_CastleVillage` | 344 / 280 | 216 / 149 | 223 / 44 | 216 (once) |
| `Maps/HighlandsCavern_LightingTilesheet` | 245 / 232 | 149 / 149 | 158 / 142 | 148 (once) |

หมายเหตุ:

- P0.2 cache ตั้งเพดาน 64MB: `HighlandsCavern_*` มี 3 tilesheet ใหญ่ ~25MB ต่อภาพ
  (รวม >64MB) จึงถูก evict ก่อนโหลดซ้ำ ทำให้ยังเห็น repeat ~142–152ms ใน phase P0.2;
  หลัง P0.3 duplicate หายไปทั้งหมด (cache ยังมีประโยชน์กับ reload/invalidate รอบถัดไป)
- ระหว่าง rebuild แต่ละ phase รอบแรก title screen อาจช้าลงเพราะ rewrite cache ของ mod
  ถูก invalidate (เห็น title ready 14–92s) — ไม่กระทบ metric ที่วัดจาก `Load_ReadSave`
  ถึง `Load_Locations`
- ภาพหน้าจอหลังโหลด (`tmp/perf/p03-*-4-world.png`) แสดง farmhouse textures ปกติ

---

## แผน optimize (P0 ทำแล้ว, P1/P2 ยังไม่ทำ)

> ต้อง merge-friendly: ของใหม่ใส่ใน `src/SMAPI/Android/` หรือ `*.Android.cs`;
> แตะไฟล์ upstream ให้น้อยที่สุด ครอบ `#if SMAPI_FOR_ANDROID` + comment `// Android: ...`

### P0 — คุ้มที่สุด ทำก่อน (เสร็จแล้ว 2026-12-20)

- [x] **P0.1 Fast PNG decode (`src/SMAPI/Android/Content/AndroidImageDecoder.cs` ใหม่)**
  - decode ตรงเป็น `SKColorType.Rgba8888` + `SKAlphaType.Premul` ผ่าน `SKCodec.GetPixels`
    แล้ว copy buffer ทีเดียวเข้า `Color[]` ด้วย `Buffer.MemoryCopy` (unsafe)
  - `Color` ของ MonoGame คือ `_packedValue = A<<24 | B<<16 | G<<8 | R`
    → memory little-endian เรียง `R,G,B,A` ตรงกับ `Rgba8888` พอดี
  - fallback ไป path เดิม (`SKBitmap.Decode` + `SKPMColor.PreMultiply` + loop) เมื่อ
    `SKCodec` decode ไม่สำเร็จ (`result != Success`) เพื่อรักษาพฤติกรรม PNG แปลก ๆ
  - hook `#if SMAPI_FOR_ANDROID` ใน `ModContentManager.LoadRawImageData`
  - ผล: `LoadForNewGame` 19,107 → 15,447ms (-19.2%)

- [x] **P0.2 Cache decoded raw image ข้าม content manager (`src/SMAPI/Android/Content/RawImageCache.cs` ใหม่)**
  - key = `fullPath + fileLength + LastWriteTimeUtc.Ticks`
  - LRU จำกัด **64MB**, TTL 45 วิ (idle), cleanup timer ทุก 15 วิ และหยุด timer เมื่อ cache ว่าง
    (เพื่อไม่ค้าง memory หลังโหลดเกม)
  - thread-safe ด้วย lock; decode นอก lock; เก็บ immutable `RawTextureData`
  - `LoadImageFile` (`Texture2D`) ใช้ array ร่วมได้เลย (read-only ต่อ `SetData`);
    ทาง `IRawTextureData` (mod เห็น/mutate ได้) คืน `Color[]` clone
  - **ไม่ share `Texture2D` ระหว่าง manager** — ยังคง invariant ของ SMAPI
  - ผล: `LoadForNewGame` 15,447 → 14,713ms (-4.8%); repeat load cost 3,303 → 1,947ms

- [x] **P0.3 เลี่ยง validation load ใน `FixTilesheetPaths` (`ModContentManager.cs` `TryGetTilesheetAssetName`)**
  - เดิม: `this.GameContentManager.LoadLocalized<Texture2D>(...)` (per-mod manager cache
    แยกจาก main) → decode/edit เต็มภาพแล้วทิ้ง cache
  - ใหม่บน Android: `this.Coordinator.MainContentManager.LoadLocalized<Texture2D>(...)`
    → prewarm cache ของ `Game1.content` (main) ซึ่งเกมจะใช้โหลด tilesheet จริงตอน `map.LoadTileSheets`
    ทำให้การโหลดครั้งต่อไปเป็น cache hit (ยังรักษา validation/loader error + localization semantics)
  - ผล: `LoadForNewGame` 14,713 → 11,580ms (-21.3%); loaded events 416 → 334;
    duplicate asset loads 81 → 0 (logcat) — ดู `HighlandsCavern`/`spring_SVE_Tilesheet2` โหลดครั้งเดียว

### P1 — ต่อจาก P0

- [ ] **P1.1 Batch `PatchImage`**
  - เก็บ CPU shadow buffer ต่อ `AssetDataForImage`; snapshot `GetData` ครั้งเดียวบน main thread,
    merge pixel ทั้งหมดบน background (CPU ล้วน), `SetData` ครั้งเดียวตอนจบ asset (หรือ lazy flush)
  - ตัด `RunOnMainThread`/`task.Wait()` ต่อ patch และ GL readback/upload ต่อ patch
  - คุ้มกับภาพที่มีหลาย EditImage; ต้องระวัง `IAssetDataForImage` API ที่ mod อาจอ่าน `Data`
    ระหว่าง edit

- [ ] **P1.2 Logging**
  - `LogFileManager` เปลี่ยนเป็น buffered stream + flush เป็นระยะ/background (`AutoFlush=false`)
  - ย้าย I/O ออกจาก `Monitor._lock`
  - (option) skip การ mirror TRACE ลง logcat หรือเปิด/ปิดตาม setting/log level

- [ ] **P1.3 Instrumentation แยก stage**
  - timer รอบ `RequestAssetOperations` / `LoadRawImageData` (decode vs texture upload) /
    `PatchImage` (wait main thread vs merge) / `ApplyEditors`
  - ใช้ยืนยันสาเหตุ 685ms ของ `Maps/spring_town` และวัดผลหลัง optimize

### P2 — ไอเดียต่อยอด (ยังไม่ต้องทำ)

- [ ] Prefetch/decode asset ล่วงหน้าบน background (ต้องรู้รายการ asset ล่วงหน้า — ยังไม่ชัด)
- [ ] ตรวจ `TextureDataRewriter` / `GetColorData` (patch ของ fork เอง) ว่ามี overhead ในเส้นทางนี้ด้วยไหม
- [ ] ดู log อื่นที่มี `loaded/edited` นอกช่วง `Load_LoadForNewGame` (เช่น `Load_ReadSave`
  4.4–6.4 วิ, `Load_Locations` 5.2 วิ) — pipeline เดียวกันน่าจะได้ผลเช่นกัน

---

## ผลลัพธ์ที่ได้ / สิ่งที่เหลือ

- P0.1–P0.3 ลด `Load_LoadForNewGame` จาก **19.1s → 11.6s** และ total 3 task **25.5s → 17.9s**
  (คาดหวังไว้ว่า ~3–6 วิ แต่ภาพใหญ่ยังเหลือ decode/upload ต่อภาพ ~100–650ms)
- `Maps/ForbiddenMaze_Darkness` (2496×2496, 25MB raw): first/repeat
  `692/194ms → P0.2 652/25ms → P0.3 643ms (ครั้งเดียว)` — first occurrence ยังใช้เวลา ~600ms
  ส่วนใหญ่ไม่ใช่ per-pixel loop แล้ว (น่าจะเป็น Skia decode + `Texture2D` create/`SetData`
  + CP loader) → ควรทำ P1.3 instrumentation แยก stage ก่อน optimize ต่อ
- ต้องไม่มีภาพ/สีเพี้ยน: PNG มี alpha → premultiply semantics ต้องตรงกับของเดิม
  (เทียบภาพที่ patch/โหลดจาก CP เช่น `spring_SVE_Tilesheet2`, ภาพ EditImage overlay/mask)
- ไม่มี exception ใหม่ใน `ErrorLogs/SMAPI-latest.txt` (12 run หลังแก้: errors=0 warns=0)
- เปิด SVE + โหลดเซฟ, ตรวจ `Load_LoadForNewGame` / `Load_ReadSave` / `Load_Locations` และ title menu
  (screenshot หลังโหลด `tmp/perf/p03-*-4-world.png` แสดง farmhouse textures ปกติ)

## Verification checklist (ก่อน merge/ส่งงาน)

- [x] compile 0 errors ด้วย `-c Android -p:Platform=ARM64` (`SMAPI_FOR_ANDROID`)
- [x] push DLL + `push-smapi.ps1 -StopApp -PlayGame` แล้วโหลดเซฟจริง 3 รอบ/phase
- [x] `git diff <upstream-tag> -- <ไฟล์ upstream ที่แตะ>` มีเฉพาะ `#if SMAPI_FOR_ANDROID` hook
      + comment `// Android:` สั้น ๆ (ดู `ModContentManager.cs`)
- [x] `git merge-tree --write-tree --name-only HEAD 4.5.2` ไม่มี conflict ใหม่

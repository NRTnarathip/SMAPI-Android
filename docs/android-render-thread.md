# Android — Game loop บน dedicated render thread + แก้ ANR

อัปเดต: 2026-12-20
Branch: `develop` (fork อยู่บน SMAPI 4.5.2)
ไฟล์ที่เกี่ยวข้อง:
`../SMAPI-Android-Launcher/Launcher/Game/SMAPIActivity.cs`,
`../SMAPI-Android-Launcher/Launcher/Game/RenderThreadTool.cs`,
`../SMAPI-Android-Launcher/Launcher/docs/performance.md` (§13),
`src/SMAPI/Android/Threading/GameThreadAffinity.cs`,
`src/SMAPI/Android/Threading/MainThreadDispatcher.cs`,
`src/SMAPI/Android/Threading/AsyncTaskDispatcher.cs`,
`src/SMAPI/Android/Threading/GameUpdateDispatcher.cs`,
`src/SMAPI/Framework/Content/AssetDataForImage.cs`

เอกสารนี้บันทึกว่า **ทำไมเกมบน Android เกิด ANR ตอนโหลด mod/asset**,
**แก้โดยย้าย game loop ไป dedicated render thread**, และ **บั๊กจอขาวหลังโหลด mods**
ที่ตามมา (thread identity ของ SMAPI ยังผูกกับ Android UI thread) พร้อมวิธีตรวจ/ทดสอบ

---

## TL;DR

- เดิม MonoGame รัน `Game.Update`/`Draw` บน **Android UI thread** — เฟรมที่โหลด mod/asset
  นานเกิน 5 วินาทีทำให้ input dispatch timeout → ANR dialog (MIUI เด้งซ้ำแม้กด Wait)
- แก้: `SMAPIActivity.OnCreate()` ตั้ง `RenderOnUIThread = false` ก่อน `base.OnCreate`
  แล้วใช้ `RenderThreadTool` (Harmony) เรียก `Resume()` ก่อน `Run()` ให้ MonoGame worker thread
  รันเกมได้จริง; ส่วน game-thread identity + patch `Game1.IsOnMainThread()` อยู่ที่
  `GameThreadAffinity` ฝั่ง SMAPI (Harmony prefix บน `Game.DoInitialize`/`Game.DoUpdate`)
- ลบ `InputGateTool` / `WindowManagerFlags.NotTouchable` input gate ออก เพราะ game loop
  ไม่ได้อยู่บน UI thread แล้ว (ทดสอบ freeze 8 วิ + touch spam แล้วไม่มี ANR)
- **บั๊กที่เจอหลังย้าย**: จอขาวค้างหลังโหลด mods — `MainThreadDispatcher.MainThread`
  ยังเป็น Android UI thread (เพราะ `Program.Main` ถูกเรียกใน `OnCreate`) แต่ game loop
  ย้ายไป thread ใหม่ ทำให้ `AssetDataForImage.PatchImage` คิดว่าตัวเองอยู่ background thread
  → enqueue งานลง main-thread queue แล้ว `task.Wait()` แต่ queue ถูก drain บน game thread
  เดียวกันที่กำลังบล็อกอยู่ → **deadlock**
- แก้: `GameThreadAffinity` (SMAPI) bind `MainThreadDispatcher.BindCurrentThread()` ที่
  `Game.DoInitialize`/`Game.DoUpdate` prefix + `RunOnMainThread` เรียก callback ตรงถ้าอยู่บน
  main thread อยู่แล้ว

---

## อาการ ANR เดิม (ก่อนย้าย thread)

`SMAPIActivity.OnCreate()` รันงานหนักทั้งหมดบน Android UI thread:

- `Harmony.PatchAll()`
- `Assembly.LoadFrom(StardewValley.dll)` / `StardewModdingAPI.dll`
- `MainActivityPatcher.Apply()`, `NativeLibManager.Loads()`
- เรียก `Program.Main` ผ่าน reflection
- และ **game loop เอง** (Update/Draw) เพราะ MonoGame `RenderOnUIThread = true` (default)
  → ทุก asset load / mod init / Content Patcher patch วิ่งบน UI thread

Android นับว่า ANR เมื่อ input event ค้างเกิน ~5 วินาทีระหว่างที่ UI thread ไม่ว่าง
ตอนโหลด mod + asset แรก (SVE/RSV/CP) มีเฟรมที่ยาวกว่านั้น → ANR dialog และ MIUI
แสดง dialog ซ้ำจนกว่าจะ kill process

### สิ่งที่ลองแล้วแต่ไม่ใช่ทางแก้จริง

1. **InputGateTool** (commit `420f15d`) — Harmony prefix บน `Game1.Instance_Update`
   ตั้ง `WindowManagerFlags.NotTouchable` ระหว่างโหลด/loadingMode เพื่อไม่ให้ Android
   ส่ง input เข้ามาระหว่าง main thread ค้าง
   - กัน ANR ได้จริง แต่เป็นแค่ซ่อนอาการ — UI thread ยังค้าง เกมกระตุก/animation ค้าง
     และ window กดไม่ได้ระหว่างโหลด
2. **RenderOnUIThread = false ครั้งแรก** — จอดำ
   - `MonoGameAndroidGameView.Run()` เริ่ม worker thread ขณะ state ยังเป็น
     `Exited_GameThread` → loop เห็น state นั้นแล้วปิดตัวเองก่อน `OnResume` จะเรียก
     `Resume()` → ต้องเรียก `Resume()` ก่อน `Run()`
   - `Game1.IsOnMainThread()` (decompile: `StardewValley/Game1.cs:11770`) เช็ก
     `!Thread.CurrentThread.IsBackground` ซึ่งเป็น `false` บน worker thread ของ MonoGame
     → เกมข้าม `PushUIMode`/`SetRenderTarget` → ไม่วาด UI (จอดำ)
   - แก้ทั้งสองอย่างใน `RenderThreadTool` (commit `f625d35`)

---

## Thread model

### ก่อน (RenderOnUIThread = true)

```
Android UI thread (main looper)
  ├─ SMAPIActivity.OnCreate / lifecycle / input dispatch
  ├─ Program.Main → MainThreadDispatcher.Initialize()  ← MainThread ถูก bind ที่นี่
  ├─ MonoGame Game loop (DoInitialize / DoUpdate / Draw)
  ├─ Mod init + asset load + Content Patcher (PatchImage ฯลฯ)
  └─ Game1.IsOnMainThread() == true

background threads
  └─ AsyncTaskDispatcher.RunInBackground / SMAPI tasks (decode, rewrite cache, ...)
```

ทุกอย่างอยู่ thread เดียวกัน → frame ไหนยาวเกิน 5 วิ = ANR

### หลัง (RenderOnUIThread = false)

```
Android UI thread
  └─ Activity lifecycle / input dispatch / window flags (ไม่ทำเกม/asset work)

Dedicated game thread (.NET Long Running; SMAPI log "Android game thread bound: N.")
  ├─ MonoGame Game loop (DoInitialize / DoUpdate / Draw)
  ├─ Mod init + asset load + Content Patcher
  ├─ Game1.IsOnMainThread() == true (SMAPI GameThreadAffinity patch)
  └─ SMAPI MainThreadDispatcher.MainThread (bind ใน GameThreadAffinity prefix)

background threads
  └─ AsyncTaskDispatcher.RunInBackground (decode PNG, taskOnMainThread, ...)
```

| งาน | รันบน |
|---|---|
| Activity lifecycle, `Window` flags, input dispatch | Android UI thread |
| `Game.Update`/`Draw`, mod/asset loading, `PatchImage` (`GetData`/`SetData`) | game thread |
| `AsyncTaskDispatcher.RunInBackground`, image decode, file I/O | background threads |
| งานที่ต้อง sync กับ main thread (`MainThreadDispatcher.RunOnMainThread`) | game thread (queue ถูก drain ใน `GameUpdateDispatcher.Update`) |

---

## ฝั่ง launcher — `RenderThreadTool`

`../SMAPI-Android-Launcher/Launcher/Game/SMAPIActivity.cs:40`
ตั้ง `RenderOnUIThread = false` ก่อน `base.OnCreate(bundle)` และเรียก `RenderThreadTool.Apply(harmony)`
หลังโหลด `StardewValley.dll`

`RenderThreadTool.cs` patch MonoGame จุดเดียว:

| Patch | หน้าที่ |
|---|---|
| prefix `MonoGameAndroidGameView.Run()` | ถ้า `!RenderOnUIThread` เรียก `Resume()` ก่อน `Run()` (แก้จอดำจาก state `Exited_GameThread`) |

- game-thread identity / binding และ patch `Game1.IsOnMainThread()` **ย้ายไปอยู่ฝั่ง SMAPI**
  (`src/SMAPI/Android/Threading/GameThreadAffinity.cs`) — แหล่งเดียว ครอบทุก update phase
  (mod loader / content loader / ปกติ) โดยไม่ผูกกับ launcher
- ต้องใช้ launcher ใหม่คู่กับ SMAPI ที่มี `GameThreadAffinity` (launcher เดิมยัง patch
  `Game1.IsOnMainThread` เอง — ถ้าใช้ launcher ใหม่กับ SMAPI เก่าจะจอดำ/ไม่วาด UI)
- `Game1.IsOnMainThread()` เป็น static ในเกมที่ใช้ตัดสินว่าทำ GL/UI-state work ได้ไหม
  (`PushUIMode`, `SetRenderTarget`, `Draw` operations)
- งาน Android UI (`Window`, `Activity`, `Toast`) ต้องทำบน UI thread เท่านั้น;
  ฝั่ง launcher ไม่มี `NotTouchable` / `SetGameInputEnabled` แล้ว
- `InputGateTool.cs` ถูกลบออกแล้ว (commit `b25d9b2`) — window รับ touch ได้
  ตลอด; การทดสอบ freeze 8 วิบน game thread + touch spam ทุก 0.2 วิ ได้ 64 delivered touch
  events ไม่มี ANR (ไม่มี dropbox ANR / "is unresponsive") — ดู `performance.md` §13

---

## ฝั่ง SMAPI — แก้บั๊กจอขาวหลังโหลด mods

### อาการ

หลังเพิ่ม `RenderOnUIThread = false` เกมโหลด mod ผ่าน แต่ค้างเป็น **จอขาว** หลังโหลด mods
ก่อนขึ้น title screen:

- `SMAPI-latest.txt` หยุดที่บรรทัด `EnsureManifestInitialized() finished, elapsed = ...`
  (ไม่มี `Title menu ready` ตามมา)
- process ยังอยู่, audio thread ยังเล่น, แต่ **ทุก thread หลับ (`S`) CPU 0%**
- logcat ไม่มี exception/ANR

### สาเหตุ

1. `SMAPIActivity.OnCreate()` เรียก `Program.Main` ผ่าน reflection บน **Android UI thread**
   → `Program.cs:42` เรียก `MainThreadDispatcher.Initialize()` → `MainThreadDispatcher.MainThread`
   = UI thread
2. หลังย้าย game loop ไป dedicated thread, code บน game thread เช่น
   `AssetDataForImage.PatchImage` (`src/SMAPI/Framework/Content/AssetDataForImage.cs:43, 99, 169`)
   เช็ก `MainThreadDispatcher.IsOnBackgroundThread` → เห็นว่า game thread ≠ MainThread → true
3. → `MainThreadDispatcher.RunOnMainThread(...)` (`MainThreadDispatcher.cs:44`) ทำ:
   ```csharp
   var task = new Task(callback);
   AsyncTaskDispatcher.EnqueueMainThread(task, taskName);
   task.Wait();          // บล็อก game thread
   ```
4. queue `pendingMainThreadTasks` ถูก drain โดย `AsyncTaskDispatcher.OnGameUpdate`
   ผ่าน `GameUpdateDispatcher.Update` ใน `SCore.OnGameUpdating` ซึ่งรันบน **game thread
   เดียวกัน** → game thread รอตัวเอง → **deadlock**

จุดที่ค้างตรงกับบรรทัดถัดไปหลัง `EnsureManifestInitialized() finished` — ใน run ปกติ
บรรทัดถัดไปคือ `Content Patcher edited LooseSprites/Cursors` (SVE/CP patch รูปผ่าน
`PatchImage`); path `PatchImage(IRawTextureData)` (บรรทัด 43) ไม่มี log เตือน จึงไม่มีร่องรอยใน log

### การแก้

`src/SMAPI/Android/Threading/GameThreadAffinity.cs` (ใหม่, `[HarmonyPatch]` ถูก apply
โดย `AndroidBootstrap.PatchGame()` → `HarmonyInstance.PatchAll()` ก่อน `Game.Run()`):

```csharp
[HarmonyPatch]
internal static class GameThreadAffinity
{
    [HarmonyPrefix, HarmonyPatch(typeof(Game), "DoInitialize")]
    private static void PrefixDoInitialize() => BindAndLog();

    [HarmonyPrefix, HarmonyPatch(typeof(Game), "DoUpdate")]
    private static void PrefixDoUpdate() => BindAndLog();

    [HarmonyPrefix, HarmonyPatch(typeof(Game1), nameof(Game1.IsOnMainThread))]
    private static bool PrefixIsOnMainThread(ref bool __result)
    {
        __result = MainThreadDispatcher.IsOnMainThread;
        return false;
    }

    private static void BindAndLog()
    {
        if (!MainThreadDispatcher.BindCurrentThread())
            return;
        SCore.Instance?.SMAPIMonitor?.Log($"Android game thread bound: {MainThreadDispatcher.MainThreadId}.", LogLevel.Info);
    }
}
```

`src/SMAPI/Android/Threading/MainThreadDispatcher.cs`:

```csharp
private static Thread? mainThread;
private static int mainThreadId = -1;

internal static Thread MainThread => Volatile.Read(ref mainThread)!;
internal static int MainThreadId => Volatile.Read(ref mainThreadId);
internal static bool IsOnMainThread => Thread.CurrentThread.ManagedThreadId == Volatile.Read(ref mainThreadId);

internal static bool BindCurrentThread()
{
    Thread current = Thread.CurrentThread;
    int currentId = current.ManagedThreadId;
    if (Volatile.Read(ref mainThreadId) == currentId)
        return false;

    Volatile.Write(ref mainThread, current);
    Volatile.Write(ref mainThreadId, currentId);
    return true;
}

public static void RunOnMainThread(Action callback, string? taskName = null)
{
    // already on the main thread: running directly avoids waiting on a queue only this thread drains
    if (IsOnMainThread)
    {
        callback();
        return;
    }

    var task = new Task(callback);
    AsyncTaskDispatcher.EnqueueMainThread(task, taskName);
    task.Wait();
}
```

- **แหล่งเดียว**: bind เกิดขึ้นที่ `Game.DoInitialize` (ก่อน init) และ `Game.DoUpdate` prefix
  (ทุกเฟรม ถ้า thread เปลี่ยน) → ครอบ mod loader / content loader / game update ปกติ
  โดยไม่ต้องเรียกใน `GameUpdateDispatcher.Update` หรือ `SCore.Android.cs` อีก (เอาการเรียก
  แบบกระจายออกแล้ว)
- `Game1.IsOnMainThread()` patch ย้ายจาก launcher `RenderThreadTool` มาไว้ที่นี่ — ไม่มี patch ซ้ำ
- `MainThread`/`mainThreadId` ใช้ `Volatile.Read/Write` — กัน ARM64 memory visibility
  (background loader thread เช็ก `IsOnBackgroundThread` หลัง game thread bind); `mainThreadId = -1`
  ก่อน bind แรก → `IsOnMainThread` เป็น false ทุก thread (ไม่ throw) และ `Initialize()` เรียก
  `BindCurrentThread()`
- หลัง bind: `MainThreadDispatcher.IsOnMainThread` เป็น true บน game thread → `PatchImage`
  รันตรงบน game thread (ไม่ต้อง marshal) และ `RunOnMainThread` จาก game thread ไม่ deadlock
- งานจาก background thread ที่ marshal เข้ามาจะถูก drain ใน `GameUpdateDispatcher.Update`
  ตามเดิม (เช่น `taskOnMainThread` ของ Content Patcher/audio); `GameUpdateDispatcher`
  ใช้ `ConcurrentQueue` สำหรับ subscribe/unsubscribe จาก thread ใดก็ได้ และ catch exception
  ต่อ callback (log error แล้วทำ callback ถัดไปต่อ)
- `Program.Main` ยังเรียก `Initialize()` ตามเดิม (bind UI thread ไว้ก่อน game thread เริ่ม)
  แล้วถูก rebind เป็น game thread ตอน `Game.DoInitialize`
- ไฟล์ทั้งหมดเป็น Android-only (`src/SMAPI/Android/...`) → merge-friendly ไม่แตะไฟล์ upstream

---

## กฎสำหรับโค้ดใหม่ (thread identity)

1. **"main thread" ของ SMAPI = game loop thread** (thread ที่รัน `Game.Update`/`Draw`)
   ไม่ใช่ Android UI thread — อย่าผูก identity จาก `Program.Main` แล้วถือว่าถาวร
2. อย่า `task.Wait()` งานที่ถูก drain โดย `GameUpdateDispatcher` จาก thread ที่ drain เอง —
   เช็ก `IsOnMainThread` แล้วเรียกตรง หรือใช้ `Enqueue` แบบไม่ wait
3. งาน Android UI (`Window`, `Activity`, `Toast`) ต้องใช้ `RunOnUiThread` แยกจาก game thread
4. ถ้าเปลี่ยน thread model ใน launcher (`RenderOnUIThread`, `RenderThreadTool`) ให้ตรวจฝั่ง SMAPI
   ด้วยว่ามี static thread binding อื่นที่ยังชี้ไป UI thread (`MainThreadDispatcher`,
   `GameThreadAffinity`, `AsyncTaskDispatcher`)
5. `Game1.IsOnMainThread()` patch อยู่ที่ `GameThreadAffinity` (SMAPI) และใช้
   `MainThreadDispatcher.IsOnMainThread` ตัวเดียวกับที่ `PatchImage`/`RunOnMainThread` ใช้
   → ไม่มีสองแหล่งที่อาจ bind ไม่ตรงกัน (launcher ไม่ patch `Game1.IsOnMainThread` แล้ว)

---

## วิธีตรวจสอบ / reproduce บนเครื่อง

Marker ใน logcat (POCO F3, `abc.smapi.gameloader`, serial `2cd8cc45`):

```bash
adb logcat -d | grep -E "SMAPIActivity.OnCreate|RenderThreadTool|Title menu ready|Warning!! you are try to patchImage"
```

- `SMAPIActivity.OnCreate() RenderOnUIThread=False` — launcher ปิด UI-thread rendering
- `RenderThreadTool: Resume() before Run()` — launcher patch ทำงาน (launcher patch จุดเดียว)
- `[INFO SMAPI] Android game thread bound: 10.` — SMAPI `GameThreadAffinity` bind game thread
  (managed thread id; เปลี่ยนตาม process, พิมพ์ครั้งเดียวตอน bind/rebind)
- `Title menu ready: Load/New Game buttons are available.` — ผ่าน anchor ถัดไป (~12–16 วิหลัง Play Game;
  ครั้งแรกหลังติดตั้ง launcher ใหม่จะช้ากว่าเล็กน้อย)

 อาการ deadlock (จอขาว):
- `SMAPI-latest.txt` หยุดที่ `EnsureManifestInitialized() finished, elapsed = ...`
- เช็ก thread state (ทุก thread ต้อง `S`, CPU 0%):
  ```bash
  adb shell 'for t in /proc/$(pidof abc.smapi.gameloader)/task/*; do
      echo "$t $(sed "s/.*) //" $t/stat | cut -d" " -f1)"; done'
  adb shell 'top -b -n 1 -H -p $(pidof abc.smapi.gameloader) | head -20'
  ```
- game thread ใน logcat คือ `.NET Long Running` และ `TIME+` ใน top ไม่เพิ่มขึ้น
- อย่าพึ่ง `Console.WriteLine` จาก SMAPI อย่างเดียว — `PatchImage(IRawTextureData)` path
  ไม่มี warning log และ stdout อาจยังไม่ flush ตอนค้าง

ทดสอบ UI/flow: ใช้ mobile-mcp (`mobile_take_screenshot`,
`mobile_click_on_screen_at_coordinates`) ตามกฎ `AGENTS.md` — title screen → Load →
save list → โหลด save → world เรนเดอร์

---

## ผลทดสอบ (2026-12-20, POCO F3 Android 13 arm64)

- **ANR**: freeze game thread 8 วินาที + touch spam ทุก 0.2 วิ → 64 delivered touch events,
  ไม่มี ANR (ไม่มี dropbox ANR / `is unresponsive`) — `performance.md` §13
- **จอขาว**: ก่อนแก้ ค้างที่ `EnsureManifestInitialized() finished` (22:49:47) ทุก thread หลับ
  CPU 0%, screenshot ขาว จนต้อง force-stop
- **หลังแก้** (launcher Dev build `RenderOnUIThread=false` + SMAPI build ที่มี `GameThreadAffinity`):
  - `RenderOnUIThread=False`, `RenderThreadTool: Resume() before Run()`,
    `Android game thread bound: 10.` (printed once)
  - `Loaded 10 mods`, `Title menu ready` ~27 วิหลัง Play Game (ครั้งแรกหลังติดตั้ง launcher ใหม่)
  - title screen แสดงถูกต้อง (screenshot), กด Load → save list → โหลด save `LuckyBig` →
    farmhouse เรนเดอร์ปกติ
  - SMAPI log ยังมี warning เดิมเรื่อง skipped mod (`Overgrown Fairy Fences` ไม่มี
    `PeacefulEnd.AlternativeTextures`) — ไม่มี error/exception ใหม่จาก SMAPI และไม่มี
    `Warning!! you are try to patchImage` ใน logcat

---

## Known pitfalls / หมายเหตุ

- **อย่ากลับไปรัน game loop บน UI thread** เพื่อความง่าย — ANR จะกลับมาทันที เพราะ
  frame โหลด asset ยาวเกิน 5 วิได้ง่าย; ให้ optimize frame แทน
- **`MainThreadDispatcher.MainThread` ช่วงแรก** (ก่อน `Game.DoInitialize`) ยังเป็น UI thread
  โดยตั้งใจ — mod init/early hooks บางตัวรันบน UI thread ตอน `OnCreate`
- **Thread id ที่ bind เป็น managed id** (ไม่ใช่ OS tid) — ใช้เทียบใน `Game1.IsOnMainThread()`;
  OS tid ดูจาก logcat (`pid tid` ในบรรทัด log)
- **launcher ใหม่ (ไม่มี `Game1.IsOnMainThread` patch) ต้องคู่กับ SMAPI ที่มี
  `GameThreadAffinity`** — ถ้าใช้ SMAPI เก่าจะจอดำ/ไม่วาด UI; ฝั่งกลับกัน launcher เก่า +
  SMAPI ใหม่ยังทำงานได้ (patch ซ้ำแต่ bind thread เดียวกัน)
- **binding อยู่ใน `Game.DoInitialize`/`Game.DoUpdate` prefix แล้ว** — ไม่ต้องเรียก
  `BindCurrentThread()` ใน update handler แยก (mod loader/content loader ถูกครอบผ่าน DoUpdate)
- **bugs ที่เห็นว่าเป็น SMAPI แต่จริง ๆ เป็น thread identity**: log หยุดเงียบ ๆ หลังโหลด mods,
  UI thread ว่าง, game thread `S` — ให้เช็ก `MainThreadDispatcher` binding ก่อน
- **`InputGateTool` / `NotTouchable`** อย่าใส่กลับ ยกเว้นพบ ANR ใหม่จาก UI thread จริง ๆ
  (พิสูจน์ด้วยการ freeze + touch spam)

---

## References

- `../SMAPI-Android-Launcher/Launcher/docs/performance.md` §13 — ANR audit + render thread
- commit `f625d35` (launcher) — `perf(game): run game loop on dedicated render thread`
- commit `b25d9b2` (launcher) — `refactor(game): remove input gate now that game loop runs off UI thread`
- commit `420f15d` (launcher) — `fix(launcher): gate touch input while game is loading to avoid ANR`
  (InputGateTool; ถูกลบใน `b25d9b2`)
- `src/SMAPI/Android/Threading/GameThreadAffinity.cs` — bind game thread + `Game1.IsOnMainThread`
- `src/SMAPI/Android/Threading/MainThreadDispatcher.cs`, `GameUpdateDispatcher.cs`,
  `AsyncTaskDispatcher.cs`
- `src/SMAPI/Framework/Content/AssetDataForImage.cs` — `PatchImage` thread marshaling
- `docs/android-content-load-performance.md` — asset load perf + `PatchImage` main-thread cost

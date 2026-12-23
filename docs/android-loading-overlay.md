# Android — Mod loading overlay

อัปเดต: 2026-12-22
ไฟล์ที่เกี่ยวข้อง:
`src/SMAPI/Android/UI/LoadingOverlay.cs`,
`src/SMAPI/Android/UI/LoadingOverlayRenderer.cs`,
`src/SMAPI/Android/UI/TitleMenuLogButton.cs`,
`src/SMAPI/Android/UI/LogViewerInputPatch.cs`,
`src/SMAPI/Android/Commands/OpenConsoleCommand.cs`,
`src/SMAPI/Android/Loading/ModLoadCoordinator.cs`,
`src/SMAPI/Android/Audio/AndroidAudioCueManager.cs`,
`src/SMAPI/Android/UI/VersionOverlay.cs` (วาดปุ่ม + ตัวเรียก hide)

หน้า overlay ที่โชว์ตอนเกมเริ่มโหลด mod (แทนที่จอดำ + log text แบบเดิม) — modern dark theme
มี progress card + stepper + live log console และค่อย ๆ fade out ตอน title พร้อม

---

## สิ่งที่แสดง

- **Header (compact single line)**: `SMAPI` + `v{ApiVersionForAndroid}-{CommitLabel} · Stardew Valley {GameVersion} · Android`, status pill (`LOADING` / `READY`) — ไม่มี logo icon
- **Status card (แถวเดียว)**
  - Stage ใหญ่ + counter (เมื่อมี) + detail inline (ชื่อ mod ปัจจุบัน / audio / hint) + stats text ชิดขวา
    (`Mods x/y · Packs n · Warnings n · Errors n`) — ทั้งหมดอยู่ในแถวเดียว
  - Progress bar: determinate เมื่อรู้จำนวน, indeterminate shimmer เมื่อไม่รู้ (ไม่มี stepper/pills แล้ว)
  - Error callout (`Latest error · source: message`) เมื่อมี Error/Critical — แสดงเพิ่มใต้ bar
- **Live log console**: พื้นที่ log เป็น flat panel เดียว (ไม่มี header/footer/grid border), log ท้ายสุดเท่าที่พอดี,
  wrap แบบ hanging indent, parse prefix `[HH:mm:ss LEVEL source]` → เวลา (จาง) / level tag สี / source / message;
  continuation lines (เช่น stack trace) indent ตาม level; แถว Warn/Error/Alert มี tint + แถบ accent ซ้าย
- **Minimal chrome**: การ์ด/panel ใช้ fill เรียบ ๆ ไม่มีเส้นขอบ (borderless) — มีแค่ compact status card + log panel
- **Scale**: `ui = clamp(min(height/720, width/1280), 0.85, 3)` — ตัวหนังสือ/log ใหญ่พออ่านบนมือถือ

---

## Title-screen log button (viewer)

- ปุ่ม pixel-art 27×25 (กรอบไม้ + กระดาษ + ไอคอน 3 เส้นสีชมพู) สไตล์เดียวกับปุ่มเปลี่ยนภาษา/Help
  วางอยู่ **เหนือปุ่มเปลี่ยนภาษา** มุมขวาล่างของ title screen (วาดจาก palette/extract ของ `TitleButtons` texture;
  hover = tint สว่างขึ้น) วาดใน `VersionOverlay.RenderBuildInfo` (RenderSteps.Menu) โดยยึด `TitleMenu.languageButton.bounds`
- `TitleMenuLogButton` (Harmony patch):
  - `receiveLeftClick` prefix: ถ้า viewer เปิดอยู่ → swallow click (ปิดผ่านปุ่ม close เท่านั้น);
    ถ้าคลิกในปุ่ม → `LoadingOverlay.OpenLogViewer()` + playSound("newArtifact") แล้ว swallow
  - `releaseLeftClick` prefix: swallow ระหว่าง viewer เปิด/กำลัง fade (กันไปโดนปุ่มอื่นข้างใต้)
- Viewer mode (`LoadingPhase.Viewing`): header pill = `LOG` + ปุ่ม close (วงกลม X ขวาบน),
  stage = `SMAPI Log`, detail = `Tap the close button to close`, ซ่อน progress bar, log อ่านจาก
  `ErrorLogs/SMAPI-latest.txt` (tail 512 บรรทัด), ปิดด้วยปุ่ม close ขวาบนเท่านั้น (fade-out);
  เปิดด้วย fade-in เหมือน overlay ปกติ
- `LogViewerInputPatch` (`Game1._update` prefix): กลืน click ระหว่าง viewer เปิด (กันเมนู/เกมข้างใต้ตอบสนอง)
  และปิด viewer เมื่อกดปุ่ม close เท่านั้น — ใช้ได้ทั้ง title screen และตอนเล่นเกม
- Console command `openconsole`: เปิด viewer ได้จากทุกที่ (เช่นผ่าน Adb Bridge `.\scripts\smapi-adb.ps1 openconsole`)

---

## Data sources (ไม่แตะ upstream)

| ข้อมูล | แหล่ง |
|---|---|
| Mod progress | `ModLoadCoordinator.TotalMods` / `TotalContentPacks` / `EnteredMods` / `CurrentModName` — capture จาก `SCore.Instance.GetModRegistry().GetAll()` ครั้งแรกที่ `StartModEntry` ถูกเรียก (หลัง `AreAllModsLoaded = true`) |
| Content progress | `ContentLoadCoordinator.State` |
| Audio cue progress | `AndroidAudioCueManager.SettledCueCount` / `TotalCueCount` / `IsLoadingCues` (ใช้ `Volatile.Read` กับ field เดิม) |
| Log | `Monitor.RegisterOnLogImpl` → `LoadingOverlay.AppendLogLine` |
| Hide | `VersionOverlay` (`Title intro started` / `Title menu ready`) + `AndroidAudioCueManager` — ref-count เดิม |

`ModLoadCoordinator.ShowLogOverlay()` / `HideLogOverlay()` ยังเป็น API เดิม (callers ไม่เปลี่ยน)
และรีเซ็ต progress counters เมื่อเริ่ม session ใหม่

---

## Lifecycle / fade

- `LoadingOverlay.Show()`: ref-count +1; ครั้งแรก (0→1) โหลด `Fonts\SmallFont` ผ่าน content manager ของเกม
  และ register `SGameRunner.RegisterOnDraw` ครั้งเดียว, เคลียร์ log buffer, reset counters
- Fade-in ~260 ms (ease-out cubic) + content slide/scale เบา ๆ (0.975→1, เลื่อนขึ้น 18px) — ใช้ทั้งตอน
  startup และตอนกดปุ่ม log viewer (`OpenLogViewer`)
- `LoadingOverlay.Hide()`: ref-count -1; เมื่อถึง 0 → unsubscribe log callback แล้วเริ่ม fade-out (~320 ms smoothstep)
  + content scale/เลื่อนขึ้นเบา ๆ; วาด backdrop แบบ alpha ทับ title screen แทนการ clear ดำ;
  `Show()` ระหว่าง fade จะยกเลิก fade (ย้อนกลับจาก alpha ปัจจุบัน)
- เมื่อ fade จบ: `isVisible = false`, เคลียร์ ring buffer
- Draw ครอบ try/catch — ถ้า renderer พังจะ log ครั้งเดียวแล้ว fallback เป็น plain text แบบเดิม
  (ไม่ทำให้ startup ค้าง)

---

## Performance

- Ring buffer 512 บรรทัด (ไม่โตไม่จำกัดแบบของเดิม)
- ไม่มี allocation ใน steady-state: snapshot เป็น struct, copy tail เฉพาะตอน `logVersion` เปลี่ยน,
  wrap เฉพาะบรรทัดท้ายที่พอดี panel และ cache layout keyed ด้วย `(logVersion, width, maxRows, scale)`
- Texture สร้างครั้งเดียวบน draw thread (1x1 pixel, 9-slice rounded card/pill, dot, gradient 1×height)
  — ไม่มี asset ใหม่ เพิ่มแค่ `Fonts\SmallFont` ที่โหลดอยู่แล้ว
- ไม่ `GraphicsDevice.Clear`; วาด gradient backdrop 1 quad + การ์ด + text (ไม่กระทบเวลาโหลด)

---

## ข้อควรระวัง

- ห้ามใส่ `#if SMAPI_FOR_ANDROID` ครอบไฟล์ใน `src/SMAPI/Android/UI/` (ทั้ง repo compile ไฟล์ใน
  `Android/` ทุก config — ไฟล์ Fork ต้อง compile ผ่าน desktop build ด้วย)
- `Monitor` ใน `LoadingOverlay.cs` หมายถึง `StardewModdingAPI.Framework.Monitor` (อย่า `using System.Threading`)
- Hide condition ยังอยู่ที่ `VersionOverlay` — อย่าย้ายมาไว้ใน overlay

# KingPaswel v3.7.0

โปรแกรมปรับแต่งและมอนิเตอร์ประสิทธิภาพ Windows แบบ `.NET 8 WPF` ในธีม **Royal Obsidian & Amber Gold** พร้อมสวิตช์เปิด-ปิดจริงทุกหัวข้อ และระบบสำรองค่าเดิมก่อนแก้ไข

## ดาวน์โหลด (Releases)
ไปที่แท็บ **Releases** ทางด้านขวาของ GitHub แล้วเลือกดาวน์โหลดไฟล์ที่ต้องการ:
- **`KingPaswel-win-x64-standalone.exe`** — ไฟล์เดียวเปิดใช้งานได้ทันที (ไม่ต้องติดตั้ง .NET เพิ่ม)
- **`KingPaswel-win-x64.exe`** — ไฟล์ขนาดเล็ก ~0.44 MB (ต้องมี .NET 8 Desktop Runtime บนเครื่อง)
- **`SHA256SUMS.txt`** — ค่าเช็กซัมสำหรับตรวจสอบความสมบูรณ์ของไฟล์

> แนะนำให้คลิกขวาแล้วเลือก **Run as Administrator** เมื่อต้องการกด `Apply selected` สำหรับการตั้งค่าระดับ `HKLM`, `powercfg`, `netsh`, และ `bcdedit`

## ฟีเจอร์หลัก
- **Dashboard** — มอนิเตอร์ `CPU`, `RAM`, `GPU`, `STORAGE`, `NETWORK` แบบเรียลไทม์, เกจเรดาร์ 4 ส่วน, กราฟ 60 วินาที, รายการโปรเซสที่ใช้ CPU สูงสุด และปุ่ม **`QUICK BOOST`** (แจ้งเตือนและสร้าง **System Restore Point** ให้อัตโนมัติก่อนปรับค่าทั้งหมด)
- **CPU / Mouse & Keyboard / Network / Net Tweak / Windows** — สวิตช์เปิด-ปิดจริง, ช่องค้นหา, `Select all` / `Clear all`, กล่อง `INSPECTOR` แสดงรายละเอียด, ตัวเลือก `Create restore point` และ `Restore defaults`
- **NVIDIA** — สลับโปรไฟล์ `KINGPASWEL D/E rBAR1–2`
- **AMD Radeon** — ตรวจจับ Slot รีจิสทรีการ์ดจอ AMD อัตโนมัติ, โปรไฟล์ `Esports` / `Balanced`, `ULPS`, `Deep Sleep`, `Anti-Lag`, `ShaderCache`, `MPO Fix`, `HAGS`, `TdrDelay`
- **Power Plan** — สลับแผนพลังงาน `KINGPASWEL` / `KINGPASWEL Low`
- **Timer Resolution** — เรียก `NtSetTimerResolution` ปรับเป็น `0.5 ms` ได้จริงขณะเปิดโปรแกรม
- **Cleanup & Memory** — สแกนและล้างไฟล์ขยะ 7 หมวด (Temp, Crash dumps, Windows Logs, Thumbnail cache, Recycle Bin, Game/AMD Shader Cache, Browser Cache) + ปุ่มคืนแรม
- **Live Ping & Packet Loss Graph (v3.7.0)** — กราฟวัด `Ping` / `Jitter` / `Packet Loss` แบบต่อเนื่องพร้อมจุดเตือน **Lag Spike** และเทียบเส้น **`1.1.1.1`** เพื่อแยกอาการกระตุกจากเน็ตบ้าน/Wi-Fi หรือจากเซิร์ฟเวอร์ FiveM (อยู่ในหน้า `FiveM Manager` → แท็บ `Server Ping`)
- **Scheduled Auto-Clean & Low Disk Alert (v3.7.0)** — ตั้งรอบล้าง `Temp` / `Crash dumps` / `Thumbnails` อัตโนมัติ (3/7/14/30 วัน หรือแค่แจ้งเตือน) และแจ้งเตือนผ่าน System Tray เมื่อไดรฟ์ `C:` ต่ำกว่าเกณฑ์ (5/10/15/20 GB)
- **Game Mode & Latency (v3.6.0)** — ครบ 3 แท็บ:
  - **Per-Game Auto Profile Switcher** — ตั้งโปรไฟล์แยกเกม (FiveM / Valorant / CS2 / GTA V / PUBG หรือเพิ่มเอง) เปิดเกมแล้วปรับ Priority + No Core 0 + Timer `0.5 ms` + HighPerf Plan + ปิดแอพเบื้องหลังอัตโนมัติ และคืนค่าเดิมเมื่อปิดเกม
  - **Process Killer / Game Mode Freeze** — ปิดแอพกิน RAM เบื้องหลังก่อนเล่นเกม (ปลอดภัย ไม่แตะโปรเซสระบบ/Anti-Cheat) พร้อมปุ่ม **Relaunch** เปิดกลับหลังเล่นจบ
  - **Drivers & USB/Audio Latency Checker** — ตรวจสอบเวอร์ชันไดรเวอร์ `GPU`/`LAN`/`Audio`/`USB`, สวิตช์ปิด **USB Selective Suspend**, สวิตช์ **MMCSS Audio Low-Latency**, และ **USB Polling Rate Tester (Hz)** แบบเรียลไทม์
- **Auto Run on Windows Startup + Restore Timer 0.5 ms** — รันพร้อม Windows แบบเงียบลง System Tray (`--minimized` ผ่าน Task Scheduler High Privileges) และคืนค่า Timer `0.5 ms` อัตโนมัติหลังรีสตาร์ตเครื่อง
- **System Log (Live Per-Item)** — แสดง Log ครบทุกตัวแบบเรียลไทม์ทั้งตอนเปิดโปรแกรม, กด `Apply selected`, `One-Click Profiles`, และ `QUICK BOOST` (สลับมาหน้า Log ให้อัตโนมัติ) พร้อมป้ายสี `OK` / `ON` / `SKIP` / `FAIL` / `DNS` / `RAM`, ช่องค้นหา, ตัวกรองหมวด และปุ่ม `Copy` / `Export .txt`
- **Interactive UI** — แสงสปอตไลต์ตามเมาส์, เอฟเฟกต์ Hover Lift & Glow ทุกการ์ด และเสียงคลิกนุ่ม ๆ เปิด/ปิดได้จากปุ่มลำโพงมุมขวาบน
- **Run as Administrator ในตัว** — กดที่ป้าย `USER • READY` / `ADMIN ↗` มุมซ้ายล่างเพื่อเปิดโปรแกรมใหม่ด้วยสิทธิ์ Admin ทันที
- **Apply Counter & Warning Banner** — แสดงจำนวนรายการที่ยังไม่บันทึกทั้งบนปุ่ม `Apply selected (N)` และแถบเตือนสีทองอำพัน
- **Real-Time GPU Telemetry** — อ่าน `% GPU` และ `VRAM` จริงผ่าน Windows PDH GPU Engine Counter (รองรับ AMD, Intel, NVIDIA และอุณหภูมิผ่าน `nvidia-smi` หากมี)
- **In-App Auto Updater** — ปุ่ม `CHECK UPDATE` มุมขวาบน เชื่อมต่อ GitHub Releases (`Gxy067/KingPaswelV6`) เช็กและดาวน์โหลดเวอร์ชันใหม่ได้ในตัว
- **One-Click Profiles** — ปุ่มโหมดสำเร็จรูป `ESPORTS` / `BALANCED` / `SAFE RESET` บนหน้า `Dashboard` รวมค่า CPU + Power + Timer + GPU + Network ไว้คลิกเดียว
- **DNS Switcher & Ping Tester** — ในหน้า `Network` สลับ DNS ไว (`Cloudflare 1.1.1.1`, `Google 8.8.8.8`, `Quad9 9.9.9.9`, `DHCP`), วัด `Ping` / `Jitter` / `Loss%` และกด `Flush DNS`
- **System Tray Background Mode** — ย่อลงถาดระบบคงค่า `Timer Resolution 0.5 ms` ทำงานเบื้องหลังตอนเล่นเกมได้ พร้อมเมนูคลิกขวา `Open` / `Boost RAM` / `Timer 0.5 ms` / `Auto Game Booster` / `Exit`
- **Game Process Booster** — ตรวจจับ FiveM, Valorant, CS2, GTA V, PUBG, Apex ฯลฯ ตั้ง `High Priority` + Auto RAM Trim อัตโนมัติตอนเข้าเกม
- **Startup Apps & Services Manager** — หน้าจัดการโปรแกรมเปิดพร้อมเครื่อง (`StartupApproved\Run`) และเซอร์วิสเบื้องหลังที่ไม่จำเป็นด้วยสวิตช์เปิด-ปิดจริง
- **RESTART / RISKY Badges** — ป้ายเตือนเล็ก ๆ บนการ์ดที่ต้องรีสตาร์ตเครื่องหรือมีผลต่อความปลอดภัย
- **Export / Import Preset (`.json`)** — ส่งออกและนำเข้าชุดการตั้งค่าของตัวเองเพื่อเก็บสำรองหรือแชร์ให้เพื่อน
- **Theme Accent Picker & TH/EN** — เลือกสีธีมสด ๆ ได้ 4 สี (`Amber Gold`, `AMD Red`, `NVIDIA Green`, `Cyber Blue`) พร้อมสลับภาษาไทย/อังกฤษได้ทันที
- **FiveM Manager (ครบ 3 แท็บ)**
  - **Affinity & Priority** — จัดการคอร์ CPU (`All Cores`, `No Core 0`, `Physical / Even`, `Odd Threads`, `First/Last Half` หรือคลิกทีละคอร์), เลือก Priority (`Idle` → `High` / `RealTime`), ตั้ง `Auto-Apply` และบันทึก `IFEO PerfOptions` ถาวร
  - **Cache & Graphics** — ล้าง `cache` (ข้าม `data\cache\game` อัตโนมัติ), `server-cache`, `server-cache-priv`, `nui-storage` แบบแยกหมวด + สลับพรีเซ็ตกราฟิก `gta5_settings.xml` (`FPS Max` / `Balanced` / `Sharp RP`) พร้อมสำรองและคืนค่าไฟล์เดิม
  - **Server Ping Checker** — บันทึก IP เซิร์ฟที่เล่นประจำไว้เช็ก `Ping` / `Jitter` / `Loss%` ก่อนเข้าเมือง
- **Custom Embedded Typography & Thai Font Picker** — ตั้งฟอนต์ **`Prompt`** เป็นค่าเริ่มต้น พร้อมสลับฟอนต์ไทยได้สด ๆ 4 แบบในหน้า `Settings` (`Prompt`, `Chakra Petch`, `Mitr`, `IBM Plex Sans Thai`) คู่กับ `JetBrains Mono` สำหรับตัวเลข Telemetry
- **ISLC / Standby List Cleaner (Auto Purge)** — ล้าง Standby Memory List ของ Windows อัตโนมัติเมื่อ RAM ว่างต่ำกว่าเกณฑ์ (`1/2/4/6 GB`) ช่วยลด Micro-stutter ใน FiveM และเกม Open-World
- **Multi-DNS Race (`Cloudflare` / `Google` / `Quad9` / `OpenDNS`)** — กดปุ่มเดียวแข่ง Ping พร้อมกัน 4 เจ้าและแนะนำ/สลับไปตัวที่เร็วที่สุดให้อัตโนมัติ
- **Windows Update & Microsoft Store Quick Pause** — สวิตช์พักอัปเดตชั่วคราว 7 วันและปิดอัปเดต Store อัตโนมัติตอนเล่นเกม
- **Backup & Restore Point Manager** — แท็บที่ 2 ในหน้า `Cleanup & Backup` ดู/กู้คืน/ลบรายการใน `backup.json`, จัดการไฟล์สำเนา `backups/*.json`, ดูขนาด Shadow Storage บนไดรฟ์ C:, สร้าง/ลบ System Restore Points เก่าเพื่อคืนพื้นที่ และเปิด `rstrui.exe` ได้ทันที
- **Glass Mode & Custom Background** — ในหน้า `Settings` เปิดโหมดโปร่งใส/เบลอพื้นหลังหน้าต่าง (`Blur` / `Acrylic` พร้อมปรับความทึบ) หรือใส่ภาพพื้นหลังส่วนตัวพร้อมปรับความชัด/ความเบลอ/โหมดขยายได้สด ๆ
- **GPU & NIC Interrupt Affinity Tool** — แท็บที่ 3 ในหน้า `Startup, Services & IRQ` ดูและย้าย IRQ ของการ์ดจอ / การ์ดแลนออกจาก `Core 0` พร้อมสวิตช์ `MSI Mode` เพื่อลด frametime spike
- **CPU / GPU Temperature & Throttle Monitor** — แสดงอุณหภูมิจริง (`°C`), คล็อกจริง (PDH `% Processor Performance`) และป้ายแจ้งเตือน `TEMP OK` / `WARM` / `HOT` / `⚠ THROTTLE` บนหน้า `Dashboard`
- **Before / After Quick Benchmark** — แท็บที่ 3 ในหน้า `Cleanup & Backup` (และปุ่ม `BENCH` บน Dashboard) กดวัด `RAM ว่าง`, `Timer Jitter`, `DNS Ping (1.1.1.1)` และจำนวนโปรเซสเบื้องหลัง เก็บเทียบก่อนและหลังปรับทวีคชัดเจน
- **Smart Diagnose & Health Score (0–100) + Fix All** — ปุ่ม `DIAGNOSE` บน Dashboard วิเคราะห์ทั้งเครื่อง 9 มิติ (`Power Plan`, `Timer`, `RAM/Standby`, `พื้นที่ C:`, `อุณหภูมิ/Throttle`, `IRQ บน Core 0`, `DNS Race`, `Startup Apps`, `Restore Points`) เรียงตามตัวการที่กระทบมากที่สุด พร้อมปุ่ม `Fix All Recommended`
- **Disk Space Analyzer (Large Files & Folders)** — แท็บ `Disk Analyzer` ในหน้า `Cleanup & Maintenance` สแกนหาโฟลเดอร์และไฟล์ขนาดใหญ่ `>= 50 MB` บนไดรฟ์ `C:` หรือไดรฟ์อื่น พร้อมปุ่มเปิดใน Explorer และลบลงถังขยะอย่างปลอดภัย (ล็อกโฟลเดอร์ระบบสำคัญอัตโนมัติ)
- **Windows Bloatware (UWP) Debloater** — แท็บ `Debloater (UWP)` ในหน้า `Cleanup & Maintenance` สแกนแอพติดเครื่องที่ไม่จำเป็น (Cortana, Bing News, Weather, Clipchamp, Solitaire, Xbox Game Bar ฯลฯ) พร้อมสวิตช์ถอน/ติดตั้งกลับ และปุ่ม `ถอนตัวแนะนำ (Safe)`
- **Forced Admin & Always-On System Tray** — บังคับเปิดด้วยสิทธิ์ **Administrator** (`requireAdministrator` ใน `app.manifest`), แสดงไอคอนมงกุฎ KingPaswel ใน System Tray ตลอดเวลา, กด `X` ย่อลงทำงานเบื้องหลังได้ทันที (ปิดเปิดได้ใน `Settings`), และป้องกันเปิดโปรแกรมซ้อนด้วย Single-Instance Guard
- **Spec & Support Report Exporter (`.txt` / `.html` / Discord)** — แท็บ `Repair & Report` และปุ่ม `Export Report` ในหน้า `Smart Diagnose` ส่งออกสเปกเครื่อง, เวอร์ชัน BIOS/ไดรเวอร์ GPU & LAN, คะแนนสุขภาพเครื่อง และทวีคที่เปิดอยู่เป็นรายงานพร้อมส่งทีมงาน
- **System Health Quick Repair** — รวมปุ่มซ่อมระบบด่วนพร้อมคอนโซลแสดงผลสด (`SFC /scannow`, `DISM /RestoreHealth`, `Network Stack Reset`, `Flush DNS & Renew IP`, `Restart Windows Explorer`)
- **Full TH / EN Localization** — สลับภาษาไทย/อังกฤษครบทุกหน้าหลัก (`Dashboard`, `Smart Diagnose`, `Cleanup & Maintenance`, `Disk Analyzer`, `Debloater`, `Repair & Report`, `Startup/Services/IRQ`, `FiveM`, `Settings`, `Log`)
- **Power Plan Export / Import (`.pow`)** — ในหน้า `Power Plan` จัดการแผนพลังงาน Windows พร้อมปุ่ม `เปิดใช้งาน`, `ส่งออก .pow`, `นำเข้า .pow` และ `ลบ` แผนที่ไม่ได้ใช้งาน
- **Theme-Synced Dashboard Fix** — แก้ไขสีหัวข้อ **`STORAGE`** และกราฟ **`PERFORMANCE MONITOR`** ให้เปลี่ยนตามสีธีมที่เลือกทันทีตั้งแต่เปิดโปรแกรม
- **Native Zero-Download CPU / GPU Temp** — อ่านอุณหภูมิการ์ดจอ **AMD Radeon** (`atiadlxx.dll`: Overdrive5 / ADL2 PMLog), **NVIDIA GeForce** (`nvapi64.dll` + `nvidia-smi` fallback) และ **CPU** (Windows PDH `High Precision Temperature` + `Throttle Reasons`) โดย **ไม่ต้องลงโปรแกรมเสริม** และไม่ใช้ `WinRing0` (ปลอดภัยจาก Defender / Anti-Cheat)
- **Interactive Animated Radar HUD** — ชี้เมาส์ที่ส่วน `CPU` / `MEMORY` / `GPU` / `STORAGE` บนเกจเรดาร์หน้า `Dashboard` เพื่อสลับแสดงตัวเลข ชื่อหมวด และรายละเอียดกลางวงกลมพร้อมอนิเมชันลื่นๆ (ตัวเลขไล่ค่า, ป๊อปสเกล, เฟด, ไฮไลต์เสี้ยววงกลม)
- **Embedded CPU Temp Sensor (`LibreHardwareMonitorLib 0.9.6` + PawnIO)** — ฝังตัวอ่านอุณหภูมิ **CPU Package / Core** ไว้ในตัวโปรแกรมโดยตรง แสดง **`● CPU XX°C · ● GPU YY°C`** ตรงกลางวงล้อเรดาร์ทันที (พร้อมสวิตช์เปิด-ปิดในหน้า `Settings` เพื่อปิดตอนเล่นเกมที่ใช้ Anti-Cheat เข้ม)
- **QUICK BOOST MAX (One-Click Apply All Best Tweaks)** — กดปุ่ม **`QUICK BOOST`** / **`บูสต์ด่วน`** ปุ่มเดียวจะใช้ค่าที่ปลอดภัยและแรงที่สุดทั้งหมดอัตโนมัติ (`CPU`, `Mouse & Keyboard`, `Network`, `Net Tweak`, `Windows`, `Timer 0.5 ms`, `KINGPASWEL Max Performance Power Plan`, `AMD Esports` / `NVIDIA` ตามการ์ดจอจริง) พร้อมแข่งสลับ **DNS เร็วสุด**, Boost เกมที่เปิดอยู่ และล้าง **RAM + Standby List** (ข้ามค่า `RISKY` ทั้งหมด และสำรองค่าเดิมลง `backup.json` ให้อัตโนมัติ)

## วิธีสร้าง Release อัตโนมัติบน GitHub Actions
มีไฟล์ workflow พร้อมใช้งานอยู่ที่ [`.github/workflows/release.yml`](.github/workflows/release.yml)

1. **แบบ Push Tag (อัตโนมัติ):**
   ```powershell
   git tag v2.0.0
   git push origin v2.0.0
   ```
2. **แบบกดรันเองในเว็บ GitHub:**
   ไปที่แท็บ **Actions** → เลือก **`Build & Release KingPaswel`** → กด **Run workflow** → ใส่เลขเวอร์ชันเช่น `v2.0.0`

## คอมไพล์จากซอร์สโค้ด
```powershell
dotnet publish KingPaswel.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

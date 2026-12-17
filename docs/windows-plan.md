# แผนทำ Steady Laser สำหรับ Windows

เขียนเมื่อ 17 ธ.ค. 2026 อิงจากโค้ด macOS เวอร์ชัน 1.2

**สถานะ 17 ธ.ค. 2026:** เฟส 1 เสร็จแล้ว (`windows/SteadyLaser.Core`, test 105 ตัวผ่านบน Mac) โปรแกรมทดสอบของเฟส 0 เขียนและ build แล้ว (`windows/SteadyLaser.Probe`) รอผลจากเครื่อง Windows จริง วิธีรันอยู่ใน [windows/README.md](../windows/README.md)

## เป้าหมาย

รุ่นแรกบน Windows ทำได้เท่า macOS 1.2: เลเซอร์ / สปอตไลต์ / เลเซอร์จริงของรีโมต, 4 โหมด, คุยกับ dongle ของ Norwii, ซ่อนเคอร์เซอร์, หน้าตั้งค่าพร้อมตัวอย่าง และเปิดอัตโนมัติตอนเข้าเครื่อง

- รองรับ Windows 11 และ Windows 10 22H2 ทั้ง x64 และ ARM64
- ไม่แตะโค้ด Swift เดิม
- ยังไม่ทำในรุ่นแรก: ลง Microsoft Store, อัปเดตตัวเอง

## ข้อสรุปหลัก

**เขียนใหม่ด้วย C# (.NET 10) และ WPF ในโฟลเดอร์ `windows/` ของ repo เดิม**

- โค้ด Swift ราว 3,700 บรรทัด ส่วนใหญ่ผูกกับ AppKit, SwiftUI, Core Animation และ IOKit ซึ่งไม่มีบน Windows ส่วนที่เป็น logic ล้วนมีประมาณหนึ่งในสี่ การใช้ Swift บน Windows จึงประหยัดได้น้อย แต่ต้องแบกเครื่องมือที่คนใช้น้อยกว่า
- C# เรียก Win32, HID และ Direct2D ได้ตรง และ WPF ทำหน้าตั้งค่าได้เร็ว
- .NET 10 เป็นรุ่น LTS ดูแลถึง [14 พ.ย. 2028](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) และ Mac เครื่องนี้มี SDK 10.0.400 แล้ว จึงเขียนและรัน test ของส่วน logic บน Mac ได้เลย
- ข้อเสีย: ไฟล์แอปใหญ่กว่าฝั่ง Mac มาก เพราะต้องแนบ .NET ไปด้วย โปรแกรมทดสอบซึ่งใช้ชุดเดียวกันได้ .exe ไฟล์เดียวราว 62 MB (x64)

```
windows/
  SteadyLaser.Core/        logic ล้วน ไม่พึ่ง Windows (รัน test บน Mac ได้)
  SteadyLaser.Core.Tests/  test ที่ย้ายมาจาก Tests/SteadyLaserTests
  SteadyLaser.Probe/       โปรแกรมทดสอบของเฟส 0
  SteadyLaser.App/         WPF, overlay, HID, tray (ยังไม่เริ่ม)
```

## ส่วนไหนย้ายได้ ส่วนไหนเขียนใหม่

| macOS | Windows | งาน |
|---|---|---|
| `OneEuroFilter`, `DongleProtocol`, `DongleCursor`, `ButtonGate` | Core | แปลตรงๆ พร้อม test |
| จังหวะกด / กดค้าง / กด 2 ครั้ง และการเฟดใน `LaserController` | Core | แปลตรงๆ แยกออกจากการวาด |
| การกดค้างผ่าน dongle ใน `AppDelegate` (ตัดเมื่อเงียบ 2 วินาที, รอปล่อยก่อนเปลี่ยนโหมด) | Core | ดึงออกมาเป็น state machine ที่ test ได้ |
| ค่าตั้งใน `Settings` (UserDefaults) | Core + ไฟล์ JSON ใน `%APPDATA%\SteadyLaser` | ใช้ชื่อค่าและค่าเริ่มต้นเดิม |
| `LaserRenderer` (CALayer) | Direct2D บน DirectComposition (ผ่าน [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows)) | เขียนใหม่ GPU วาดใหม่ทุกเฟรม เฉพาะจอที่เลเซอร์อยู่และเฉพาะตอนที่ขยับ |
| `OverlayWindow` (NSPanel) | หน้าต่าง Win32 หนึ่งบานต่อจอ: topmost, layered, transparent, no-activate | เขียนใหม่ |
| `CursorHider` (private API) | ดูหัวข้อ "ซ่อนเคอร์เซอร์" | เขียนใหม่ |
| `NorwiiDongle` (IOKit) | HID API ของ Windows (`CreateFile`, `ReadFile`, `WriteFile`) | เขียนใหม่เฉพาะส่วนต่ออุปกรณ์ |
| `LaserButton`, event monitor | Raw Input | เขียนใหม่ และง่ายกว่าเดิม |
| `HotKey` (Carbon) | `RegisterHotKey` (Ctrl+Alt+L) | เขียนใหม่ สั้น |
| `ScreenLock` | `WTSRegisterSessionNotification`, `WM_POWERBROADCAST` | เขียนใหม่ สั้น |
| เมนู ◉ และ `SettingsWindow` | ไอคอน tray และหน้าต่าง WPF | เขียนใหม่ ใช้ข้อความไทยเดิม |
| `SMAppService` | `HKCU\…\Run` | เขียนใหม่ สั้น |

## จุดที่ Windows ต่างจาก Mac

### Dongle

โปรโตคอลน่าจะเหมือนเดิมทุกไบต์ เพราะอยู่ใน dongle กับรีโมต แอปหา `VID 3243` ที่ usage page `0xFF00` แล้วส่งชุดเดิม เช่น `81 4B 52 03 03 02 00 26` (ไบต์สุดท้ายคือ checksum) ตอนปิดแอป ล็อกเอาต์ หรือปิดเครื่อง ต้องบอก dongle ว่าแอปไม่อยู่แล้ว เหมือนฝั่ง Mac

### ปุ่ม Pointer เมื่อไม่มี dongle

- **ระวัง:** ตอนรีโมตอยู่โหมด Mac มันส่ง ⌘L ซึ่งบน Windows คือ Win+L = ล็อกจอ น่าจะเกิดเฉพาะตอนไม่มีแอปคุยกับ dongle ต้องลองในเฟส 0 และบอกผู้ใช้ให้สลับรีโมตเป็นโหมด Windows
- **ดีขึ้น:** Raw Input เห็นทั้ง Ctrl+L และ Ctrl+A พร้อมรู้ว่ามาจากอุปกรณ์ไหน ส่วนบน Mac เห็นแค่ Control จึงต้องเดาด้วยการนับ ฝั่ง Windows ใช้กฎตรงๆ ได้: Ctrl+L เปิด, Ctrl+A ปิด ปัญหาเลเซอร์กลับด้านหลังปลดล็อกจอจึงไม่ควรเกิด
- **แย่ลง:** PowerPoint บน Windows ใช้ [Ctrl+L และ Ctrl+A](https://support.microsoft.com/en-us/topic/use-keyboard-shortcuts-to-deliver-powerpoint-presentations-1524ffce-bd2a-45f4-9a7f-f18b992b93a0) เปิดและปิดเลเซอร์ของมันเอง อาจเห็นจุดซ้อนกันสองจุด ถ้าเกิดจริง จะดักสองปุ่มนี้ไว้ไม่ให้ถึง PowerPoint เฉพาะตอนที่มาจากรีโมต ตอนใช้ dongle ไม่มีปัญหานี้

### ซ่อนเคอร์เซอร์

- **ตอนกดค้างปุ่มเลเซอร์:** overlay รับเมาส์อยู่แล้ว จึงตั้งเคอร์เซอร์ของหน้าต่างตัวเองเป็นว่าง ไม่กระทบทั้งระบบ
- **โหมดที่คลิกทะลุได้ (แสดงเมื่อขยับ / เปิดตลอด):** ใช้ [`MagShowSystemCursor`](https://learn.microsoft.com/en-us/windows/win32/api/magnification/nf-magnification-magshowsystemcursor) ถ้าไม่ได้ผล ใช้ `SetSystemCursor` สลับเป็นเคอร์เซอร์ว่าง
- **ความเสี่ยง:** เอกสารไม่ได้บอกว่าเคอร์เซอร์กลับมาเองเมื่อแอป crash ต้องลอง kill แอปดู ถ้าไม่กลับ ต้องมี process เล็กๆ คอยคืนเคอร์เซอร์ให้

### ขนาดและพิกัด

- Windows ใช้พิกเซลจริง และแต่ละจอมี scale ต่างกันได้ (100%, 150%, 200%) ต้องแปลงเป็นหน่วยที่หาร scale แล้วก่อนเข้าตัวกรอง ไม่อย่างนั้นค่า "ความนิ่ง" เดิมจะให้ความรู้สึกต่างกันในแต่ละจอ
- การขยับจาก dongle ต้องคูณ scale และเก็บเศษพิกเซลสะสมไว้ ไม่อย่างนั้นขยับช้าแล้วจะกระตุก
- แกน y ชี้ลง ตรงข้ามกับ AppKit

### Taskbar

แทน Dock กับแถบเมนู ใช้ `rcWork` / `rcMonitor` ของแต่ละจอกับ logic `pointerArea` เดิมได้ ต้องลองกับ taskbar แบบซ่อนอัตโนมัติด้วย

## ลำดับงาน

เฟส 1 ทำบน Mac ได้ทันที เฟส 0 ต้องมีเครื่อง Windows และต้องผ่านก่อนเริ่มเฟส 2

### เฟส 0: พิสูจน์จุดเสี่ยง

โปรแกรมทดลองเล็กๆ บนเครื่อง Windows จริงพร้อม dongle และรีโมต ตอบคำถามเหล่านี้:

1. เปิด dongle, ส่งคำสั่ง และได้รับการกด การขยับ การปล่อย ครบแบบบน Mac หรือไม่
2. overlay อยู่เหนือสไลด์โชว์เต็มจอของ PowerPoint, คลิกทะลุได้, สลับมารับเมาส์ได้ และไม่แย่ง focus หรือไม่
3. ซ่อนเคอร์เซอร์ได้ในทุกโหมด และเคอร์เซอร์กลับมาหลัง kill แอปหรือไม่
4. Raw Input แยกปุ่มของรีโมตจากคีย์บอร์ดได้หรือไม่ ทั้งผ่าน dongle และ Bluetooth ตรง
5. PowerPoint แสดงเลเซอร์ซ้อนตอนได้ Ctrl+L หรือไม่
6. วาดหางดาวหางและสปอตไลต์ด้วย Direct2D ได้ลื่นหรือไม่ และกิน CPU เท่าไร

เดิมแผนเลือก Windows.UI.Composition ก่อน แต่หางเป็นรูปทรงที่เปลี่ยนทุกเฟรม ซึ่ง Composition ต้องให้ Direct2D สร้างให้อยู่ดี ใช้ Direct2D ตรงๆ จึงมีชิ้นส่วนน้อยกว่า

**เสร็จเมื่อ:** ทุกข้อมีคำตอบ และข้อ 1–3 ผ่านหรือมีทางสำรองที่ลองแล้ว

### เฟส 1: ย้าย logic

- สร้าง `SteadyLaser.Core` และย้าย test ที่เกี่ยวกับ logic มาจาก 65 ตัวที่มีอยู่
- ย้ายการคำนวณรูปทรงหางและค่าสีไล่ระดับมาไว้ใน Core ให้ overlay และภาพตัวอย่างใช้ชุดเดียวกัน
- เทียบผลตัวกรองกับ Swift ด้วยข้อมูลนำเข้าชุดเดียวกัน

**เสร็จเมื่อ:** test ผ่านบน Mac และตัวกรองให้ผลตรงกับ Swift

### เฟส 2: เลเซอร์บนจอ

- overlay ต่อจอ, ตัววาด, ซ่อนเคอร์เซอร์, ไอคอน tray พร้อมเมนู, Ctrl+Alt+L
- หยุดวาดเมื่อไม่มีอะไรขยับ, รองรับการเสียบและถอดจอ

**เสร็จเมื่อ:** ใช้เมาส์ธรรมดาชี้ทับ PowerPoint ได้ครบทุกรูปแบบ บนสองจอที่ scale ต่างกัน และไม่กิน CPU ตอนอยู่นิ่ง

### เฟส 3: รีโมต

- dongle: กดค้าง, ดับเบิลคลิกวนรูปแบบ, เลเซอร์จริง, บอกซ้ำเมื่อรีโมตตื่น, คืนรีโมตตอนปิดแอป
- ปุ่ม Pointer แบบไม่มี dongle และการตั้งปุ่มเอง
- กันเมาส์ไป hover ตอนกดค้าง, คลิกเพื่อเอาเมาส์คืน, ล็อกจอ / พักเครื่อง / สลับผู้ใช้
- คำสั่ง `--dongle` ไว้ไล่ปัญหา

**เสร็จเมื่อ:** พฤติกรรมตรงกับตารางปุ่มใน README เมื่อลองกับ N95s จริง

### เฟส 4: หน้าตั้งค่า

- หน้าต่าง WPF สองคอลัมน์ตามแบบ Mac พร้อมภาพตัวอย่าง, โหมดสว่างและมืด
- เปิดแอปซ้ำแล้วขึ้นหน้าตั้งค่า, เปิดอัตโนมัติตอนเข้าเครื่องแบบเงียบๆ

**เสร็จเมื่อ:** ทุกอย่างในเมนูตั้งได้จากหน้านี้ และค่ายังอยู่หลังเปิดแอปใหม่

### เฟส 5: CI และปล่อยรุ่น

- เพิ่มงานใน `ci.yml` บน `windows-latest` และ `windows-11-arm`: build, test, เปิดแอป 10 วินาที, เรนเดอร์ snapshot เหมือนฝั่ง Mac ([ฟรีสำหรับ repo สาธารณะ](https://docs.github.com/en/actions/reference/runners/github-hosted-runners))
- แนบ zip ของ x64 และ ARM64 ใน GitHub Release เดียวกับ Mac
- เพิ่มส่วน Windows ใน README

**เสร็จเมื่อ:** ดาวน์โหลดจาก Release บนเครื่องที่ไม่เคยลง .NET แล้วใช้ได้

## การแจกจ่าย

| ทาง | ค่าใช้จ่าย | ผล |
|---|---|---|
| zip บน GitHub ไม่ sign | ฟรี | ครั้งแรก Windows SmartScreen น่าจะเตือน ต้องกด More info → Run anyway คล้ายขั้นตอน Open Anyway บน Mac |
| Microsoft Store (MSIX) | [ฟรีสำหรับบุคคล](https://blogs.windows.com/windowsdeveloper/2025/09/10/free-developer-registration-for-individual-developers-on-microsoft-store/) | [Store sign ให้](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements) แต่ต้องผ่านการตรวจ และต้องเปลี่ยนวิธีเปิดอัตโนมัติ |
| Azure Artifact Signing | เสียเงิน | [บุคคลทั่วไปใช้ได้เฉพาะในสหรัฐฯ และแคนาดา](https://learn.microsoft.com/azure/artifact-signing/quickstart) |

แนะนำให้เริ่มด้วย zip บน GitHub แล้วค่อยลง Store เมื่อรุ่นแรกนิ่ง

## เครื่องสำหรับทดสอบ

- **PC ที่ใช้ Windows จริง** จำเป็นสำหรับเฟส 0 และ 3 และสำหรับดูความลื่นในเฟส 2
- **UTM** มีใน Mac เครื่องนี้แล้ว (ไม่พบ VM ในโฟลเดอร์มาตรฐาน) เหมาะกับหน้าตั้งค่าและเมนู ส่วน dongle UTM [ส่ง USB เข้า VM ได้ แต่เตือนว่าอุปกรณ์หลายตัวอาจทำงานไม่ถูกต้อง](https://docs.getutm.app/guest-support/sharing/usb/) จึงใช้แทนเครื่องจริงไม่ได้
- **GitHub Actions** ใช้ build และ test ทุกครั้งที่ push แต่ไม่มี dongle

## ยังไม่ยืนยัน

ข้อสรุปเรื่อง dongle, Raw Input, การซ้อนเหนือ PowerPoint และ taskbar มาจากเอกสารและจากพฤติกรรมบน Mac ยังไม่ได้ลองบน Windows เลย เฟส 0 มีไว้ตอบเรื่องนี้ ถ้าข้อ 1 ไม่ผ่าน แอปยังใช้ได้ผ่าน Ctrl+L / Ctrl+A แต่จะไม่มีดับเบิลคลิกวนรูปแบบและการสั่งเลเซอร์จริงจากแอป

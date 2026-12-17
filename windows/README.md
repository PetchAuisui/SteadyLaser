# Steady Laser สำหรับ Windows

ยังไม่มีแอปให้ใช้ ตอนนี้มีส่วน logic ที่ย้ายมาจากแอป Mac และโปรแกรมทดสอบจุดเสี่ยงบนเครื่องจริง แผนทั้งหมดอยู่ใน [docs/windows-plan.md](../docs/windows-plan.md)

| โฟลเดอร์ | คืออะไร |
|---|---|
| `SteadyLaser.Core` | ตัวกรอง, โปรโตคอล dongle, จังหวะปุ่ม, ค่าตั้ง, รูปทรงและสีของเลเซอร์ ไม่พึ่ง Windows |
| `SteadyLaser.Core.Tests` | test ของ Core รันบน Mac ได้ |
| `SteadyLaser.Probe` | โปรแกรมทดสอบเฟส 0 build บน Mac ได้ แต่รันได้เฉพาะบน Windows |

## รันโปรแกรมทดสอบบน Windows

ใช้เวลาราว 5–10 นาที ต้องมี dongle กับรีโมต Norwii และ PowerPoint

1. แตก zip แล้วเปิด `SteadyLaser.Probe.exe` ไม่ต้องติดตั้งอะไรเพิ่ม ถ้า Windows เตือน กด **More info → Run anyway**
2. ทำตามแผงที่มุมขวาบนของจอ ทุกขั้นข้ามได้
3. ผลอยู่ใน `steadylaser-probe.txt` บน Desktop หรือกด **คัดลอกผล** ตอนจบ

- **ปุ่มฉุกเฉิน: Ctrl+Alt+Q** ปิดโปรแกรมและคืนเคอร์เซอร์
- มีขั้นที่ซ่อนเคอร์เซอร์ทั้งเครื่องโดยตั้งใจ แล้วคืนให้เอง ถ้าไม่กลับ ให้เปิดโปรแกรมนี้ใหม่แล้วกด Ctrl+Alt+Q หรือ sign out
- บันทึกเฉพาะปุ่มจากอุปกรณ์ของ Norwii ปุ่มจากคีย์บอร์ดอื่นไม่ถูกเก็บ ไม่มีการส่งอะไรออกอินเทอร์เน็ต และไม่เก็บชื่อไฟล์ที่เปิดอยู่
- ในผลมีรุ่น Windows, ขนาดจอ, ชื่อการ์ดจอ และชื่ออุปกรณ์ Norwii

## สำหรับนักพัฒนา

ใช้ .NET SDK 10 รันในโฟลเดอร์ `windows/`:

```bash
dotnet test --project SteadyLaser.Core.Tests
```

```bash
dotnet publish SteadyLaser.Probe -c Release -r win-x64 -o artifacts/probe-win-x64
```

`Fixtures/one-euro.csv` คือผลของตัวกรองในแอป Mac ที่ใช้เทียบกับ C# วิธีสร้างใหม่อยู่ต้นไฟล์ `Fixtures/one-euro.swift`

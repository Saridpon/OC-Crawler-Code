# OC Crawler

A turn-based party RPG made in Unity. Lead four original characters into an endless dungeon, alone, in co-op or team versus team. The game is still in development.

### [▶ Play in your browser](https://saridpon.github.io/OC-Crawler-Test-host/)

เกม RPG เทิร์นเบสที่พาตัวละคร 4 ตัวลงดันเจี้ยนที่ไม่มีวันจบ ตำแหน่งยืนจากหน้าไปหลังเป็นตัวกำหนดว่าใช้สกิลไหนได้และโจมตีถึงใคร

## Features

- **Endless run** สู้ เจอเหตุการณ์ และเจอบอสวนไปเรื่อย ๆ ศัตรูแข็งแกร่งขึ้นทุกครั้งที่ชนะ
- **ตัวละครที่เล่นต่างกัน** เช่น Sawia ที่สะสมสกิล 3 ครั้งแล้วได้ท่าพิเศษจากคอมโบ 8 แบบ
- **ระบบโชค** บัฟและความสามารถติดตัวเปลี่ยนผลการทอยได้ โดยทุกการทอยผ่าน `Luck.cs` ที่เดียว
- **ออนไลน์** เล่น Co-op หรือแบ่งทีมสู้กันผ่าน Unity Relay และกลับเข้าห้องได้เมื่อหลุด

## Project structure

| ตำแหน่งใน `Assets` | หน้าที่ |
| --- | --- |
| `Script/CombatManager.cs`, `CombatActor.cs`, `SkillExecutor.cs` | ลำดับเทิร์น ตัวละครในสนาม และผลของสกิล |
| `Script/CharacterData.cs`, `SkillData.cs` | ข้อมูลตัวละครและสกิลแบบ ScriptableObject |
| `Script/CrawlerRoom.cs`, `RelayLink.cs` | ห้องออนไลน์และการเชื่อมต่อ |
| `Script/SkillVFX` | เอฟเฟกต์ของสกิล |
| `Endless` | การเดินทาง เหตุการณ์ และการเติบโตของตัวละคร |
| `CharacterSelect` | หน้าเลือกตัวละคร |
| `Editor` | เครื่องมือตรวจข้อมูลและ Build เว็บ |

## Note

Repository นี้มีเฉพาะโค้ดและ Shader ไม่มี Scene ข้อมูลตัวละคร และภาพ จึงเปิดเล่นใน Unity โดยตรงไม่ได้

ภาพตัวละครในเกมเป็นผลงานของศิลปินท่านอื่น และลิขสิทธิ์เป็นของศิลปินแต่ละท่าน

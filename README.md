# KebDee DevServer
**Free local web development for Windows** · 0.5.0 preview

โปรแกรมต้นแบบสำหรับควบคุม Web Server บน Windows 11 x64 พัฒนาเองด้วย C# / .NET 10 / WPF
ตั้งเป้าแจกฟรีและเปิด Source Code (MIT สำหรับ launcher เท่านั้น)

## สถานะรุ่นนี้
รุ่น 0.1.0 ผ่านการ Build และผู้ใช้ยืนยันสถานะ Apache / MySQL Running บน Windows 11 แล้ว รุ่น 0.2.0 เพิ่ม Component Manager และ SQL Backup; รุ่น 0.2.1 เพิ่ม Auto Start. รุ่น 0.3.0 เพิ่ม Local domains, Dark mode และ System tray. ต้องทดสอบ Build และการทำงานใหม่บน Windows ก่อนเผยแพร่ binary

Source นี้ไม่มี Apache, PHP, MySQL หรือ phpMyAdmin บรรจุอยู่
มีสคริปต์สำหรับ Build และนำเข้า ZIP ของผู้ผลิตโดยไม่แก้ไขชุด XAMPP/Laragon เดิม
แพ็กเกจที่สร้างได้เป็น Portable Lite; ไม่ต้องติดตั้ง Windows Service
ไม่ใช่ระบบ Production; ใช้เฉพาะเครื่องพัฒนาและโปรเจกต์ที่เชื่อถือได้

## 1. เตรียม Windows
- Windows 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) รุ่น x64 (สำหรับผู้ Build)
- [Microsoft Visual C++ Redistributable x64](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist) ที่ตรงกับ Apache/PHP/MySQL ที่เลือก
- แตก ZIP Source Code ลงโฟลเดอร์ที่เขียนไฟล์ได้ เช่นโฟลเดอร์ส่วนตัว ไม่ใช้ Program Files หรือโฟลเดอร์แชร์
- เปิด PowerShell ในโฟลเดอร์ KebDeeDevServer

## 2. Build ตัวโปรแกรม
```powershell
dotnet --version
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Portable.ps1
```
ตัวสคริปต์ใช้ .NET SDK ทำ self-contained publish สำหรับ win-x64 (ครั้งแรกอาจต้องใช้อินเทอร์เน็ตดาวน์โหลด runtime pack)
ไฟล์เป้าหมาย: `dist\KebDeeDevServer\KebDeeDevServer.exe`
หรือเปิด `src\KebDeeDevServer\KebDeeDevServer.csproj` ด้วย Visual Studio รุ่นที่รองรับ .NET 10 แล้ว Build

## 3. ติดตั้งส่วนประกอบอัตโนมัติ (รุ่น 0.2.0)
เปิดโปรแกรม จากนั้นกด **Download missing components** เพื่อดาวน์โหลด ZIP จากผู้จัดทำ ตรวจ checksum แล้วติดตั้งลงโฟลเดอร์ที่ถูกต้องโดยอัตโนมัติ ปิดบริการทั้งสองก่อนติดตั้งส่วนประกอบ และใช้ปุ่ม Cancel หากต้องการหยุดดาวน์โหลด
- Apache 2.4.72
- PHP 8.3.38 TS x64
- MySQL 8.4.13.1 LTS
- phpMyAdmin 5.2.3
- ปุ่ม **Add PHP 8.4** ดาวน์โหลด PHP 8.4.29 TS x64 แยกไว้ให้เลือกจาก dropdown หลังติดตั้ง

ไฟล์ใน runtime-cache จะตรวจ checksum ก่อนใช้และไม่เขียนทับ runtime เดิม ตัวติดตั้ง GUI ใช้ SHA256 สำหรับ Apache/PHP/phpMyAdmin ส่วน MySQL ใช้ MD5 ตามที่ผู้ผลิตประกาศ (ตรวจป้องกันความผิดพลาดของการโอนข้อมูล ไม่ใช่การยืนยันลายเซ็น PGP) ต้องยืนยันก่อนดาวน์โหลด MySQL และควรตรวจลายเซ็นผู้ผลิตเพิ่มเติมก่อนการใช้งานที่มีความเสี่ยงสูง คลังรุ่นนี้ผูกรุ่นไว้ ณ 22 ธ.ค. 2026; หาก URL หมดอายุ ต้องอัปเดต manifest จากผู้ผลิต ไม่ปิดการตรวจ hash

### วิธีอัปเกรดจากรุ่นเดิมโดยไม่แตะข้อมูล
1. ใช้ Stop All และปิดโปรแกรมเดิม
2. สำรองข้อมูล project และ MySQL ก่อนเสมอ
3. Build v0.5.0 ลงโฟลเดอร์ใหม่ (ไม่ใช้โฟลเดอร์ runtime เดิม)
4. รันสคริปต์จาก Source รุ่นใหม่ โดยระบุโฟลเดอร์ Build และโฟลเดอร์โปรแกรมเดิมจริง
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Upgrade-Portable.ps1 -BuiltRoot ".\dist\KebDeeDevServer" -InstalledRoot "C:\Users\YourName\KebDeeDevServer"
```
สคริปต์จะสำรอง EXE เดิมและเปลี่ยนเฉพาะ launcher EXE ไม่เขียนทับ bin, data, etc หรือ www

### ติดตั้ง ZIP ด้วยตนเอง (ทางเลือก)
ดาวน์โหลด Windows ZIP โดยตรงจากผู้ผลิต/ผู้จัดทำ binaries ที่เชื่อถือได้ ตรวจรุ่น x64, compiler/runtime ที่เข้ากันได้ และตรวจสอบ checksum/signature ก่อนนำเข้า

| ส่วนประกอบ | รูปแบบที่ต้องดาวน์โหลด | แหล่งดาวน์โหลด |
|---|---|---|
| Apache | Apache 2.4 Windows x64 ZIP | [Apache Lounge](https://www.apachelounge.com/download/) · [Apache HTTP Server project](https://httpd.apache.org/download.cgi) |
| PHP | PHP 8.3 รุ่นแก้ไขล่าสุดที่ยังรองรับหรือ PHP 8.4, Thread Safe (TS), x64 ZIP | [PHP Windows downloads](https://windows.php.net/download/) |
| MySQL | MySQL Community Server 8.4 LTS, Windows x64 ZIP Archive (ไม่ใช่ MSI และไม่ใช่ debug test) | [MySQL downloads](https://dev.mysql.com/downloads/mysql/) |
| phpMyAdmin | ZIP release แบบ all languages ที่รองรับ PHP/MySQL ที่เลือก | [phpMyAdmin downloads](https://www.phpmyadmin.net/downloads/) |

ใช้ PHP แบบ Thread Safe เพราะรุ่นนี้ใช้ apache2handler (mod_php) ไม่ใช่ FastCGI
เลือก Apache และ PHP ที่รองรับกันตามคำแนะนำของผู้จัดทำ Windows binaries

ตัวอย่าง (เปลี่ยนชื่อไฟล์ให้ตรงกับสิ่งที่ดาวน์โหลดจริง):
```powershell
.\scripts\Prepare-Runtimes.ps1 `
  -Root ".\dist\KebDeeDevServer" `
  -ApacheZip "C:\Downloads\apache.zip" `
  -PhpZip "C:\Downloads\php.zip" `
  -MysqlZip "C:\Downloads\mysql.zip" `
  -PhpMyAdminZip "C:\Downloads\phpmyadmin.zip" `
  -PhpFolder "php-8.3"
```
หาก Execution Policy บล็อก ให้เปิดสคริปต์ตรวจสอบแล้วใช้ `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Prepare-Runtimes.ps1 ...` แทน (มีผลเฉพาะ process นั้น)
สคริปต์แสดง SHA256 และขอให้ยืนยันว่าตรวจเทียบกับผู้ผลิตแล้ว หากมี trusted SHA256 สามารถส่งด้วย -ApacheSha256, -PhpSha256, -MysqlSha256, -PhpMyAdminSha256
สคริปต์ไม่ดาวน์โหลด/รัน installer จากอินเทอร์เน็ตเอง ไม่เขียนทับ runtime ที่มีอยู่ และตรวจรูปแบบ AMD64 PE ของ executable
หากต้องการ PHP เพิ่ม ให้รันด้วย -PhpZip และ -PhpFolder ที่ต่างจากเดิม

## 4. ใช้งาน
1. เปิด KebDeeDevServer.exe (ไม่ต้อง Run as Administrator)
2. กด Start all รอให้ MySQL และ Apache ขึ้น Running
3. กด Localhost หรือเปิด http://127.0.0.1:8080/
4. กด New project หรือวางโปรเจกต์ PHP ใน www เช่น www/kebdeeapp แล้วเปิด http://127.0.0.1:8080/kebdeeapp/
5. เข้า phpMyAdmin ที่ http://127.0.0.1:8080/phpmyadmin/ หากติดตั้งไว้
   - Username: root
   - Password: กด Copy DB password หลัง MySQL Running
6. จาก PHP PDO ของคุณ ใช้ host 127.0.0.1; port 3307; dbname ตามที่สร้าง; charset utf8mb4
   แนะนำสร้าง MySQL user แยกสำหรับแต่ละโปรเจกต์ แทนใช้ root
7. กด Stop all ก่อนปิด/ย้ายโปรแกรมหรือสำรองข้อมูล MySQL

### ฟีเจอร์ใหม่ v0.5.0 (Preview)

- **Nginx + PHP FastCGI**: Apache ยังคงค่าเริ่มต้น หยุดเว็บเซิร์ฟเวอร์และ DB ก่อนติดตั้งส่วนประกอบ. ดาวน์โหลด Nginx for Windows ZIP จาก [เว็บไซต์ทางการ](https://nginx.org/en/download.html), ตรวจ PGP signature ของผู้ผลิตด้วยตนเอง แล้วใช้ SHA256 ของ ZIP ที่ยืนยันแล้วสำหรับ Import Nginx ZIP. รองรับ Nginx Windows x86/x64 เพราะแยก process จาก PHP. เลือก Nginx ใน Web server engine > Save web server. เปิด Start all หรือ Start เว็บเซิร์ฟเวอร์. ใช้พอร์ต HTTP/HTTPS และ .test เดิม; PHP FastCGI bind เฉพาะ 127.0.0.1 พอร์ตภายในช่วง 19000–19999 ที่ว่าง. โปรแกรมทดสอบ nginx.conf ก่อนรันและหยุดเฉพาะ process ที่เปิดเอง. ใช้สำหรับเครื่องพัฒนาเท่านั้น ไม่ใช่ production server.
- **PHP Version Manager:** ปุ่ม Add PHP 8.4 ยังทำงาน. ใช้ PHP downloads > ดาวน์โหลด Windows x64 Thread Safe ZIP ของ PHP 8.x ตามรุ่นที่ต้องการ > Import PHP ZIP > ระบุชื่อโฟลเดอร์ เช่น php-8.4.29 ให้ตรงกับรุ่นจริง และ SHA256 จากผู้จัดทำ. ระบบจะไม่ทับเวอร์ชันเดิม. เลือก PHP ค่าเริ่มต้นจาก dropdown. หยุดเว็บเซิร์ฟเวอร์ก่อนเปลี่ยนค่า.
- **PHP แยกแต่ละโปรเจกต์:** เลือก Nginx และเปิด Local domains, ซิงก์ hosts ตามวิธีเดิม, สร้าง/เลือกโปรเจกต์ แล้วกด Project PHP version. เลือก PHP ที่ติดตั้งหรือ (default). Start เว็บเซิร์ฟเวอร์ แล้วเปิดโดเมน .test. โปรเจกต์แต่ละแห่งใช้ PHP ที่กำหนด โดยแชร์ worker เมื่อใช้รุ่นเดียวกัน (สูงสุด 12 เวอร์ชันพร้อมกัน). Apache และเส้นทาง localhost ใช้ PHP ค่าเริ่มต้น. Nginx ไม่อ่าน .htaccess; มี front-controller routing พื้นฐานเท่านั้น ให้ปรับโปรเจกต์/เว็บเซิร์ฟเวอร์ให้เหมาะกับ framework. Document root คือ www/project เช่นเดิม; ห้ามวางไฟล์ความลับไว้ใน web root. PHP workers ไม่ใช่ sandbox แยกสิทธิ์.
- **Composer / Node.js:** หยุดบริการก่อนดาวน์โหลด. กด Download Composer เพื่อดาวน์โหลด PHAR รุ่น 2.11.4 พร้อม SHA256 ที่ประกาศโดยผู้จัดทำ; กด Download Node.js LTS เพื่อดาวน์โหลด Windows x64 ZIP รุ่น 24.24.0 และตรวจ SHA256 จาก manifest ของ nodejs.org ผ่าน HTTPS (ยังไม่ตรวจ PGP signature แบบอิสระ). ตรวจประกาศความปลอดภัยและลายเซ็นก่อนใช้ในงานสำคัญ. ติดตั้ง Composer ใน tools/composer และ Node ใน bin/node แบบไม่เขียนทับ. เปิด Terminal หรือ Project terminal เพื่อใช้ php -v, composer --version, node -v, npm -v. โปรแกรมเพิ่ม PATH เฉพาะ terminal ที่เปิดจาก launcher ไม่แก้ PATH ของ Windows. Composer ไม่รัน install หรือ scripts ของโปรเจกต์โดยอัตโนมัติ.
- **Setup.exe:** มีสคริปต์ Inno Setup 6 สำหรับตัว launcher เท่านั้น (ไม่รวม runtime/ข้อมูล). GitHub Actions สร้าง Portable ZIP ก่อนจากนั้นลองสร้าง Setup EXE; หากไม่มี compiler หรือ Setup build ล้มเหลว จะมีเฉพาะ Portable artifact ให้ตรวจ log ของ Build Setup EXE แยกต่างหาก. ติดตั้ง Inno Setup 6 จาก [เว็บไซต์ทางการ](https://jrsoftware.org/isinfo.php) แล้ว Build บน Windows ด้วย scripts/Build-Portable.ps1 และ scripts/Build-Setup.ps1.

  Setup ติดตั้งแบบ per-user ที่ %LOCALAPPDATA%/KebDeeDevServer โดยค่าเริ่มต้น ไม่เปิดบริการหรือเพิ่ม trusted certificate อัตโนมัติ. โปรแกรมเดิมแบบ Portable ที่ C:/Users/YourName/KebDeeDevServer ไม่ได้ถูกย้ายหรือรวมข้อมูล. หากอัปเกรด Portable เดิม ให้สำรองข้อมูล, Stop all, ปิดโปรแกรม แล้วเปลี่ยนเฉพาะ EXE เหมือนเดิม. ก่อนถอน Setup ให้หยุดบริการ ปิด Windows Auto Start และปิด/ซิงก์ Local domains. Uninstaller ลบ launcher และไฟล์ที่ติดตั้งเท่านั้น ไม่ลบ runtime, www, data, etc หรือ backup. Setup ยังไม่ได้ลงลายเซ็นดิจิทัล.
- **การกู้คืน Nginx หากโปรแกรมล้ม:** กรณี tmp/nginx.pid ค้าง โปรแกรมจะปฏิเสธเริ่มซ้ำ. ตรวจ Task Manager/Details และ command line ให้แน่ใจว่า nginx.exe และ php-cgi.exe ของสำเนานี้หยุดแล้วจริง (อย่าปิด process ของโปรแกรมอื่น). เมื่อยืนยันแล้วจึงสำรองและนำ tmp/nginx.pid ที่ค้างออก. ดู logs/nginx-error.log และ etc/nginx.conf. ห้ามลบ data/mysql หรือ data/mariadb เพื่อแก้ปัญหาเว็บเซิร์ฟเวอร์.

ทุกฟีเจอร์ใหม่เป็นทางเลือก. รุ่นนี้ยังต้องทดสอบบน Windows ก่อนเผยแพร่เป็น stable.

### ฟีเจอร์ v0.4.0 (Preview)
1. **Local HTTPS:** หยุด Apache แล้วเปิด Local HTTPS > Generate certificate เพื่อสร้างใบรับรอง self-signed (localhost, 127.0.0.1 และ .test ที่เปิดใช้งาน ณ ขณะสร้าง) เลือก Enable HTTPS และ Save HTTPS จากนั้น Start Apache และกด HTTPS localhost หรือ HTTPS project. ค่าเริ่มต้นพอร์ต 8443. ใช้ Apache mod_ssl; HTTP เดิมยังทำงานได้. โปรแกรมไม่ได้เพิ่มใบรับรองใน Windows trust store และเบราว์เซอร์อาจไม่เชื่อถือใบรับรอง ห้ามข้ามคำเตือนความปลอดภัยสำหรับงานที่ต้องใช้ข้อมูลจริง; ใช้เฉพาะเครื่องพัฒนาที่แยกไว้และจัดการใบรับรองตามนโยบายของคุณ. เมื่อรายชื่อโดเมนเปลี่ยนต้องสร้างใบรับรองใหม่ก่อนเริ่ม Apache หรือปิด HTTPS. เก็บ etc/tls/localhost.key เป็นความลับ ห้ามเผยแพร่.
2. **MariaDB:** ดาวน์โหลด Windows x64 ZIP รุ่น LTS ที่รองรับ (แนะนำทดสอบ MariaDB 11.4/11.8) จาก https://mariadb.org/download/ พร้อม SHA256 จากผู้จัดทำ. Stop all > Import MariaDB ZIP > เลือก ZIP และใส่ SHA256 จากแหล่งทางการ โปรแกรมตรวจ hash และติดตั้งที่ bin/mariadb โดยไม่เขียนทับ runtime เดิม. เลือก MariaDB ใน Database engine และ Save engine; Start all. มี data/mariadb, etc/mariadb-client.cnf และ etc/mariadb.ini แยกจาก data/mysql และ my.ini. ไม่มีการ migrate ข้อมูลหรือเปิดทั้งสอง DB พร้อมกัน. ใช้พอร์ต DB ที่ตั้งไว้เดิม. รหัสผ่านใหม่ถูกสร้างตอน initialize; คัดลอกจาก Copy DB password. MariaDB รุ่นนี้ใช้เครื่องมือ mariadb-install-db.exe ตั้งรหัสผ่านครั้งแรก (ส่งรหัสผ่านแบบสุ่มให้เครื่องมือชั่วคราวใน command line; จึงใช้เฉพาะเครื่องส่วนตัวที่เชื่อถือได้). ดู [MariaDB Windows ZIP docs](https://mariadb.com/docs/server/server-management/install-and-upgrade-mariadb/installing-mariadb/binary-packages/installing-mariadb-windows-zip-packages). หากเริ่มไม่สำเร็จ ห้ามลบ data เดิม.
3. **SQL backup/restore:** Backup all databases ยังคงอยู่. Backup one database ส่งออกตาราง/ข้อมูลของฐานข้อมูลที่ระบุ (ชื่อภาษาอังกฤษ ตัวเลข หรือ underscore); ไม่รวม triggers, events, routines. Restore into new database ใช้กับ SQL จากแหล่งที่เชื่อถือได้แบบฐานข้อมูลเดียว ไม่ใช่ all-databases dump; ตั้งชื่อฐานใหม่ (ตัวอักษรอังกฤษ/ตัวเลขเท่านั้น). สร้างฐานใหม่แบบไม่ overwrite และใช้บัญชีชั่วคราวที่มีสิทธิ์เฉพาะฐานนั้นสำหรับ import. รองรับตารางและข้อมูลเท่านั้น; views, triggers, routines, events, cross-engine SQL และคำสั่ง global อาจไม่รองรับ. หากล้มเหลวจะเก็บฐานใหม่ที่ยังไม่สมบูรณ์ไว้ตรวจสอบ; ไม่มีการลบฐานเดิม. อย่านำ SQL ที่ไม่ไว้วางใจมารัน.
4. **ภาษาไทย/อังกฤษ:** เลือกภาษาไทยใน Language and updates แล้วกด Save preferences; เปลี่ยนปุ่ม หัวข้อ และสถานะหลักทันที โดยข้อความข้อผิดพลาด dialog, tray และ log บางส่วนยังเป็นภาษาอังกฤษ.
5. **ตรวจอัปเดต:** กด Check for updates หรือเลือก Check for GitHub releases when opening. ใช้ GitHub API ตรวจเฉพาะ stable Releases ที่เผยแพร่จริง (ไม่ใช่ Actions artifacts); เปิด GitHub Releases เมื่อมีรุ่นใหม่ ไม่มีการโหลดหรือแทนที่ EXE อัตโนมัติ.
ทุกฟีเจอร์ใหม่เป็น opt-in; ค่าเริ่มต้น MySQL, HTTP เดิม, ภาษาอังกฤษ และไม่เช็ค update อัตโนมัติ. ยังต้องทดสอบ Build และ runtime จริงใน Windows ก่อนเผยแพร่.

### ฟีเจอร์ v0.3.0
- **Local domains:** หยุด Apache, เปิด Enable automatic .test virtual hosts, กด Save & sync hosts และยืนยัน UAC จากนั้น Start Apache ใหม่ โฟลเดอร์ `www/kebdeeapp` จะเปิดได้ที่ `http://kebdeeapp.test:8080/` (ใช้พอร์ต HTTP ที่ตั้งไว้) เลือกโปรเจกต์แล้วกด Open .test; ชื่อโดเมนรองรับ a–z, 0–9, hyphen เท่านั้น
- เมื่อเพิ่ม/ลบโปรเจกต์ ให้หยุด Apache แล้วซิงก์ hosts อีกครั้งก่อน Start Apache ใหม่. โปรแกรมจัดการเฉพาะ block ของ installation นี้ และสำรอง hosts ก่อนเปลี่ยนแปลง; mapping ที่ขัดแย้งกับ IP อื่นจะถูกปฏิเสธ. ก่อนย้ายหรือลบโปรแกรม ให้ปิด Local domains และซิงก์เพื่อถอนรายการของสำเนานี้
- **Dark mode:** เลือก Dark mode ใน Appearance & tray แล้วกด Save appearance. การตั้งค่ายังคงอยู่เมื่อเปิดใหม่; controls ของ Windows บางส่วนใช้สีตามระบบ
- **System tray:** เลือก Minimize to system tray แล้วบันทึก. เมื่อกดย่อ โปรแกรมจะอยู่ใน notification area โดย Apache/MySQL ยังทำงาน. ดับเบิลคลิกไอคอนเพื่อเปิด dashboard; เมนูคลิกขวามี Start all, Stop all และ Exit. กด X หรือ Exit เพื่อหยุดบริการและออกตามปกติ
- ทุกฟีเจอร์ใหม่ปิดไว้ตามค่าเริ่มต้น. ไม่เปิด HTTPS หรือเปิดพอร์ตให้เข้าถึงจากเครือข่ายภายนอกโดยอัตโนมัติ

### โครงสร้างหลัง Build และติดตั้ง ZIP
```
KebDeeDevServer/
  KebDeeDevServer.exe
  bin/apache/bin/httpd.exe
  bin/mysql/bin/mysqld.exe
  bin/php/php-8.3/php.exe
  tools/phpmyadmin/index.php
  www/
  etc/
    settings.json
    httpd.conf              (generated)
    apache-extra.conf       (editable)
    my.ini                  (generated)
    mysql-client.cnf        (PRIVATE: root password)
    phpmyadmin-secret.txt   (PRIVATE)
  data/mysql/               (PRIVATE)
  logs/
  tmp/
  scripts/
```

## Auto Start (v0.2.1)
- เปิด Settings > Auto Start เลือก Start Apache and MySQL when KebDee opens
- เลือก Open KebDee DevServer when I sign in to Windows หากต้องการเปิดโปรแกรมหลังเข้าสู่ Windows
- กด Save startup settings; ค่าเริ่มต้นของทั้งสองตัวเลือกคือปิด
- ระบบเริ่มบริการใช้ขั้นตอน preflight เดิม (localhost only, ตรวจ port และ runtime) หากส่วนประกอบไม่ครบจะไม่ดาวน์โหลดอัตโนมัติ
- Windows startup เป็น per-user entry เฉพาะสำเนา portable นี้ใน HKCU Run ไม่ต้องใช้ Administrator; ปิดตัวเลือกก่อนย้ายหรือลบโฟลเดอร์
- การเปิดโปรแกรมไม่ใช่ Windows Service; ปิดโปรแกรมด้วย Stop All เพื่อปิด MySQL อย่างปลอดภัย

## ฟีเจอร์ในต้นแบบ
- Component Manager: ดาวน์โหลดพร้อม progress/cancel, เลือก PHP 8.4 เพิ่ม, ตรวจ checksum และไม่ทับ runtime ที่มีอยู่
- SQL Backup: mysqldump ทุกฐานข้อมูลไปที่ backup แบบ local; ไม่ใช่ระบบ restore อัตโนมัติ และ non-transactional tables ต้องหยุดการเขียนเพื่อให้ snapshot สอดคล้องกัน
- Start/Stop/Restart All; Start/Stop Apache และ MySQL แยกกัน
- ตรวจ port ก่อนเปิด, ทดสอบ Apache config, ตรวจ TCP และ MySQL authentication
- ค่าเริ่มต้น HTTP 8080, MySQL 3307 เปลี่ยนในหน้าจอเมื่อหยุดบริการทั้งสอง
- PHP selector (เฉพาะ PHP 8 TS x64 ที่จัดเตรียม และเปลี่ยนเมื่อ Apache หยุด)
- สร้าง php.ini เบื้องต้นพร้อม mysqli/pdo_mysql และ extensions ที่พบใน ZIP
- สร้าง MySQL data directory ใหม่อย่างระมัดระวังและตั้ง root password แบบสุ่ม
- ปิด MySQL ด้วย mysqladmin shutdown; ไม่ force-kill ฐานข้อมูลเมื่อคำสั่งล้มเหลว
- Apache หยุดด้วยการ terminate process tree ของ launcher; คำขอ HTTP ที่กำลังทำงานอาจถูกตัด
- Project folders, Localhost, phpMyAdmin, Terminal ที่มี PHP/MySQL ใน PATH, Config, Logs
- localhost-only binding; port อื่นตั้งได้ในหน้าจอ
- บันทึกค่าลง etc/settings.json

## ข้อควรทราบ
- ใช้ account Windows ส่วนตัวในเครื่องที่เชื่อถือได้เท่านั้น รหัสผ่าน MySQL อยู่ในไฟล์ etc/mysql-client.cnf แบบ plaintext เพื่อให้ launcher สั่งปิดได้ และจะถูกคัดลอกไปคลิปบอร์ดเมื่อกดปุ่ม
- อย่าเผยแพร่/แชร์โฟลเดอร์ etc, data, logs, tmp, backup, www ของเครื่องที่ใช้งานจริง; ห้ามใส่ข้อมูลสำคัญในเครื่องเพื่อทดลอง
- ค่า local binding เป็นค่าเริ่มต้น ไม่ใช่การรับประกันความปลอดภัยจากโค้ด PHP, .htaccess, local malware หรือโปรเจกต์ที่ไม่เชื่อถือ ไม่เปิด port firewall/port forwarding สำหรับโปรแกรมนี้
- ห้ามคัดลอก data directory ของ XAMPP/MariaDB มาใส่ MySQL 8.4 โดยตรง ให้ export/import SQL ด้วยเครื่องมือที่เหมาะสมก่อน
- ไฟล์ httpd.conf/my.ini และ config.inc.php ที่ launcher จัดการจะถูกสร้างใหม่เมื่อเริ่มบริการ ใช้ apache-extra.conf เพื่อปรับ Apache เพิ่มเติม
- การย้ายโฟลเดอร์หลัง Stop All ต้องตรวจ php.ini และ custom paths; ห้ามย้ายข้าม MySQL version โดยไม่ทดสอบ
- หากเปิด/ปิดผิดปกติ ดู [RECOVERY.md](RECOVERY.md); โปรแกรมไม่ปิด process จาก XAMPP/Laragon โดยอัตโนมัติ

## ทดสอบก่อนเผยแพร่
ดู tests/WINDOWS-SMOKE.md และ tests/Smoke-Test.ps1 ใน Source Code
รุ่น 0.1.0–0.2.1 ผ่านการทดลองของผู้ใช้บน Windows; รุ่น 0.5.0 ต้อง Build และทดสอบฟีเจอร์ที่เพิ่มขึ้นก่อนประกาศ stable release
มี GitHub Actions workflow สำหรับ build บน Windows; ดูสถานะจริงใน Actions ของ repository ก่อนเผยแพร่

## สร้าง ZIP Lite ฟรีเพื่อทดลองแจก
เมื่อ Build และทดสอบแล้ว:
```powershell
.\scripts\New-ReleaseZip.ps1 -Root ".\dist\KebDeeDevServer" -Output ".\dist\KebDeeDevServer-Portable-Lite-0.5.0.zip"
```
ใช้รายการไฟล์ที่กำหนดไว้เท่านั้น ไม่บรรจุ runtime ZIP, config, database, password, project files หรือ logs
ตรวจสอบรายการ third-party notices ของ .NET runtime ที่ Build มา และเงื่อนไขทั้งหมดใน THIRD-PARTY.md ก่อนแจกจริง
จากนั้นจึงเผยแพร่ Source และ Lite ZIP ผ่าน GitHub Releases พร้อม SHA256 และคำเตือน preview/unsigned

## Roadmap (หลัง v0.5.0)
- Trusted local CA integration แบบมี consent, Nginx, FastCGI/PHP แยกต่อโปรเจกต์
- ภาษาไทยทั้งโปรแกรม, full backup/restore, runtime version manager และ installer
- Code signing, release automation, security and compatibility testing

# Recovery & troubleshooting (ไม่ลบข้อมูลอัตโนมัติ)

- **Not installed:** ตรวจ path ตาม README และกด Refresh; PHP ต้องเป็น TS x64 ที่มี php8apache2_4.dll
- **Port occupied:** หยุดเฉพาะเซิร์ฟเวอร์ที่คุณทราบว่าเป็นเจ้าของ หรือเปลี่ยน port จากหน้าโปรแกรม (ปิดสอง service ก่อน)
- **Apache config failed:** อ่านข้อความและ logs/apache-error.log ตรวจ Visual C++ runtime, compiler compatibility, module files, php.ini และ apache-extra.conf
- **MySQL initialize failed:** อ่าน logs/mysql-initialize.log และ logs/mysql-error.log. ห้ามลบ data/mysql หรือ credentials ของข้อมูลเดิม โดยเฉพาะหากเคยใช้งาน
- **New installation recovery:** เฉพาะเมื่อยืนยันว่าไม่มีข้อมูลใช้งานจริงและทุก process หยุดแล้ว ให้เก็บสำเนา data/mysql, etc/mysql-client.cnf, etc/mysql-first-run.sql ที่สร้างค้างไว้ในโฟลเดอร์สำรองนอก www; ย้ายออกจากตำแหน่งเดิม (ไม่ลบ) แล้วเริ่มใหม่
- **Missing or changed DB password:** คืนไฟล์ etc/mysql-client.cnf ที่ตรงกับ database directory หรือแก้ password ในไฟล์แบบ private หากคุณเป็นเจ้าของและทราบรหัสที่ถูกต้อง; ห้าม reset/reinitialize เพื่อเดารหัส
- **MySQL stop failed:** launcher จะไม่ force-kill mysqld. แก้ credential หรือรอ query ให้จบ แล้ว Stop MySQL อีกครั้ง. สำรองข้อมูลหลังหยุดสำเร็จเท่านั้น
- **Launcher crashed:** อาจมี process ค้างอยู่ รุ่นนี้ยังไม่มี orphan recovery อัตโนมัติ. ตรวจ path และ command line ใน Task Manager/PowerShell ให้ตรงกับสำเนานี้ก่อนดำเนินการ; ไม่ใช้ taskkill /IM mysqld.exe หรือ httpd.exe เพราะอาจกระทบ XAMPP
- **Manual graceful stop for this launcher:** หลังยืนยันว่า MySQL ที่ port ดังกล่าวคือ instance นี้จริง รัน mysqladmin ของสำเนานี้โดยใช้ credential file ของสำเนานี้ (ต้องแทน port ตาม settings.json)
  ```powershell
  & ".\bin\mysql\bin\mysqladmin.exe" "--defaults-file=$((Resolve-Path .\etc\mysql-client.cnf).Path)" --port=3307 shutdown
  ```
- ถ้าเก็บข้อมูลสำคัญ ให้ export เป็น SQL และมี verified backup ก่อนเปลี่ยน engine/version เสมอ

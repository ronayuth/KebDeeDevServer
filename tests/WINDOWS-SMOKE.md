# Windows 11 x64 release gate
These tests are **not yet executed**. Run using a fresh non-admin Windows account, the supported Visual C++ runtime, current compatible Apache/PHP archives, and MySQL 8.4 LTS. Do not use existing databases.

| # | Test | Expected |
|---|---|---|
| 1 | Build release with Build-Portable.ps1 | EXE produced and opens without .NET SDK on another Windows x64 PC |
| 2 | Launch with no runtimes | Three Not installed statuses, setup required, no crash |
| 3 | Prepare verified ZIPs | Correct paths; second attempt refuses overwrite |
| 4 | Start all on a fresh folder | Database initialized, authenticated, PHP/Apache ready |
| 5 | Run Smoke-Test.ps1 | PHP, PDO, mysqli, MySQL, loopback, phpMyAdmin, host check pass |
| 6 | Copy password / phpMyAdmin | Root login succeeds with generated password; empty password rejected |
| 7 | Create test project | Local URL serves PHP; opening project works |
| 8 | Create a disposable database/table with row | Row visible |
| 9 | Stop All / Restart All | Ports close; test row survives; MySQL shutdown is graceful |
| 10 | Occupy HTTP or DB port externally | Launcher rejects launch, does not stop external process |
| 11 | Stop services, change ports | New localhost URL and phpMyAdmin DB port work |
| 12 | Add second supported TS PHP ZIP and switch | Version reflected by PHP smoke check |
| 13 | Invalid custom Apache config | Syntax test fails before Apache launches |
| 14 | Normal close while running | Apache stops; MySQL graceful shutdown; application exits |
| 15 | Close during initialization | App waits; does not exit while operating |
| 16 | Try release ZIP after creating test db | No data, etc, www, logs, tmp, runtime bins or secrets in ZIP |
| 17 | Extract Lite ZIP to new folder with spaces | Opens, imports verified ZIPs, starts/stops |
| 18 | Unplug network while fully provisioned | Launcher operates without remote activation |
| 19 | Inspect notices and Windows Defender | Complete applicable licenses; clean build reviewed |
| 20 | Stop, back up, restore into fresh folder | Existing MySQL data opens with correct credentials |

Run after "Start all", from source directory:
```powershell
.\tests\Smoke-Test.ps1 -Root .\dist\KebDeeDevServer
```

Only publish a stable binary after these checks pass. If any fails, log the exact runtime versions, output, and a reproducible case; do not upload credentials.

## v0.2.0 additional checks
- On a fresh launcher, press Download missing components; confirm MySQL checksum notice. Verify installed package versions and Start All.
- Cancel partway through PHP download; no partial runtime installed; verified prior packages retained. Retry succeeds.
- Stop services, add PHP 8.4; select it and start Apache; verify PHP 8.4 from a PHP page.
- Verify incomplete existing component is never overwritten. Corrupt a copy of a cached ZIP (not the original runtime); installer must refuse it.
- Backup MySQL from UI; confirm a nonempty SQL dump in private backup folder and verify restore in a disposable separate database environment.
- Stop and close v0.1.0, then run Upgrade-Portable against an isolated test copy; verify EXE backup, unchanged data/etc/www and persisted sample row.

## v0.3.0 additional checks
- Upgrade a test copy of v0.2.1; verify SQL backup and Auto Start settings still work, and new settings default off.
- Stop Apache, create `www/kd-example/index.php`, enable Local domains, sync hosts with UAC, start Apache. Visit localhost and `http://kd-example.test:8080/` using the configured port; confirm PHP runs in the intended directory.
- Add another project, stop Apache and resync before restarting. Exercise deletion and removal from the managed hosts block. Reject invalid folder labels.
- Verify unknown Host header returns 403; only loopback port is listening. Check with `curl.exe -H "Host: outside.invalid" http://127.0.0.1:8080/`. Verify existing phpMyAdmin and database login.
- On a disposable test PC, create a conflicting non-loopback hosts entry; sync must refuse and not change the file. Cancel UAC and verify settings unchanged. Verify backup and unrelated hosts entries.
- Disable Local domains, sync, restart Apache; managed block disappears, localhost works.
- Toggle dark mode; check dashboard, inputs, status colors, project selection and reopen. Native controls may retain Windows theme.
- Enable tray, minimize; confirm services remain running. Restore via icon, exercise tray Start/Stop, then Exit; confirm graceful shutdown. Disable tray, minimize normally. Restart and verify preferences.

## v0.4.0 preview checks
Run in a **disposable** copy first, never the production development folder.
- Build and open the EXE; existing v0.3.0 settings, data/mysql, MySQL credentials and mysqldump backup continue working. New options default off.
- Verify Local HTTPS enable fails if no certificate generated; generate certificate, inspect SAN/expiration/fingerprint, enable and start Apache. Verify HTTP still responds and TLS handshake on localhost and test domains using certificate verification against the generated certificate. Confirm Windows trust store unchanged. Unknown host denied; both HTTP and HTTPS listen only on loopback. Port conflicts rejected. Turn HTTPS off, stop/restart, verify port closes. Add/remove domain and verify certificate regeneration required.
- Verify MariaDB import refuses wrong SHA256 or missing required files; import official verified Windows x64 ZIP. Stop both servers and select MariaDB; ensure data/mariadb and credentials separate, no MySQL data touched. Start, authenticate, create disposable table, backup, stop gracefully. Switch to MySQL and verify original sample row/password; switch back and verify MariaDB sample row. Test phpMyAdmin and terminal against each engine.
- Export one simple test schema containing tables and rows (no views/triggers/events/routines); restore to new alphanumeric name. Compare row counts and values, confirm temporary restore accounts removed. Try restoring to an existing database, SQL containing USE another database and DROP/UPDATE existing database; verify original sample data unchanged and failed new database remains for inspection. Do not try an untrusted dump on a real system.
- Toggle Thai/English, restart, verify dashboard, buttons, status and dark theme. Dialogs/log/tray may remain English. Verify Auto Start and tray still run selected database.
- Check for updates in repository with no stable release, with matching version and with newer release; handle network failure without terminating launcher. Confirm no executable downloads or replacement.

## v0.5.0 preview checks
- Upgrade disposable v0.4.0 copy: default Apache, old PHP and selected database, credentials, data and Auto Start settings unchanged. Check Apache HTTP/HTTPS/virtual hosts, phpMyAdmin, SQL backup and restore, dark and Thai mode, tray and graceful DB shutdown.
- Import official verified Nginx ZIP after stopping services; wrong SHA256 and wrong ZIP layout rejected; existing nginx runtime not overwritten. Test official x86 or x64 ZIP on Windows x64. Switch to Nginx; verify HTTP port bound only to loopback, unknown Host returns 403, PHP runs, static files served, phpMyAdmin accessible on localhost, dotfiles, SQL files and PHP source variants denied. Test non-existent PHP returns 404 and basic front-controller route.
- Enable HTTPS using generated certificate and verify SAN and TLS connection against that cert; no Windows trust changes. Turn off HTTPS and verify HTTPS port closes.
- Import two PHP TS x64 ZIPs after comparing official SHA256. Select global runtime; create two .test projects, set different versions, sync hosts, restart Nginx. Test PHP_VERSION on each domain; localhost and Apache use default. Project terminal php -v matches assignment. Test missing mapped runtime refuses startup; port conflict avoids existing process. Stop, switch back to Apache, confirm no PHP CGI/Nginx processes or listeners from installation remain.
- Crash simulation in isolated VM: confirm stale nginx.pid prevents duplicate startup; follow README recovery, never stop unrelated processes. Test PHP worker failure marks web status not ready.
- Download official pinned Composer PHAR and Node.js ZIP; verify checksum handling and no existing runtimes overwritten. Cancel during download; retry. In a new KebDee terminal test composer --version, node -v, npm -v and php -v; verify Windows PATH outside app unchanged.
- Build Windows Portable ZIP and Inno Setup EXE (check separate Actions artifacts). Inspect staged files: no bin/tools/instance data or secrets. Install in fresh disposable path without admin, open launcher, test shortcut. Add sample project and DB, stop services, update launcher and verify data survives. Disable autostart/domain mappings before uninstall; verify data and projects retained. Setup is unsigned; do not mark stable or distribute widely until testing and license/notice review complete.

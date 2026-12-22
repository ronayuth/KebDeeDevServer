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

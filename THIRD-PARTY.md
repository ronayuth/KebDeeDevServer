# Third-party components / การแจกจ่าย

The MIT license in this repository covers the original KebDee DevServer launcher source and its scripts, not independent upstream components.

No Apache/PHP/MySQL/phpMyAdmin binaries, upstream source archives, user credentials or databases are shipped in this source package. The runtime preparation script installs separately obtained local ZIP files. Upstream software remains governed by its own terms.

Before publishing a binary launcher release:
- Preserve the applicable .NET runtime license/third-party notices that relate to the exact self-contained publish. Obtain them from the corresponding runtime packs or official release source. Do not assume this project's MIT notice covers the embedded Microsoft runtime.
- Record versions, provenance, checksums and full notices for every shipped dependency. Include the notices in the release package.
- For a later Full Edition, separately review the exact Apache Windows binary distributor's terms and bundled dependency notices, PHP license, MySQL Community GPLv2 requirements and upstream Oracle notices, and phpMyAdmin GPL requirements, including any obligation to provide corresponding source and notices. Do not redistribute third-party components until those requirements are fulfilled.
- Do not claim affiliation, endorsement or certification by Laragon, XAMPP, Apache, PHP, Oracle, Microsoft or phpMyAdmin.
- Authenticode signing, Windows Defender/SmartScreen review and binary smoke tests are still pending.

Upstream reference pages:
- https://dotnet.microsoft.com/ (runtime and SDK)
- https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
- https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT
- https://github.com/dotnet/wpf
- https://httpd.apache.org/download.cgi
- https://www.apachelounge.com/download/
- https://www.php.net/license/
- https://dev.mysql.com/downloads/mysql/
- https://www.phpmyadmin.net/license/

This file is a release checklist, not a complete legal review or the actual upstream notices.

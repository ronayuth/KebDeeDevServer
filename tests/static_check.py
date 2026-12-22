"""Lightweight source audit, not a C# or PowerShell compiler."""
from pathlib import Path
import re, xml.etree.ElementTree as ET
root = Path(__file__).resolve().parents[1]
src = root / "src" / "KebDeeDevServer"
for filename in ["KebDeeDevServer.csproj", "App.xaml", "MainWindow.xaml", "app.manifest"]:
    ET.parse(src / filename)
    print("PASS XML:", filename)
xaml = ET.parse(src / "MainWindow.xaml")
code = (src / "MainWindow.xaml.cs").read_text()
for element in xaml.iter():
    for event in ("Click","Closing","SelectionChanged","MouseDoubleClick"):
        if handler := element.attrib.get(event):
            assert re.search(r"\b" + re.escape(handler) + r"\s*\(", code), handler
print("PASS XAML event handlers exist")
engine = (src / "DevStack.cs").read_text()
checks = {
    "default ports": "HttpPort { get; set; } = 8080" in engine and "DbPort { get; set; } = 3307" in engine,
    "loopback binding": "Listen 127.0.0.1:" in engine and "bind-address=127.0.0.1" in engine and "mysqlx=OFF" in engine,
    "random credential": "RandomNumberGenerator.GetBytes(20)" in engine,
    "controlled PHP handler": "SetHandler application/x-httpd-php" in engine,
    "config preflight": '"-t"' in engine,
    "mysql authentication readiness": "--execute=SELECT 1" in engine,
    "graceful mysql stop": 'DbArgs("shutdown")' in engine,
    "no forced mysql stop": "Kill(" not in engine.split("public async Task StopMysql()",1)[1],
    "root file guarded": "Directory.EnumerateFileSystemEntries(Data).Any()" in engine,
}
for title, passed in checks.items():
    assert passed, title
    print("PASS", title)
for script in ["Build-Portable.ps1","Prepare-Runtimes.ps1","New-ReleaseZip.ps1"]:
    assert (root / "scripts" / script).stat().st_size > 100
print("PASS packaging scripts present")
print("Static checks complete. Windows build and runtime tests still required.")
runtime = (src / "RuntimeInstaller.cs").read_text()
assert runtime.count('https://') == 5
for algo, digest in re.findall(r'"(SHA256|MD5)"\s*,\s*"([a-fA-F0-9]+)"',runtime):
    assert len(digest)==(64 if algo=="SHA256" else 32)
assert 'AllowAutoRedirect = false' in runtime and 'Unsafe entry in ZIP' in runtime
assert 'File.Copy(f,target,false)' in runtime and 'Checksum mismatch' in runtime
assert 'BackupDatabase' in engine and '--result-file=' in engine
print("PASS component catalog, download checks, backup wiring")

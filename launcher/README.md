# Commercial Vantage launcher

Standalone C# / .NET Framework 4.6.2+ Windows Forms launcher for Windows 10 and 11.
It uses the current user's Windows Downloads known folder, including redirected folders.

Double-clicking `CommercialVantageSetup.exe` reads Lenovo HF003321 and follows its current
article content file to find the newest enterprise ZIP. If the primary URL cannot be read,
the launcher reads Lenovo PC Support's copy of HF003321. It shows lookup errors in the main
window and stops if both official sources fail. It reuses a complete package or cached ZIP
for the selected build.
It extracts in a unique staging folder, checks the required files and the installer's
trusted Lenovo Authenticode signature, preserves an incomplete prior folder as a backup,
then requests elevation for `VantageInstaller.exe Install -Vantage` with the package as
its working directory. After exit code 0, the launcher requests app activation for the
current user and retries briefly if the app is still registering. A restart-required
result prompts the user to open the app after restarting.
The launcher itself is unsigned; enterprise distribution may require approved code signing.
It does not bypass execution restrictions, web filtering, certificate validation or UAC.

Run `launcher/build.ps1` from PowerShell to compile using the Windows .NET Framework
C# compiler and produce the EXE and its ZIP in `dist/`. Update `dist/SHA256SUMS.txt`
after rebuilding. No Python runtime is required on target computers.

Developer checks (none starts installation):

- `CommercialVantageSetup.exe --check <absolute-report-path>` validates the original test package and Lenovo signature.
- `CommercialVantageSetup.exe --self-test <absolute-report-path>` checks URL selection, ZIP extraction, cancellation and validation failures. If the original test ZIP is in Downloads, it also extracts and validates that archive in a temporary folder beside the report.
- `CommercialVantageSetup.exe --preview <absolute-png-path>` renders a sample progress window.

Download failures, denied elevation and installer failures appear in the window.
Normal runs save a dated `CommercialVantage-*.log` in Downloads.
Automated checks use a fixture for the official page and omit live installation and app activation.

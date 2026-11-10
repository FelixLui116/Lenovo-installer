# Commercial Vantage launcher

Standalone C# / .NET Framework 4.6.2+ Windows Forms launcher for Windows 10 and 11.
It uses the current user's Windows Downloads known folder, including redirected folders.

Double-clicking `CommercialVantageSetup.exe` checks for the specified complete package,
reuses the matching cached ZIP if available, or downloads the fixed Lenovo HTTPS URL.
It extracts in a unique staging folder, checks the required files and the installer's
trusted Lenovo Authenticode signature, preserves an incomplete prior folder as a backup,
then requests elevation for `VantageInstaller.exe Install -Vantage` with the package as
its working directory. It waits for the installer and displays its exit status.
The launcher itself is unsigned; enterprise distribution may require approved code signing.
It does not bypass execution restrictions, web filtering, certificate validation or UAC.

Run `launcher/build.ps1` from PowerShell to compile using the Windows .NET Framework
C# compiler and produce the EXE and its ZIP in `dist/`. Update `dist/SHA256SUMS.txt`
after rebuilding. No Python runtime is required on target computers.

Developer checks (none starts installation):

- `CommercialVantageSetup.exe --check <absolute-report-path>` validates the existing package and Lenovo signature.
- `CommercialVantageSetup.exe --self-test <absolute-report-path>` checks Unicode ZIP extraction, path traversal rejection, cancellation, unsigned executable rejection and incomplete package detection. If the official ZIP is already in Downloads, it also fully extracts and validates that archive in a temporary folder beside the report, then removes the temporary folder.
- `CommercialVantageSetup.exe --preview <absolute-png-path>` renders a sample progress window.

Download failures, denied elevation and installer failures appear in the window.
Normal runs save a dated `CommercialVantage-*.log` in Downloads.
The network download URL was verified with HTTP HEAD; live installation/elevation is
deliberately excluded from automated checks because it changes the computer.

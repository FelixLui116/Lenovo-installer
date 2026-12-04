# Commercial Vantage launcher

Standalone C# / .NET Framework 4.6.2+ Windows Forms launcher for Windows 10 and 11.
It uses the current user's Windows Downloads known folder, including redirected folders.

Version 1.5 reads the rendered HF003321 page with Microsoft Edge WebView2 Runtime.
The runtime must be installed on the target computer. The SDK assemblies and x86/x64
loaders from Microsoft.Web.WebView2 1.0.4370.26 are embedded in the EXE with their license.
It uses a dedicated browser profile under LocalAppData/CommercialVantageLauncher and
disables the page cache for each lookup. It selects the highest version/build from the
official page's ZIP links, then reuses or downloads that specific package.
It extracts in a unique staging folder, checks the required files and the installer's
trusted Lenovo Authenticode signature, preserves an incomplete prior folder as a backup,
then requests elevation for `VantageInstaller.exe Install -Vantage` with the package as
its working directory. The launcher displays the installer result and any restart requirement.
The launcher itself is unsigned; enterprise distribution may require approved code signing.
It does not bypass execution restrictions, web filtering, certificate validation or UAC.

Run `launcher/build.ps1` from PowerShell to compile using the Windows .NET Framework
C# compiler and produce the EXE and its ZIP in `dist/`. Update `dist/SHA256SUMS.txt`
after rebuilding. No Python runtime is required on target computers.

Developer checks (none starts installation):

- `CommercialVantageSetup.exe --check <absolute-report-path>` validates the original test package and Lenovo signature.
- `CommercialVantageSetup.exe --self-test <absolute-report-path>` checks URL selection, ZIP extraction, cancellation and validation failures. If the original test ZIP is in Downloads, it also extracts and validates that archive in a temporary folder beside the report.
- `CommercialVantageSetup.exe --preview <absolute-png-path>` renders a sample progress window.
- `CommercialVantageSetup.exe --resolve-only <absolute-report-path>` reads the live Lenovo page and records its selected ZIP URL.

Download failures, denied elevation and installer failures appear in the window.
Normal runs save a dated `CommercialVantage-*.log` in Downloads.
Automated checks use a fixture for the official page and omit live installation and app activation.

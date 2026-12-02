# PowerShell installer

`dist/Install_Commercial_Vantage.ps1` is the current recommended workflow.
Run it from an ordinary Windows PowerShell 5.1 session under the intended app user.
Only the official Lenovo installer requests UAC. Enterprise policy and signing requirements
remain in force; no execution-policy bypass, certificate bypass or security exceptions are used.

Default mode fetches HF003321 and selects the highest package version/build actually linked
in its returned content. The URL must be an HTTPS Commercial Vantage ZIP hosted directly at
`download.lenovo.com`. Access Denied, a browser-only page, or unrecognized markup causes a stop
before preparation or installation. No pinned older-version fallback is used.

`-PackageUrl '<official URL copied from the page>'` is an explicit manual fallback. It is clearly
reported as not having confirmed the latest version. `-CheckOnly` only resolves the chosen package;
`-PrepareOnly` prepares and validates without installing or launching; `-CheckApp` only resolves
the currently registered app ID. These checks do not install or launch the app.

The official installer is checked for a valid Lenovo Authenticode signature. The script displays
the installer result and reports restart-required codes 3010/1641.

The C# launcher follows the official article's content file and can use the Lenovo PC Support copy of HF003321.
The batch file remains a fixed-version tool.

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

The official installer is checked for a valid Lenovo Authenticode signature. After exit code 0,
the script resolves Commercial Vantage by its package identity for the current user and requests
activation via Explorer's AppsFolder namespace. Registration is retried for up to 28 seconds.
An app activation request does not itself prove the app's UI opened successfully. Failures warn
without changing the successful installation result. Reboot-required codes 3010/1641 defer opening
until after restart. Installer failures do not launch the app.

The old C# EXE and BAT remain downloadable for compatibility and are labelled fixed-version legacy
tools on the website. They do not inherit the new PowerShell behavior.

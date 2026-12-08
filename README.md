# Windows Ever Nupdate

Stops Windows 11 from installing updates and restarting on its own. When updates are waiting, it
asks you, and nothing happens until you answer.

Windows lets you pause updates for at most 35 days at a time. Windows Ever Nupdate renews that pause
every day, so it never runs out. In place of Windows' automatic installs and surprise restarts you
get one prompt:

- **Update and restart** installs the updates now and then restarts the PC.
- **Ignore** leaves the PC alone.

The prompt stays on top of every other window and can't be closed or minimized. You have to pick one.

Each update in the prompt has an arrow. Opening it shows what kind of update it is (security,
critical fix, driver or general), why you'd want to install it, Microsoft's own description, and a
link to Microsoft's page about it.

This is close to how macOS handles updates: it tells you an update is available, lets you read
about it, and lets you decide when to install.

> Not affiliated with or endorsed by Microsoft. Skipping updates means skipping security fixes.
> Use **Update and restart** regularly.

## Install

1. Download `EverNupdate.exe` from the releases page, or build it (below).
2. Run it and choose **Install**. Windows asks for administrator approval once.

That copies the app to `C:\Program Files\Windows Ever Nupdate`, pauses Windows Update, and adds two
scheduled tasks under `Windows Ever Nupdate` in Task Scheduler:

| Task | Runs as | When | What it does |
|---|---|---|---|
| Pause | SYSTEM | At startup and daily at 9:00 | Moves the pause end date to 35 days from now |
| Check | The signed-in user | 2 minutes after sign-in and every 6 hours | Looks for updates and shows the prompt |

To remove it, run the app again and choose **Uninstall**. That deletes the tasks and the app, and
un-pauses Windows Update.

It needs no runtime download: it targets .NET Framework 4.8, which is part of Windows 11.

## How the prompt decides

- Microsoft Defender definition updates never trigger the prompt.
- Optional updates (the ones Windows lists under "Optional updates" and never installs by itself)
  are left out unless you turn them on.
- After **Ignore**, the same updates are not brought up again for 7 days. A new update prompts
  right away.
- After **Update and restart**, a 60-second countdown runs before the restart, with **Restart now**
  and **Not now** buttons.
- Feature upgrades to a new Windows version are not offered. Install those from Settings.

## Settings

Values under `HKLM\SOFTWARE\WindowsEverNupdate` (DWORD):

| Name | Default | Meaning |
|---|---|---|
| `RemindAfterDays` | `7` | Days before ignored updates are brought up again. `0` means never. |
| `IncludeOptional` | `0` | `1` to also prompt for optional updates. |

## Commands

```
EverNupdate.exe              open the status window
EverNupdate.exe install      install and pause updates
EverNupdate.exe uninstall    remove and un-pause updates
EverNupdate.exe check-now    look for updates now and show the prompt
EverNupdate.exe update       install all waiting updates now
EverNupdate.exe pause        renew the pause (what the daily task runs)
EverNupdate.exe resume       remove the pause
EverNupdate.exe demo         show the prompt with made-up updates; changes nothing
```

A log is kept at `C:\ProgramData\Windows Ever Nupdate\ever-nupdate.log`.

## How it works

- **Pausing** writes the same registry values the Settings app writes for "Pause updates", under
  `HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings` and `...\UpdatePolicy\Settings`.
- **Checking and installing** use the Windows Update Agent API (`Microsoft.Update.Session`), which
  is the interface Windows itself provides for this.

Nothing is disabled, patched or blocked. Uninstalling puts Windows Update back to normal.

## Build

Needs the .NET SDK (8 or later).

```
dotnet build -c Release
```

The exe is written to `bin\Release\EverNupdate.exe`.

## License

MIT

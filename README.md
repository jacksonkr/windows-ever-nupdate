# Windows Ever Nupdate

Stops Windows 11 from installing updates and restarting on its own. When updates are waiting, it
asks you, and nothing happens until you answer.

Windows lets you pause updates for at most 35 days at a time. Windows Ever Nupdate pushes that date
out again on a schedule (every day unless you change it), so the pause never runs out. In place of
Windows' automatic installs and surprise restarts you get one prompt:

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

That copies the app to `C:\Program Files\Windows Ever Nupdate`, pauses Windows Update, adds a Start
menu entry, and adds three scheduled tasks under `Windows Ever Nupdate` in Task Scheduler:

| Task | Runs as | When | What it does |
|---|---|---|---|
| Pause | SYSTEM | At startup and daily at 9:00 | Pushes the pause end date out when the schedule says it is due |
| Check | The signed-in user | 2 minutes after sign-in and every 6 hours | Looks for updates and shows the prompt |
| Tray | The signed-in user | At sign-in | Shows the icon in the notification area |

To remove it, run the app again and choose **Uninstall**. That deletes the tasks and the app, and
un-pauses Windows Update.

It needs no runtime download: it targets .NET Framework 4.8, which is part of Windows 11.

## The notification-area icon

The app puts an icon next to the clock. Windows may tuck it into the overflow (the `^` arrow); drag
it onto the taskbar to keep it visible. Hovering over it shows how many updates are waiting ("No current
updates" or "3 current updates", from the most recent check) and how long updates are paused.
Right-click it for:

- **See bypassed updates** lists the updates that are waiting because of the pause, with the same
  "why you'd want it" details as the prompt.
- **Install all bypassed updates** installs everything that is waiting, then restarts.
- **Check for Windows updates** looks right now and tells you what it found.
- **Pause schedule and settings** opens the settings window (double-clicking the icon does too).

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

Open the settings window from the notification-area icon or the Start menu.

**Pause schedule** (applies to the whole PC; changing it needs administrator approval):

- How far out the update date is pushed: 2 to 35 days. Windows refuses more than 35.
- How often it is pushed out again: every day, every week, every month, or every N days.

The date has to be pushed again before it arrives, so the second number must be smaller than the
first. A long pause pushed often is the safest: if the PC is switched off past the end date, Windows
updates when it comes back on.

**Update prompt** (per user):

- Days before ignored updates are brought up again. `0` means never.
- Whether to also ask about optional updates.

The same values live in the registry as DWORDs: `PauseDays` and `RenewEveryDays` under
`HKLM\SOFTWARE\WindowsEverNupdate`, and `RemindAfterDays` and `IncludeOptional` under
`HKCU\Software\WindowsEverNupdate` (falling back to the `HKLM` key).

## Commands

```
EverNupdate.exe                      open the settings window
EverNupdate.exe install              install and pause updates
EverNupdate.exe uninstall            remove and un-pause updates
EverNupdate.exe tray                 show the notification-area icon
EverNupdate.exe bypassed             list the updates that are waiting
EverNupdate.exe check-now            look for updates now and say what was found
EverNupdate.exe update               install all waiting updates now, then restart
EverNupdate.exe set-schedule 35 1    push the date out 35 days, every 1 day
EverNupdate.exe pause                push the date out if it is due (what the task runs)
EverNupdate.exe resume               remove the pause
EverNupdate.exe demo                 show the prompt with made-up updates; changes nothing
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

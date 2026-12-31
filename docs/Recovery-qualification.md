# Recovery qualification

The release checks include simulated taskbars, a separate Native AOT guard process and isolated Windows desktop tests. Destructive tests against a real Explorer session still require a disposable Windows VM.

## Automated coverage

TUnit uses private desktop windows, simulated Explorer and appbar interfaces, real synchronization handles and temporary journals. The checks include guard rejection, recovery before retry, interrupted writes, a live journal owner, stale cleanup, a failed display callback, reconfiguration and shutdown. They leave the signed-in user's Explorer and taskbar alone.

A session-local event exists before the host claims its instance. A concurrent `--safe` launch or `--restore` sets it even if the host cannot yet receive messages. The host checks for a request before startup activation, after the guard handshake, before reserving work areas and on health ticks. Explicit Resume resets the event and repeats the prerequisites. A process lookup denied by Windows leaves ownership unresolved. Recovery retains the journal and refuses to mutate that window.

Fault tests cover failures after shortcut registration, interrupted journal writes, invalid process identity, guard health exceptions and a missing shell with Explorer folder processes still present. A private desktop also exercises simulated session lock during takeover. The lock clears the launcher and history and leaves native controls available until explicit resume.

A bad settings file triggers a read-only startup recovery attempt from the backup and then defaults with takeover disabled. Failed local saves due to an external change offer cancellation, reload and explicit replacement. No remote command can confirm an overwrite.

The journal belongs to `%LOCALAPPDATA%\VeyloraRx\recovery\session-<id>.journal`. The guard and desktop use the same process lifetime and window identity checks during replay. A standalone repair request sets the session reveal event and uses [SendNotifyMessageW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendnotifymessagew) to notify the running window without waiting on another thread. It signals the guard through a second event specific to the journal and waits up to two seconds for acknowledgement. Even when the acknowledgement event is missing, it sends the signal. The guard checks emergency requests before starting another UI responsiveness probe. The requester verifies journal recovery separately. A busy or unresponsive guard can exceed the deadline. Cold replay only restores validated state for an inactive owner. If both processes disappear before cleanup, run `VeyloraRx.exe --restore`. Startup also tries replay before loading user data. A failed replay or failed heartbeat registration leaves takeover disabled.

Shutdown releases work areas and invokes taskbar recovery before disposing optional observers. Independent repair attempts journal replay before checking whether Explorer needs to start. If Windows rejects startup, repair reports failure. An exited owner or unreadable process handle cannot authorize a new takeover.

Before acknowledging readiness, the guard records the originally visible taskbars and their Explorer identities in memory. The host compares a fresh capture with the guard's list of handles, primary or secondary roles, process IDs, sessions and creation times. A mismatch prevents takeover. The host rechecks guard health before each hide.

A shared flag marks pending work after the journal has been flushed and before the first hide. A successful restore clears the flag under the journal mutex. If the journal disappears while the flag is set, a surviving participant can recover from the verified snapshot. Losing both processes and the journal removes both copies of this evidence.

The guard also handles failed visibility requests. If journal replay stays pending after a retry or the journal cannot be read, it can show those same surfaces after checking the session, process lifetime and window again. An explicit ownership denial prevents fallback. This path leaves the journal for a later successful replay.

A disconnected monitor can leave a journal entry for a window that no longer exists. Recovery can retire an entry after confirming destruction, a different process ID or an expired lifetime. An ambiguous identity remains pending. A handle can be recycled, so [IsWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-iswindow) alone never authorizes a change. Same-process window reuse remains a qualification case.

## Native AOT process probe

The recorded probe predates the name change. Commands below use the current executable names. See [verification results](Verification.md) for the current build.

Run the [probe](../tools/ProbeRecovery.cs) from the repository root on Windows.

```text
dotnet publish tools/ProbeRecovery.cs -c Release -r win-x64 -o artifacts/recovery-probe
artifacts\recovery-probe\ProbeRecovery.exe
```

The coordinator runs an owner process that starts a separate guard. The production guard uses process handles, named events, shared memory and the file journal. The fixture substitutes window validation, hotkeys, UI responsiveness, taskbar visibility and Explorer operations. Two initially visible surfaces must be restored, a third initially hidden surface must stay hidden, the journal must be cleared and a repeated repair must succeed. A deliberate exit uses code 23 and bypasses normal disposal.

The following observations come from one local x64 run on 31 December 2026. The clock starts when the coordinator observes the fault phase and stops after owner exit and the guard completion signal, including any required independent repair. It omits setup, the final checks and the time required for a real Windows surface to become interactive.

| Simulated fault | Observed time | Result |
| --- | ---: | --- |
| Reveal arrives before the guard acknowledges readiness | 34.00 ms | Passed |
| Emergency request with failed host notification | 132.47 ms | Passed |
| First show of the secondary taskbar fails, then succeeds on retry | 213.21 ms | Passed |
| Both journal show attempts fail, snapshot recovers, owner completes replay | 319.06 ms | Passed |
| Owner exits inside the first hide, before the completion marker | 40.02 ms | Passed |
| Owner exits after takeover | 45.13 ms | Passed |
| Owner exits after the journal is removed | 43.95 ms | Passed |
| Guard exits, owner checks health | 130.80 ms | Passed |
| Independent restore while the owner ignores messages | 166.21 ms | Passed |
| Three consecutive unresponsive UI probes | 4619.39 ms | Passed |
| Guard and owner exit, coordinator runs cold repair | 136.46 ms | Passed |

The owner in the guard-loss case checks health repeatedly. The desktop normally checks once per second. The two-process loss case requires a new invocation to repair the journal. A real blocked UI, Explorer restart and hardware-specific taskbar behavior remain separate release checks.

## Preparation

- Create a VM checkpoint and arrange console access outside the guest. Use a disposable test account and keep a working Windows sign-in available.
- Record Windows build, VeyloraRx build and commit, display count, account, taskbar visibility, auto-hide and taskbar settings. Record process IDs for the desktop and its `--guard` child using Task Manager or another process inspector.
- Place the VeyloraRx executable in the VM and keep a command prompt accessible through Task Manager. Record timestamps, screenshots, process states, results and manual repair for every case. Restore the checkpoint between destructive cases.
- Run `VeyloraRx.exe --restore` from the executable directory as the standalone repair path. If access remains unavailable, use the VM console and revert the checkpoint.

## Matrix

- **Normal activation and exit**. Enable Start in takeover mode in VeyloraRx settings, exit and relaunch. Confirm the Explorer taskbar is hidden only after the guard starts. Quit VeyloraRx and confirm the original visible taskbars and Windows controls return. Record all displays.
- **Emergency key**. With takeover active press Ctrl+Shift+F11. Confirm Windows controls return and the Windows controls surface offers Resume VeyloraRx and Quit. Select Resume VeyloraRx and confirm a new guard is ready before takeover resumes. Repeat and select Quit.
- **Desktop crash**. With takeover active terminate the VeyloraRx desktop process while retaining its guard. Confirm the guard exits and restores the captured taskbars. Confirm Explorer and Windows controls are usable. Repeat with multiple displays when available.
- **Hung UI**. With takeover active suspend the desktop UI thread using a VM-only debugger, keeping the guard running. First observe whether the guard releases control after three failed probes. Repeat with Ctrl+Shift+F11 while the UI is stalled. Record restoration time and host visibility. Record that the posted reveal message and Resume surface require the UI pump. Resume the thread and inspect the result. If access is incomplete, terminate the desktop or run `VeyloraRx.exe --restore` from Task Manager.
- **Guard crash**. With takeover active terminate only the `--guard` child. With the UI responsive, allow at least two seconds for the one-second health timer. Confirm Windows controls return and the Windows controls surface appears. Select Resume VeyloraRx and check guard creation and takeover. Repeat with the desktop UI suspended and document the need for standalone repair.
- **Explorer restart**. With takeover active restart Windows Explorer from Task Manager. Confirm the desktop detects replaced taskbar handles on its health check, reveals Windows controls and offers resume. Confirm Explorer is usable and verify a fresh guard and taskbar snapshot after resume.
- **Settings**. Toggle Start in takeover mode off, quit and relaunch. Confirm Windows taskbars remain available. Toggle it on, quit and relaunch and confirm guarded takeover. Use Reload settings from disk after an external settings edit and record the displayed value. Check that recovery actions leave the saved preference unchanged.
- **Safe mode**. Quit all VeyloraRx instances and start `VeyloraRx.exe --safe` with takeover enabled in saved settings. Confirm Search opens and Explorer taskbars stay available. Quit and start normally to verify the saved takeover preference remains intact.
- **Guard readiness failure**. Reserve Ctrl+Shift+F11 with a separate VM test utility before starting VeyloraRx with takeover enabled. Confirm the taskbars remain available and VeyloraRx reports that recovery was not ready. Release the key and retry after restarting VeyloraRx.
- **Standalone repair**. With VeyloraRx stopped and Explorer taskbars hidden in the VM, run `VeyloraRx.exe --restore`. Record its exit code and confirm Explorer and taskbars become available. Repeat when Explorer is absent and record whether it starts within the bounded wait.
- **OS access**. After each recovery case verify Start, Task Manager, Settings, File Explorer, keyboard input and taskbars on each display. Check that sign-out and sign-in remain accessible. Record any access that depends on the VM console.

## Boundaries

The guard captures taskbars visible at activation. Both the guard and standalone repair verify journal ownership and taskbar identities. A stale handle alone never authorizes a visibility change. Record the initial visibility and auto-hide settings so changes are detectable.

The guard monitors parent process exit and its emergency key. It also uses [bounded window messages](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendmessagetimeoutw) to check the UI about every 1.5 seconds. Three successive failures request recovery. Timing varies with load. A hung thread may delay hiding its windows or showing Resume. A dead guard cannot perform its own cleanup and the desktop health check depends on a responsive UI timer. Explorer, hotkey registration, Windows permissions and taskbar identity are external prerequisites. This matrix establishes no result until performed on the target Windows builds and display configurations.

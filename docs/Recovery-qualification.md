# Recovery qualification

The release checks include simulated taskbars, a separate Native AOT guard process and isolated Windows desktop tests. Destructive tests against a real Explorer session still require a disposable Windows VM.

## Packaged host loss on a disposable Windows runner

[Windows verification](../.github/workflows/verify.yml) runs the [takeover probe](../tools/ProbeTakeover.cs) after the safe-mode checks on a GitHub-hosted Windows Server VM. The probe requires an explicit takeover argument, hosted job context, no previous VeyloraRx instance, no pending session journal and a verified visible Explorer primary. A missing baseline fails the job.

The probe records each visible Explorer taskbar and starts the packaged desktop normally. It requires takeover status, hidden original handles and both journal copies identifying the exact host and captured taskbars. A second launch with `--safe` and an independent `--restore` must each reveal Windows, retire the journal and leave the first host available for explicit Resume. The probe checks ownership again after each Resume.

The probe retains a process handle and checks the [Windows parent process ID](https://learn.microsoft.com/en-us/windows/win32/api/tlhelp32/ns-tlhelp32-processentry32w), session, start time and executable path. Exactly one guard child must match. After terminating that child, the probe requires the original taskbars to reappear and the journal to retire. The host must report `revealed` and keep Windows visible across a further 1.2 seconds before explicit Resume. The guard-loss sample ends at taskbar recovery and journal retirement, before checking the UI's latched state.

After Resume, the same host must hold a new journal and hide the original taskbars. The probe verifies the replacement guard's identity and terminates the host it started. The replacement guard must exit successfully and restore visibility of the same Explorer windows without assistance. The elapsed sample includes process exit and verification. A subsequent independent repair must succeed with no remaining journal. A repair attempted during failure cleanup cannot turn a failed check into a pass.

For a fresh launch, the probe holds the session journal mutex until it observes the desktop singleton and an independent `--restore` process signals Reveal. It releases the mutex within the startup recovery budget and requires a revealed desktop with the original taskbars visible. Explicit Resume must still establish normal guarded ownership.

The probe then holds the same mutex while stopping the verified guard and its host. Both must exit with the original taskbars hidden and the committed journal byte-for-byte unchanged. A new `--restore` process must restore those exact windows and retire the journal. A second repair checks idempotence. Timing includes the first repair process launch, exit and baseline checks.

Two [cold repair scenarios](../tools/Takeover/ColdRepair.cs) repeat the loss of both processes with one damaged journal copy. The probe checks the orphaned file against the captured transaction under an exclusive handle before changing one byte in the primary record on one run and the mirror on the other. It starts two packaged `--restore` commands while holding the journal mutex. Both must succeed after release. The original taskbars and work area must return, the active journal must retire and exactly one new diagnostic file must preserve the damaged bytes. A third repair must leave that file and the restored desktop unchanged.

The probe [reserves Ctrl+Shift+F11](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey) on its own thread before another normal launch. While the chord is unavailable, the host must report `alongside` with the original taskbars visible and no remaining journal. After releasing the chord, the probe requests Reveal and Resume. Once guarded takeover is verified, it checks for held modifiers and [injects the six keyboard events](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput) in one batch. The elapsed sample ends when the original taskbars are visible and the journal is retired. The probe also checks the guard exit code and the visible Resume and Quit controls in the original host process.

A final Resume establishes fresh guarded ownership. The probe requests `quit` during takeover, checks successful exits of both verified processes and requires the original Explorer taskbars and an available emergency shortcut. No independent repair runs on this success path.

This checks the runner's actual shell session. Windows 11 hardware, physical emergency shortcuts and Explorer restart require separate evidence. Never run the takeover probe on a working desktop.

### Packaged startup and indexed search

The hosted job times a default launch through a successful takeover status and validation of the taskbars and journal. A second normal invocation must exit, open Settings in the original process and leave the original guard and both journal records intact.

The interrupted startup scenario runs twice, once with an independent repair and once with a duplicate safe launch. Both must signal Reveal while startup is blocked. After Resume the probe stops its own desktop and guard together. In the second case a fresh `--safe` process must restore Explorer from the abandoned journal, open Search and remain alongside Windows. Clean shutdown must leave the original work areas and taskbars available.

The probe creates two unique empty text files in the disposable runner's Documents folder before safe restart. It queries the first, then the second, then the first again. Each sample begins before launching the packaged command client. The job logs the command reply and the first observation of the exact result title in the visible list owned by that desktop. The first query can include index startup. Timings include process launch and polling overhead. Status checks poll at 200 ms, recovery at 50 ms and panel content at 5 ms. These are observed readiness times. They do not measure compositor presentation or physical input.

## Automated coverage

The guard walks at most 128 taskbar candidates across both classes, including hidden and unverified windows. A repeated handle or an additional candidate invalidates the entire walk before identity checks. Discovery uses a fixed stack buffer and copies only accepted handles to the result. An empty result keeps takeover disarmed.

After guard loss, the host checks for a visible primary taskbar whenever the original capture included one, even if replay matched the original handle. A secondary-only capture still permits recovery without waiting for a primary that was absent at startup. TUnit exercises these cases with synthetic windows and process boundaries. Live Explorer restart timing remains a separate qualification step.

### Interrupting a guard handshake

Release run `d4c8bbea9ba44242a4a8a72b8b6fe559` based on `a3a92da` passed 1,786 TUnit tests across 16 suites without skips. Combined line and branch coverage reached 100% across 309 production files without exclusions. The recovery assembly covered 1,299 lines and 776 branches. The separate Windows x64 [Native AOT process probe](#native-aot-process-probe) passed all 38 scenarios with simulated Explorer surfaces and test-owned child processes.

A synchronous Reveal or Windows session change can run on the owner thread before `RecoverySession.Begin` returns. The host now latches Reveal and sets the same cancellation event used by the guard wait and journal hide checks. It acknowledges that event only once the call unwinds. A nested Resume cannot start a second handshake. The production host reuses its existing session event. Hosts without a supplied event use a temporary manual-reset event for this call.

After a lock notification, the host blocks the Resume button and queued commands until Windows confirms the unlocked session. A failed confirmation keeps Windows controls visible. Unlock invalidates Resume commands queued during the lock. A fresh explicit Resume is still required.

The guard sets its release event before trying to notify the host of an emergency or a stalled UI. Host validation and failed message delivery cannot extend permission to hide another taskbar. The event revokes permission. It does not acknowledge a successful replay or prove that a hung window processed its hide request.

The [interruption tests](../tests/VeyloraRx.Tests/ActivationInterruptionTests.cs) use a private desktop, synchronous window messages and an injected session query. They cover cancellation during guard registration and the first simulated hide, reentrant Resume, disconnect, failed unlock confirmation and queued Resume crossing unlock. Physical session changes and obstruction from a suspended topmost window remain part of the VM checks.

### Other recovery checks

When a simulated appbar removal throws during Reveal or a layout change, the desktop hides its strips and returns taskbar control before the message pump exits with code 1. A shutdown test injects failures on both edges of two displays and checks that the host retires the strips and reports all four errors. The reentrancy test delivers Reveal and Resume inside removal, then verifies a later explicit Resume still works. These checks exercise exceptions from the platform interface. They cannot establish that Explorer honoured a native request.

TUnit uses private desktop windows, simulated Explorer and appbar interfaces, real synchronization handles and temporary journals. The checks include guard rejection, recovery before retry, interrupted writes, a live journal owner, stale cleanup, a failed display callback, reconfiguration and shutdown. They leave the signed-in user's Explorer and taskbar alone.

The desktop checks for pending Reveal after ensuring Explorer is available. A pending request skips guard launch. After launch a single kernel wait observes the exact guard process, its release event, the optional external reveal event and readiness, in that priority order. An exit or cancellation already signaled alongside readiness wins. A null launch result fails immediately. The five-second ceiling still applies when a live guard never responds. The wait leaves the manual-reset events latched. A successful acknowledgement still requires a live guard and a valid snapshot before takeover.

`GuardReadyTests` uses a test-owned child process, real wait handles and a simulated guard peer to exercise timeout, exit, release and independent reveal. A request arriving immediately before acknowledgement or during the post-ready identity check leaves the test taskbars untouched and creates no transaction journal. These tests do not measure real Explorer startup or deliberately interrupt the user's desktop.

A session-local event exists before the host claims its instance. A concurrent `--safe` launch or `--restore` sets it even if the host cannot yet receive messages. The host checks for a request before guard launch, during and after the guard handshake, inside the journal lock after validating each taskbar, after the last hide, before reserving work areas and on health ticks. Once the UI enters Reveal it acknowledges the event and keeps Windows controls visible until explicit Resume. A new event can then interrupt a queued Resume even before the corresponding window message arrives. Each Reveal invalidates older queued Resume commands. A failed rearm leaves the Resume window available for another attempt. A process lookup denied by Windows leaves ownership unresolved. Recovery retains the journal and refuses to mutate that window.

Fault tests cover failures after shortcut registration, interrupted journal writes, invalid process identity, guard health exceptions and a missing shell with Explorer folder processes still present. A private desktop also exercises simulated session lock during takeover. The lock clears the launcher and history and leaves native controls available until explicit resume.

A bad settings file triggers a read-only startup recovery attempt from the backup and then defaults with takeover disabled. Failed local saves due to an external change offer cancellation, reload and explicit replacement. No remote command can confirm an overwrite.

The journal belongs to `%LOCALAPPDATA%\VeyloraRx\recovery\session-<id>.journal`. The guard and desktop use the same process lifetime and window identity checks during replay. A standalone repair request sets the session reveal event and uses [SendNotifyMessageW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendnotifymessagew) to notify the running window without waiting on another thread. It signals the guard through a second event specific to the journal and waits up to seven seconds for acknowledgement, including a five-second allowance for Explorer startup. Even when the acknowledgement event is missing, it sends the signal. The guard uses [MsgWaitForMultipleObjectsEx](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-msgwaitformultipleobjectsex) on the host process handle, release event, repair event and private message queue. A request wakes the guard between UI probes. A bounded batch of 32 messages prevents queue traffic from starving the monotonic probe deadline. A failed wait enters recovery. The request event remains open through cleanup so a second repair request can wait for the same result. The requester verifies journal recovery separately. A busy or unresponsive guard can exceed the deadline. Cold replay only restores validated state for an inactive owner. If both processes disappear before cleanup, run `VeyloraRx.exe --restore`. Startup also tries replay before loading user data. A failed replay or failed heartbeat registration leaves takeover disabled.

Shutdown releases work areas and invokes taskbar recovery before disposing optional observers. Independent repair attempts journal replay before checking whether Explorer needs to start. If Windows rejects startup, repair reports failure. An exited owner or unreadable process handle cannot authorize a new takeover.

The guard resolves the executable identity and opens a process handle with query and synchronization rights. It checks the PID, UTC creation time and exit state on that same handle before requesting the shortcut. Immediately before signalling readiness it revalidates the host window and session, then repeats the handle check. A failed second check releases the shortcut and revokes the handshake. The guard retains the handle for the native exit wait. It rejects a signalled process, a failed status query or a published exit status other than [STILL_ACTIVE](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getexitcodeprocess). Checking the wait result also covers a process that exits with code 259.

The [process tests](../tests/VeyloraRx.Recovery.Tests/GuardOrchestrationTests.cs) start a hidden child and wait for a readiness line. After the guard and host agree on the shared snapshot, the test records intent and hides a simulated surface. Sending a line ends the child without signalling the guard's release event. The guard must wake on process exit, replay the transaction, clear pending intent and release the shortcut. A second case removes the test's own journal and requires the shared snapshot to recover the same surface.

Before acknowledging readiness, the guard records the originally visible taskbars and their Explorer identities in memory. The host compares a fresh capture with the guard's list of handles, primary or secondary roles, process IDs, sessions and creation times. A mismatch prevents takeover. The host rechecks guard health before each hide. It also checks for revocation around each display reservation and rolls back interrupted appbar registration. Each full health check verifies the captured process ID, creation time, session and primary or secondary role for every original taskbar. If an identity becomes uncertain, takeover stops and the journal remains available for retry. Intermediate checks use the process and release event so the number of Explorer queries stays linear in the number of displays.

Before the first mutation, the host registers for process exit on the exact guard object. If the guard exits with a prepared transaction, a worker can replay the journal, request withdrawal of the host window and check Explorer availability without a UI tick. The host invalidates old callbacks before closing or replacing the guard. The desktop thread still owns appbar removal and the Resume window. A suspended process or starved worker pool can delay recovery.

A shared flag marks pending work after the journal has been flushed and before the first hide. A successful restore clears the flag under the journal mutex. If the journal disappears while the flag is set, a surviving participant can recover from the verified snapshot. Losing both processes and the journal removes both copies of this evidence.

The guard also handles failed visibility requests. If journal replay stays pending after a retry or the journal cannot be read, it can show those same surfaces after checking the session, process lifetime and window again. An explicit ownership denial prevents fallback. This path leaves the journal for a later successful replay.

A disconnected monitor can leave a journal entry for a window that no longer exists. Recovery can retire an entry after confirming destruction, a different process ID or an expired lifetime. An ambiguous identity remains pending. A handle can be recycled, so [IsWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-iswindow) alone never authorizes a change. Same-process window reuse remains a qualification case.

If the guard originally captured a visible primary taskbar, successful completion also requires a visible primary owned by the current Explorer shell. The guard polls every 100 ms for up to 50 delays, sharing that budget with shell startup. The shell window handle must match before and after a successful primary visibility probe. A missing or changed handle invalidates that observation. Polling continues within the original budget. If the shell changes during the final primary check before journal retirement, the journal stays available for retry. These checks read replacement window state without changing it. A secondary-only snapshot requires no primary. A timeout withholds acknowledgement. The seven-second request wait is a caller deadline, and a slow replay can consume more time.

## Independent repair after notification failure

When `--restore` can open the guard request but cannot open the completion event, it still signals the request. If Windows reports a notification error, the repair process continues with the journal under the existing mutex. Only an eligible dead owner in the current session can be replayed independently. The guard retains responsibility for any live transaction. Missing acknowledgement keeps the result unsuccessful even when independent replay restores the recorded surfaces. Check the desktop and retry after the listener is available.

The recovery process checks Explorer ownership and starts a missing shell using the same cached absolute image path. If the Windows folder lookup returns an empty or relative path, recovery resolves the image relative to the Windows system directory.

[Focused tests](../tests/VeyloraRx.Recovery.Tests/RepairSignalTests.cs) inject access, I/O, Win32 and wait-handle failures for live and stale owners, check a second repair, and observe a real isolated request event when completion access fails. They use simulated taskbars and never start Explorer. Live session qualification remains separate.

## Native AOT process probe

See [verification results](Verification.md) for the build and the separate TUnit coverage run.

With the journal open and staging changes, one Release win-x64 run passed all 38 scenarios. The probe times from the fixture signal through peer waits and any required orphan repair, before the independent validation pass. Owner exit took 6.19 ms, guard exit during hide took 5.42 ms and both processes exiting took 80.73 ms. Cold repair with either damaged journal copy took 14.74 or 14.82 ms. The delayed live-primary case took 14,866.33 ms including retries. These single observations use simulated shell responses and cannot predict physical taskbar latency.

The Windows pull request workflow publishes the probe separately and requires all 40 scenarios to pass before uploading the preview. It prints a start marker before each case so a timeout identifies the interrupted scenario. Synthetic fixtures remain in the disposable runner's temporary directory and stay out of the preview.

In `both-exit-before-primary` and `both-exit-before-secondary`, the owner waits for the guard's actual fault exit while it holds the journal mutex, then exits before changing the target. Before repair, the coordinator checks for a surviving journal and verifies that exactly zero or one simulated taskbars have been hidden respectively. It checks the recovered state again after a second independent restore. The `release-late-show` case injects a release signal at the guard wait boundary. It exercises the guard response to that signal independently of the owner's release implementation.

Run the [probe](../tools/ProbeRecovery.cs) from the repository root on Windows.

```text
dotnet publish tools/ProbeRecovery.cs -c Release -r win-x64 -o artifacts/recovery-probe
artifacts\recovery-probe\ProbeRecovery.exe --retain-fixtures
```

The retention flag prints each case’s unique temporary folder and preserves it after the run. The coordinator runs an owner process that starts a separate guard. The production guard uses process handles, named events, shared memory and the file journal. The fixture substitutes window validation, physical hotkeys, UI responsiveness, taskbar visibility and Explorer operations. The emergency case posts a synthetic hotkey message directly to the guard thread’s private queue. Surviving originally visible surfaces must be restored, a third initially hidden surface must stay hidden, the journal must be cleared and a repeated repair must succeed. A deliberate exit uses code 23 and bypasses normal disposal.

The following observations come from three Release win-x64 runs on 31 December 2026 using .NET SDK 11.0.100. Timing starts at the coordinator’s observation of the fault phase. It ends after owner exit and the guard completion signal, including cold repair where required. Each cell is a single observation excluding setup, final verification and real desktop interaction. The second run adds retained handle checks. The third also checks the exit status. Both overlapped solution builds. The timing differences cannot be attributed to the checks alone.

| Simulated fault | Earlier run | Handle checks | Handle and exit status checks | Result |
| --- | ---: | ---: | ---: | --- |
| Reveal arrives before guard readiness | 49.75 ms | 280.42 ms | 70.24 ms | Passed |
| Emergency message with failed host notification | 42.09 ms | 224.29 ms | 63.04 ms | Passed |
| First show of the secondary taskbar fails, then succeeds on retry | 140.41 ms | 444.86 ms | 210.41 ms | Passed |
| Both journal show attempts fail, snapshot fallback restores visibility | 205.21 ms | 797.82 ms | 266.83 ms | Passed |
| Owner exits inside the first hide, before the completion marker | 40.09 ms | 167.13 ms | 59.85 ms | Passed |
| Owner exits after takeover | 44.85 ms | 129.26 ms | 57.42 ms | Passed |
| Owner exits after losing the journal | 47.97 ms | 115.26 ms | 59.96 ms | Passed |
| Guard exits while the owner thread is blocked | 64.64 ms | 98.10 ms | 88.89 ms | Passed |
| Guard exits during the first hide, second hide prevented | 56.37 ms | 93.79 ms | 72.65 ms | Passed |
| Guard exits after journal loss while the owner thread is blocked | 47.93 ms | 63.11 ms | 67.81 ms | Passed |
| Secondary handle reused by a replacement while the guard is alive | 48.39 ms | 73.58 ms | 88.69 ms | Passed |
| Secondary handle replaced while the owner waits without checking health | 1443.27 ms | 1596.30 ms | 1314.38 ms | Passed |
| Both handles retire and the new primary appears after its shell window | 1522.84 ms | 1517.83 ms | 1514.24 ms | Passed |
| Independent repair while the owner ignores messages | 51.14 ms | 111.47 ms | 112.06 ms | Passed |
| Three consecutive unresponsive UI probes | 4467.71 ms | 4522.24 ms | 4706.42 ms | Passed |
| Guard and owner exit with an outstanding transaction, coordinator runs cold repair | 47.65 ms | 71.43 ms | 428.54 ms | Passed |

For the two guard exits with a blocked owner the fixture waits for the worker’s withdrawal signal, verifies the child’s actual exit code and checks visibility and journal retirement before any UI health check or disposal. The mid-hide case refuses a second mutation. The simultaneous-loss case holds the journal mutex until owner exit and requires a surviving journal before cold repair. Two cases reuse the secondary handle after takeover. In the first, the owner checks health while the guard is live. In the second, the owner waits for guard completion without checking health, even though the responsiveness probe would report success. The fixture verifies visibility and journal retirement before repeat repair. The original primary must become visible and the secondary replacement must keep its distinct marker. In the delayed-primary case the owner waits for the guard to observe an unavailable primary before making the replacement available. Both retired handles must retain their hidden markers. All cases check the untouched hidden surface and repeat repair. A blocked message pump with real appbars, Explorer replacement and hardware-specific taskbar behaviour still need VM testing.

### Delayed taskbar recovery after owner exit

When a parent exits or releases the guard and immediate repair leaves a pending snapshot, the guard keeps that snapshot for five further attempts. It waits 250 ms, 500 ms, 1 s, 2 s and 4 s outside the journal mutex. These waits total 7.75 seconds. Taskbar operations and shell discovery can add time. A completed restore incurs no extra waits.

Before each wait the guard checks for a newer takeover. Each retry attempts the journal mutex without queuing, then checks the generation, owner, session and window identities before changing visibility. If Explorer continues rejecting the show requests, the guard leaves the durable intent for later recovery. The [snapshot tests](../tests/VeyloraRx.Recovery.Tests/GuardSnapshotTests.cs) exercise transient and persistent failures, lookup exceptions, changed sessions and immediate withdrawal for a newer generation.

The `late-show` process probe exits the owner after hiding simulated taskbars. The secondary rejects both immediate show attempts and the independent fallback. Only the surviving guard can restore it on a later pass. The coordinator checks both surfaces, the fallback marker and journal retirement.

On 31 December 2026, two win-x64 Native AOT runs passed all 29 cases. The delayed show completed in 483.90 ms and 476.13 ms. With the generation check before each wait, the contended `stale-guard` case took 4,197.40 ms and 4,278.09 ms. The first implementation waited 11,992.45 ms and 12,046.02 ms in that case. These times include scheduling and simulated shell behaviour.

### Reveal during takeover

The session checks for a pending Reveal request and a valid guard lease once more after the platform finishes takeover. If either condition prevents activation, the session restores Windows surfaces before returning. A failed lease query also triggers restoration before the error propagates. `ActivationBoundaryTests` injects these events during the final platform call without changing the live desktop.

The process probe sets the manual-reset event during the owner's taskbar identity check after durable intent exists. Any hide fails this scenario. In a second case it signals inside the first simulated hide and rejects any second hide. Both require the original visible surfaces to be visible again, the untouched hidden surface to stay hidden, journal retirement and successful repeat repair. Two win-x64 runs passed all 21 scenarios. From signal through recovery, validation interruption took 45.99 ms and 50.69 ms. Mid-hide interruption took 58.24 ms and 50.07 ms. These are individual observations with simulated windows.

The guard lease and Reveal checks run under the journal lock immediately before the visibility adapter call. Windows can still deliver a request while that call is running. The host checks again as soon as the visibility call returns, including when the call reports failure. After revocation it requests immediate restoration of that identity before writing the completion marker or leaving the journal lock. The ordinary full rollback still runs. A host suspended inside the native call cannot perform this check until it resumes. TUnit exercises both a single taskbar and a pair, verifies the request stays set for the UI and checks a fresh takeover after acknowledgement.

With the post-hide lease check, two win-x64 Native AOT runs passed all 28 scenarios. The coordinator measured 65.95 ms and 73.58 ms for `reveal-during-hide`, and 68.39 ms and 75.14 ms for `guard-exit-mid-hide`. These cases use simulated visibility and real processes.

### Release during unfinished recovery

A host can also complete recovery while the guard checks for Explorer. The guard accepts a transition from pending to retired only for the same generation and with the shell available. A [concurrency test](../tests/VeyloraRx.Recovery.Tests/GuardSnapshotTests.cs) forces both outcomes, with and without a replacement takeover. The first process run during this change stopped at `secondary-replacement`. Its retained fixture had the expected taskbar states and no journal. The test reproduced a missed acknowledgement, though the exact timing of that process run is unknown.

The owner can signal release and then stop responding before it restores Windows. The guard checks for unresolved intent even after this signal. A successful immediate replay skips the delayed attempts. A superseding transaction still stops the old guard.

Two win-x64 Native AOT runs passed all 36 simulated faults. In `release-late-show`, the probe sets the real release event after both simulated taskbars are hidden. The owner withholds UI health checks and disposal. The secondary rejects both initial shows and the emergency show. The guard must restore visibility and retire the journal before the owner proceeds. The two observations were 511.60 ms and 1,219.47 ms.

With a pending shared snapshot, each immediate replay tries the journal mutex without waiting. The second attempt follows a 50 ms delay. If a stalled writer still holds the mutex, the fallback checks the separate admission lock and generation before showing any captured surface. This bounds time spent waiting for that mutex only. File reads and native operations can still take time. The `stale-guard` replacement case took 231.44 ms and 565.37 ms in these runs. These are individual observations under different loads.

[Guard exit tests](../tests/VeyloraRx.Recovery.Tests/GuardExitTests.cs) also inject an access failure during emergency restoration. The surviving host withdraws its UI and retries the pending journal on its worker.

### Recovery without a responsive host

The guard checks that the window still belongs to the expected process in the same session before a health probe and again before posting Reveal. Losing that check revokes takeover without sending the notification. These are point-in-time observations. They cannot distinguish another window created by the same process with the same handle. [TUnit cases](../tests/VeyloraRx.Recovery.Tests/HostLossTests.cs) cover loss before the first probe and during the last failed probe. A [private desktop test](../tests/VeyloraRx.Recovery.Tests/PrivateDesktopTests.cs) sends an independent repair request and requires exactly one reveal message on a real test window. The desktop is never activated.

A lost host window or three failed probes give the guard the same bounded retry responsibility as owner exit. If the original replay and emergency fallback leave the snapshot pending, the guard retries after 250, 500, 1,000, 2,000 and 4,000 ms. Each attempt checks the transaction again, yielding to a replacement owner. Exhaustion retains outstanding intent. The guard withdraws the host and releases the shortcut only once.

Two earlier win-x64 [Native AOT probe](../tools/ProbeRecovery.cs) runs passed all 31 scenarios then implemented. In the two cases below the owner remains alive and waits for guard completion before running a health check or disposing the session. The simulated secondary taskbar rejects both ordinary restore attempts and the emergency show. The probe requires the journal to retire and the original visibility to return. Posting to a reassigned window fails the probe.

| Scenario | Run 1 | Run 2 |
| --- | ---: | ---: |
| Stalled UI with delayed secondary restore | 4,710.89 ms | 5,028.85 ms |
| Lost host window with delayed secondary restore | 1,892.44 ms | 1,854.89 ms |

Times include watchdog detection, deliberate failures and process scheduling during solution verification. The owner and guard processes are real. The window ownership changes and Explorer surfaces are simulated. These runs do not establish latency on a physical display.

### Independent commands during a UI stall

The guard reports an incomplete recovery as soon as its attempt ends. This lets `--restore` and a duplicate `--safe` launch proceed with independent journal and Explorer checks without waiting out a seven-second acknowledgement timeout. Exit code 1 means full recovery could not be confirmed, even if the taskbar is visible. Older guards only signal success, so a caller still waits for that signal or the original deadline. If both outcomes are signalled, failure takes priority.

The packaged probe on a disposable Windows runner repeats the stall with each command. It opens all three events before launching the peer, requires the request within three seconds and gives the peer five seconds after the request to exit. Exactly one outcome must be signalled and the command exit code must agree. Taskbar visibility, stacking and work areas are checked while the UI remains paused. In these two cases the recorded elapsed time includes command startup and exit.

### Repair handles across guard restarts

A repair client can keep a guard's named request or either outcome event alive while a replacement starts. [Windows retains a named event until the last handle closes](https://learn.microsoft.com/en-us/windows/win32/api/synchapi/nf-synchapi-createeventw). Reopening it also preserves its signalled state. An old success signal could therefore let a repair caller return before the new guard finishes.

Each guard must create three fresh events before it signals readiness. It creates the success and incomplete events first and publishes the request last. If any name is still in use, the guard closes its own partial handles, revokes its lease and performs recovery cleanup. It never resets an earlier client's event or signals an outcome through a partial listener. The independent session Reveal latch continues to protect the interval before a listener exists.

If **Resume** coincides with a repair client finishing, Windows controls remain available. Retry **Resume** after the repair client closes. The guard never waits for a stale handle to expire.

TUnit exercises both states of each retained event, a conflicting kernel object and three successive handshakes on one journal. With a live handle from the first guard, the second guard refuses readiness. After the client closes that handle, the third guard accepts a new repair request and signals completion only after restoration. Tests use real Windows event handles with simulated shell operations.

### Confirming withdrawal of shell windows

[ShowWindowAsync](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-showwindowasync) can succeed before the target thread processes a hide request. The guard checks the host PID and [enumerates its UI thread](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumthreadwindows). Only visible Static windows whose [root owner](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getancestor) is the host are targeted. This includes secondary bars, their docks and the launcher. The separate Windows controls window stays available.

Fullscreen yield can hide a strip while its appbar still reserves space. After emergency recovery the guard requests removal of the original host's reservations even when all strips are hidden. A clean host release with withdrawn surfaces skips this extra work. If the guard dies, the surviving host worker checks the retired generation and removes reservations outside the handshake lock. A new takeover cannot reuse the windows during that call. Only visible obstructions require raising Explorer taskbars.

The Native AOT `guard-exit` and `guard-exit-lost-journal` scenarios require simulated removal for the correct host window and process before independent repair. TUnit covers a blocked removal with both hidden and visible strips. Physical fullscreen transitions on multiple monitors still require separate qualification.

Explorer repair runs before the visibility wait. After successful repair, the guard checks immediately and allows ten more checks at 50 ms intervals. If a surface still blocks access, the guard reports failure and withholds the completion signal. The private desktop test suspends message processing, verifies that queued work is insufficient, then pumps the window thread and checks that independent windows remain visible. This does not prove that a permanently stalled host releases its appbar reservations. The guard never terminates that process.

### Emergency recovery without UI acknowledgement

A successful post only queues Reveal. The guard now retains responsibility for pending work after the emergency key, independent repair request, loss of a captured taskbar identity or a failed wait after readiness. It still checks the host window before sending a notification. An explicit release revokes the right to hide taskbars. The shared pending marker records whether repair is still needed. Successful immediate replay incurs no extra delay. If the transaction remains pending, the guard follows the bounded schedule above and rechecks ownership before each mutation.

Two Release win-x64 runs passed all 34 simulated faults. The new scenarios keep the owner alive without UI polling and reject two ordinary show attempts and the independent snapshot show on the secondary taskbar. The guard has to restore the original visibility and retire the journal before the owner continues. The independent request must also receive a completion signal. A failed native wait still returns a guard failure status after recovery.

| Simulated failure | Run 1 | Run 2 |
| --- | ---: | ---: |
| Emergency key, rejected post | 690.47 ms | 483.54 ms |
| Independent request, queued post left unprocessed | 1,255.10 ms | 516.57 ms |
| Guard wait failure after takeover | 887.99 ms | 580.44 ms |

The separate `live-primary` fixture deliberately withholds the replacement until the guard exits. It took 14.97 and 14.90 seconds including the five-second discovery window and the full delayed retry schedule. Its test deadline is now 25 seconds. The independent command still has a seven-second acknowledgement budget, so it can report incomplete recovery while the guard continues. These are process probe timings using simulated surfaces, not physical Explorer measurements.

### Multi-monitor taskbar replay

Windows replay posts a show request to each matching original taskbar in reverse order before waiting for any of them. The journal and emergency snapshot paths share the same confirmation logic. A rejected post keeps recovery pending unless the original window is confirmed gone. Other accepted requests still get checked. Each successful confirmation requires a visible window and a fresh check of the original Explorer lifetime, handle and role. Recovery without a replacement check keeps a missing primary pending.

If Explorer exits during confirmation, the worker can stop waiting on a retired handle within the same pass. For hidden windows it first checks the owning process ID. A missing or changed ID triggers a retirement check. The final poll also checks the process lifetime for hidden windows with the same ID, covering PID reuse. A failed native query leaves the affected surface pending for another poll. A retired secondary can leave the pending set independently. A retired primary still requires replacement discovery before the journal can be retired.

[TaskbarBatchTests](../tests/VeyloraRx.Recovery.Tests/TaskbarBatchTests.cs) exercises 128 simulated taskbars. The test requires all 128 submissions before the first visibility read. It checks the last permitted poll, permanent timeout, a rejected post, a changed identity and a foreign snapshot. The two-window scenarios simulate a lost handle at submission or confirmation while the surviving window takes one poll to become visible. They verify one shared delay for ordinary loss and the full deadline for a reused process ID. The ten 50 ms delays are shared across a pass. Previously 128 unresponsive windows could consume 64 seconds in polling delays alone. The 500 ms budget covers scheduled waits per pass. Native calls, scheduling, retries, lock contention and shell startup add time. Physical display latency remains unmeasured.

### Transient Explorer startup failures

The guard, host and independent repair use the same five-second polling budget. If Windows reports a sharing violation, lock violation or retry request before it creates a process, the worker waits 100, 200, 400, 800 and then up to 1,600 ms between attempts. It checks for an independently restored shell every 100 ms, including during those waits. With a continuous lock, start attempts occur at scheduled offsets of 0, 100, 300, 700, 1,500, 3,100 and 4,700 ms. Native calls and scheduling can add time. Access denial stops attempts. A successful start consumes one of two process starts even when the process handle is unavailable.

Two Release win-x64 Native AOT runs passed all 37 simulated faults. In `shell-after-replay`, the owner exits after hiding both visible taskbars. The simulated shell disappears when the guard retires the journal. The first two starts encounter a lock and the third restores the shell. The coordinator checks the sequence and shell signal before attempting its own repair. The observations were 546.61 ms and 384.34 ms, including process scheduling. No live Windows shell was changed.

Two earlier Release win-x64 Native AOT runs on 31 December 2026 passed all 27 simulated faults. In `locked-shell` the fixture retires the original primary, reports a missing Explorer shell and injects a sharing violation on the first start. The replacement shell and primary appear after the second start. The coordinator observed recovery in 1,403.16 ms and 1,633.90 ms. The clock includes guard detection and scheduling. These runs never started or stopped the real Explorer.

### Snapshot ownership during fallback

After ordinary replay fails, the peer tries to reacquire the journal mutex without waiting. Under that mutex it rechecks the journal owner and ordered window identities before showing anything. A guarded record also requires pending intent from the same shared snapshot. A retired snapshot cannot act on a new guarded transaction even if the host and visible taskbars are identical. When the journal is unreadable or absent, the peer relies on its pending snapshot.

### Stalled journal writer and replacement takeover

Before preparing the durable journal, each takeover reserves a new number in a session-local, journal-specific eight-byte mapping. Both host and guard keep the counter alive. The number assigned to their handshake lives in the unused tail of the existing 4 KiB snapshot. No persistent file format changed. Invalid or exhausted counters prevent a takeover. A cold repair can retire the journal without clearing the old peer's pending flag. The next reservation makes that peer's number stale, even when process and taskbar identities repeat.

A writer holding the journal mutex takes a separate admission mutex only to reserve the next number. If a reveal already holds admission, the takeover fails before writing intent or hiding a taskbar. If the journal mutex is busy, the emergency path tries admission without waiting. It checks pending intent and the current number, revalidates each taskbar identity and holds admission until the visibility calls return. It never takes the journal mutex inside admission. Neither fallback retires the journal. Superseded peers also cannot hide surfaces, replay a journal or finish a deferred primary replacement.

Two Native AOT runs passed all 28 scenarios on 31 December 2026. In `stale-guard`, the owner exited abruptly and the coordinator recovered its journal while the original guard remained alive. The coordinator then prepared a replacement transaction. It held the journal mutex inside a simulated taskbar hide while the original guard resumed. The guard exhausted both journal waits. The test would have made any stale emergency show visible to the coordinator before the replacement could retire its own journal. Both runs preserved the replacement's visibility and restored the original state at the end. The observed 5,369.49 ms and 4,442.63 ms include the deliberate lock contention and process scheduling.

A busy admission mutex prevents a second emergency operation from entering simultaneously. The design cannot cancel a native visibility call already in progress. Real Windows hangs inside a visibility call and mixed-version peer processes remain unqualified. The tests use the same build for every peer.

### Explorer loss during primary discovery

If Explorer exits while the guard or cold repair waits for the original primary taskbar to be replaced, the next poll asks Windows to start Explorer. If the first launch exits or returns no process handle without publishing a shell window, recovery allows ten 100 ms polls for a handoff. It checks any available process handle without waiting and rechecks the shell before restarting. A live process prevents a duplicate launch during continuous absence. Transient launch errors retain their separate backoff schedule. A shell that appeared and disappeared can also trigger a second launch. Recovery starts Explorer at most twice. All attempts share 50 waits of 100 ms. Native calls and scheduling can add time. A launch alone does not acknowledge recovery. If the replacement primary never appears, repair retains the outstanding journal for another attempt.

An inaccessible launcher handle leaves its exit unconfirmed. Recovery keeps checking for a shell on each poll. It retries the process check after 1, 2, 4, 8 and then 16 polls, within the original budget. If Windows confirms exit, recovery rechecks the shell before starting another process. The Native AOT `unreadable-shell-exit` scenario requires one simulated launch and two denied exit checks, with a replacement primary appearing during the second check. TUnit also checks a later handoff, a confirmed early exit and a persistent denial followed by a separate successful journal replay.

An earlier Release win-x64 probe passed all 19 then-current simulated faults on 31 December 2026. In `late-shell`, the owner waits while the guard detects retired taskbars, sees a shell without its primary and then observes the shell disappear. Only a simulated request for the Windows Explorer executable with the journal still present releases the replacement. Neither retired handle may be shown. This took 1,553.22 ms including guard detection in one run. The probe never starts the real Explorer.

TUnit separately covers a denied launch on the last poll, a replacement that crashes during startup, repeated absence, and guard acknowledgement on success and timeout. A real Explorer restart in an isolated Windows session remains part of the matrix below.

### Journal read cost and compatibility

The reader copies at most 8 KiB into a stack buffer and decodes the verified bytes directly. It checks the exact size of a legacy record before reading any taskbar. The guarded reader compares normalized records, including canonical completion flags, and still refuses conflicting valid copies. Preparation validates each identity as it encodes it and writes the complete buffer before a durable flush and atomic publication.

The recovery suite passed 239 tests in Release and again as a win-x64 Native AOT executable. Two consecutive runs of the Native AOT guard probe each passed 37 simulated recovery scenarios with retained fixtures. Mtpunittestmcp reported 1,172 of 1,172 lines and 698 of 698 branches in VeyloraRx.Recovery. The tests compare the output with the original BinaryWriter layout for both formats and reject every truncated prefix of a one-taskbar legacy record. They also verify loss of the default guard lease between Explorer checks.

[ProfileJournal.cs](../tools/ProfileJournal.cs) measures a warm owner check using a real file, a named mutex and a simulated live owner. Each sample warms up 64 times and then checks 2,048 times. The probe verifies every owner check and refuses visibility changes. Three runs per build on this Windows x64 host gave the following results. Times are medians of the three run averages. Allocations are managed bytes on the calling thread per check.

| Taskbars | Original bytes | New bytes | Original µs | New µs |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 4,680 | 432 | 161.54 | 130.45 |
| 8 | 4,960 | 712 | 175.22 | 128.52 |
| 128 | 9,760 | 5,512 | 201.47 | 131.06 |

The baseline used the same probe with recovery sources from `d605561`. Every size saved 4,248 managed bytes per check. The timing includes file access and can vary with system load. These measurements cover journal reads only. Guard startup, shell relaunch and visible taskbar recovery are measured separately.

```cmd
dotnet publish tools\ProfileJournal.cs -c Release -r win-x64 -o artifacts\journal-profile
artifacts\journal-profile\ProfileJournal.exe
```

The probe prints the retained synthetic fixture directory for each run.

### Damaged journal after both peers exit

Guarded takeover now writes two 4,096-byte records to the same staging file. Each contains the original host lifetime, session, ordered taskbar handles, Explorer lifetimes and taskbar roles. Each has its own SHA-256 checksum. A single durable flush and no-overwrite move publish both records before the first hide. The per-window completion byte can change from zero to one after a hide. The reader checks that each marker is binary and treats it as zero when checking the checksum. Replay covers all recorded surfaces because a process can die between hiding a taskbar and writing its marker.

Live takeover requires both copies to agree. A surviving peer can use its independently captured snapshot on a journal error. Cold recovery accepts a single verified record only after the usual owner, session and surface checks. A missing replacement primary still delays retirement. Recovery reads the journal again after waiting for Explorer. On success it preserves a degraded file as `session-<id>.journal.damaged.<unique id>` in the recovery directory. Conflicting verified copies or the loss of both checksums stop disk replay and leave the original file in place.

The checksum detects accidental damage. Process lifetime and window identity checks remain necessary. Both records reside in one file, so losing that file and both live peers still requires manual recovery. Earlier single-record journals retain their original validation rules. Use the current executable for repair after upgrading.

The [journal page tests](../tests/VeyloraRx.Recovery.Tests/JournalPageTests.cs) cover invalid markers, truncated mirrors, conflicting records, a different live snapshot, foreign sessions, active owners, damage during Explorer discovery and a full 128-surface transaction.

Two Release win-x64 Native AOT runs on 31 December 2026 passed all 26 simulated faults. The coordinator waited for both peers to exit during the second hide, injected damage, then ran independent repair. It verified the originally visible taskbars, the unchanged hidden taskbar, byte-for-byte retention of the damaged journal and a second successful repair.

| Injected fault | First run | Second run |
| --- | ---: | ---: |
| First record zeroed | 50.29 ms | 49.83 ms |
| Second record truncated away | 49.80 ms | 48.53 ms |

These elapsed times include process termination, fault injection and fixture checks. Explorer taskbars were simulated.

### Early process exit and cold recovery

Two Release win-x64 Native AOT runs on 31 December 2026 passed all 24 simulated faults. The harness retained its private fixtures. The table shows elapsed time from each fault signal through validation, including the watchdog and intentional delays.

| Scenario | First run | Second run |
| --- | ---: | ---: |
| `early-shell-exit` | 2,638.88 ms | 2,648.54 ms |
| `cold-retry-show` | 139.16 ms | 154.93 ms |

The first scenario starts a real short-lived copy of the probe in place of Explorer. This child exits before supplying a shell. The guard must observe the exit and request a second start while the journal still exists. Only the second simulated launch supplies the replacement primary.

In the second scenario the owner and guard exit during takeover. The first independent attempt to show the secondary taskbar fails. Cold recovery releases the journal mutex, waits 50 ms and tries once more with a zero-timeout lock request. It rereads the transaction and verifies ownership, session and window identities. A busy writer, a live owner or a second failure leaves the journal available for later repair. [Shell retry tests](../tests/VeyloraRx.Recovery.Tests/ShellRetryTests.cs) and [journal tests](../tests/VeyloraRx.Recovery.Tests/RecoveryJournalTests.cs) cover these cases. Neither run changed the interactive Explorer process or taskbars.

### Delayed taskbar visibility after guard loss

When a guard exits, the host worker revokes its lease, tries journal replay, attempts immediate fallback if needed and withdraws the shell UI. If the shared intent marker remains set, it retries after 250, 500, 1,000, 2,000 and 4,000 ms. These are scheduled delays. Native calls and scheduling add time. The worker releases the guard lifetime lock while waiting, so Reveal, shutdown or a replacement handshake can finish. It checks the original guard object and pending marker before accessing the old mapping, then tries the journal mutex without waiting. A changed generation, owner or session denies replay. Exhausted attempts leave unresolved intent available for later repair.

The win-x64 Native AOT probe passed 35 simulated faults twice. In `guard-exit-delayed-show` the guard process exits abruptly. A simulated secondary taskbar rejects both immediate show attempts and the fallback. The surviving worker must restore the originally visible taskbars and retire the journal before any UI health check or disposal. The two runs took 517.66 ms and 694.99 ms. The guard and owner are separate processes. Live Explorer and hardware qualification remain in the matrix below.

TUnit also checks recovery with a missing journal, a primary appearing after the initial discovery deadline, changed session identity, persistent failures, and Reveal or Resume racing a sleeping worker.

### Reveal during taskbar discovery

The guard opens the release event, readiness event and snapshot mapping before it enumerates taskbars. A Reveal request can wake the waiting host immediately. Closing the host's handles during discovery no longer removes those objects from under the guard. If release is already signalled after publication, the guard goes directly to cleanup without acknowledging readiness or entering its watchdog loop. Cleanup still checks restoration and Explorer availability.

The Native AOT `reveal-during-arm` scenario failed twice before this change. Two subsequent win-x64 runs with retained fixtures passed all 38 simulated fault scenarios. The startup case took 20.44 and 13.80 ms from the injected signal to verification. [TUnit](../tests/VeyloraRx.Recovery.Tests/GuardShellWaitTests.cs) also closes the host handles during enumeration and verifies that readiness stays unset.

### Guard exit during primary replacement

After unexpected guard exit, the surviving host worker withdraws the host and polls for a visible replacement primary if the captured primary has gone. It uses the bounded Explorer discovery loop outside the journal mutex. Before retiring the transaction it checks the original owner, captured identities and replacement visibility again under the mutex. A timeout retains the outstanding intent for a future retry. Direct UI Reveal still uses an immediate primary check.

During discovery the worker releases the guard lifetime lock between polls. It verifies the original guard process object under the lock before each shell check or launch attempt and again before accessing the snapshot or completing journal replay. [The race tests](../tests/VeyloraRx.Recovery.Tests/GuardShellWaitTests.cs) pause the first delay, finish disposal or start a replacement takeover, then release the worker. They check that it stops after the first delay and leaves a replacement lease and journal intact. An individual native operation can still delay shutdown. Two win-x64 Native AOT runs with bounded taskbar discovery passed all 38 scenarios each. The simulated `guard-exit-delayed-primary` case took 132.22 and 139.05 ms. The distinct `delayed-primary` case took 1,594.82 and 1,602.20 ms. These measurements include deliberate fixture delays.

The `guard-exit-delayed-primary` probe terminates the guard child after takeover. It withholds the replacement until the host has observed the exit, withdrawn the host, polled for the missing primary and retained the journal. It then waits for the journal to disappear **before** allowing any UI health check, disposal or independent repair. The fixture checks that neither retired handle nor the originally hidden surface was shown. Two Native AOT runs passed all 22 scenarios. This scenario took 160.27 ms and 167.75 ms from the simulated fault to owner exit. The process and journal are real. The Explorer surfaces are simulated.

The journal reader requires both role and completion flags to be zero or one. A pending live snapshot also binds the entire ordered surface list to the handshake. A changed role stops further hides. A readable journal with a different surface list prevents fallback and retains the disputed journal. A damaged redundant record can still use the surviving matching copy and pending snapshot. TUnit covers malformed flags, a valid role changed between hides, delayed worker recovery with and without the journal, and a missing primary that never appears within the polling budget.

### Live primary retry

The fifth Release run passed all 18 process scenarios. In `live-primary` the two original taskbar handles retire after takeover. The owner stays alive and withholds its UI health checks. The guard releases the host and shortcut, waits outside the journal mutex, then exits with status 1 when the verified primary fails to appear. The owner checks the outstanding journal after its guard-exit worker withdraws the host. Only then does the fixture expose a replacement. In that earlier run the next owner health check finished recovery. The worker can now complete this repair independently. Both retired windows and the initially hidden surface remain untouched.

| Scenario | Single observation |
| --- | ---: |
| Replacement arrives while the guard waits | 1,234.34 ms |
| Guard times out, then the surviving owner retries | 7,214.76 ms |
| Both peers exit and cold repair retries after timeout | 6,783.80 ms |

These measurements include deliberate waits and process scheduling during a solution build. The probe runs real owner and guard processes with simulated Explorer surfaces. The delayed case checks journal presence at the first failed visibility probe. The TUnit tests also verify the shared pending marker with a missing journal, denial of a new takeover during unresolved recovery and failure of a final session or visibility check.

### Cold primary retry

A fourth Release run on 31 December 2026 passed all 17 process scenarios. The new `cold-primary` case took 6,697.26 ms, including an intentional timeout of 50 polling intervals at 100 ms each, scheduling overhead and a second repair. Treat this as a single fault-injection observation. The process probe simulates the Explorer window and taskbars.

The owner and guard exit during the second hide. The coordinator reports both old taskbar handles gone. The first repair must see the missing replacement, return failure and leave the journal intact. Once the simulated replacement appears, a new repair must succeed without showing either retired window. A third repair verifies that recovery can safely repeat.

Startup, independent repair and the check before starting a guard replay surviving taskbars before waiting for a replacement primary. Waiting releases the journal mutex. On reacquisition the caller checks the owner lifetime, session, ordered taskbar identities, shell window and primary visibility. A new transaction stays intact. A secondary-only loss does not require a new primary. TUnit tests cover another repair completing during the wait, another owner taking over, changed identities and the shell disappearing again before commit.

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
- **Guard crash**. With takeover active terminate only the `--guard` child. With the UI responsive, allow at least two seconds for the one-second health timer. Confirm Windows controls return and the Windows controls surface appears. Select Resume VeyloraRx and check guard creation and takeover. Repeat with only the desktop UI thread suspended. Check whether the worker restores each original surface without a timer tick. Record work areas, remaining overlays, independent repair results, and whether the Resume control returns when dispatch restarts.
- **Explorer restart**. With takeover active restart Windows Explorer from Task Manager. Confirm the desktop reveals Windows controls and offers resume. Repeat with the UI thread suspended. Check for restoration on the guard’s next identity probe and record when the new shell window and primary taskbar become usable. Resume the UI thread. Confirm Explorer is usable and verify a fresh guard and taskbar snapshot after resume.
- **Settings**. Toggle Start in takeover mode off, quit and relaunch. Confirm Windows taskbars remain available. Toggle it on, quit and relaunch and confirm guarded takeover. Use Reload settings from disk after an external settings edit and record the displayed value. Check that recovery actions leave the saved preference unchanged.
- **Safe mode**. Quit all VeyloraRx instances and start `VeyloraRx.exe --safe` with takeover enabled in saved settings. Confirm Search opens and Explorer taskbars stay available. Quit and start normally to verify the saved takeover preference remains intact.
- **Guard readiness failure**. Reserve Ctrl+Shift+F11 with a separate VM test utility before starting VeyloraRx with takeover enabled. Confirm the taskbars remain available and VeyloraRx reports that recovery was not ready. Release the key and retry after restarting VeyloraRx.
- **Standalone repair**. With VeyloraRx stopped and Explorer taskbars hidden in the VM, run `VeyloraRx.exe --restore`. Record its exit code and confirm Explorer and taskbars become available. Repeat when Explorer is absent and record whether it starts within the bounded wait.
- **OS access**. After each recovery case verify Start, Task Manager, Settings, File Explorer, keyboard input and taskbars on each display. Check that sign-out and sign-in remain accessible. Record any access that depends on the VM console.

## Boundaries

The guard captures taskbars visible at activation. Both the guard and standalone repair verify journal ownership and taskbar identities. A stale handle alone never authorizes a visibility change. Record the initial visibility and auto-hide settings so changes are detectable.

The guard monitors parent process exit and its emergency key. It also uses [bounded window messages](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendmessagetimeoutw) to check the UI about every 1.5 seconds. Three successive failures request recovery. Timing varies with load. A hung thread may delay hiding its windows or showing Resume. The guard-exit worker can restore taskbar visibility independently. Appbar removal and displaying Resume require the desktop thread to run. Explorer, hotkey registration, Windows permissions and taskbar identity are external prerequisites. This matrix establishes no result until performed on the target Windows builds and display configurations.

## Reused taskbar handles

When a captured handle still belongs to the original Explorer process, recovery checks the window class before retiring the original taskbar. A different class confirms handle reuse. A failed class query or uncertain process lifetime leaves the journal pending. Recovery never shows an unrelated window. A retired primary still requires a verified visible replacement before the journal can be removed.

The [private window test](../tests/VeyloraRx.Recovery.Tests/PrivateWindowTests.cs) uses an invisible standard window in the same process as the recorded identity to model a reused handle. It checks journal retention while the replacement primary is absent and retirement after a simulated replacement appears. [Native policy tests](../tests/VeyloraRx.Recovery.Tests/NativeRecoveryPolicyTests.cs) cover both taskbar classes, a changed role and a failed class query. Actual handle reuse during an Explorer restart remains a live Windows qualification case.

## Host release failures

Reveal and the guard exit callback revoke the host's local permission to hide taskbars before signalling the shared release event. If Windows rejects the signal, the host records a warning and continues journal replay, host withdrawal and Explorer checks. Resume retries the signal if the previous guard is still alive. A new handshake must wait for that guard to exit. If the event remains unusable and the guard stays alive, Windows retains control.

[Guard release tests](../tests/VeyloraRx.Recovery.Tests/GuardReleaseTests.cs) inject access, I/O, native and disposed-handle errors with two simulated taskbars. They check the lease inside the failing signal, both visible-state restorations, host withdrawal, journal retirement and refusal to reacquire while the old guard is still running. These tests use private kernel objects and a simulated guard lifetime. Physical desktop recovery still needs isolated Windows qualification.

## Guard queue priority

The guard consumes up to 32 ordinary posts per pass. If the batch fills, a filtered queue check finds an outstanding recovery hotkey before a due UI probe. A quit message also requests restoration. After validating the owner and taskbars, the guard checks the independent request event and its private queue again. A request arriving after this check can wait for the current null message to return.

The private desktop test posted 64 ordinary messages followed by a synthetic hotkey. The first pass detected the hotkey, leaving ordinary traffic for the next pass. Separate tests raised a repair event or a hotkey during the final identity check. Both skipped the UI probe and notified the host once.

All 241 Recovery TUnit tests passed in Release and as a win-x64 Native AOT executable. Managed coverage reached 1,175 of 1,175 lines and 704 of 704 branches. The separate Native AOT probe passed 38 scenarios, including `queued-quit` with a responsive owner and `hotkey-late-show` with delayed replay. Both inject 64 ordinary posts before the urgent message. The probe uses simulated taskbars and leaves live Windows controls alone.

### Interrupting a stalled UI probe

Each null message requests a 50 ms timeout. A responsive owner needs one send. After a timed failure, the guard checks release, independent repair, the private queue and ownership before retrying. A failed send with no elapsed clock tick ends that observation immediately. The guard starts no more than six sends per observation and stops retrying once it observes 300 ms elapsed. Native scheduling can add time. Three failed observations still trigger automatic recovery, and a successful send resets the count.

[Probe emergency tests](../tests/VeyloraRx.Recovery.Tests/ProbeEmergencyTests.cs) inject a hotkey, repair, release or owner loss during the first, third and sixth sends. [Budget tests](../tests/VeyloraRx.Recovery.Tests/ProbeBudgetTests.cs) check early returns, late scheduling and a responsive final send. [The hidden window test](../tests/VeyloraRx.Recovery.Tests/PrivateWindowTests.cs) uses a real Windows null message on an unpumped test window with a simulated repair request and clock. It checks the send count. The [hosted takeover probe](../tools/ProbeTakeover.cs) also runs three stalls with the real packaged host and guard. It validates the primary bar's process, session and thread against the retained desktop process. It checks the [open thread handle](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getprocessidofthread) before [pausing the UI thread](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-suspendthread) and [undoes the pause](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-resumethread) in a finally block. Only use the disposable hosted VM for these checks.

The first stall waits for the watchdog. The second injects Ctrl+Shift+F11 and requires recovery before three failed probes could have occurred. These two samples end when the same Explorer taskbars are visible and the journal has retired. The UI remains paused until the guard exits. The probe checks for a successful exit only when the host surfaces have withdrawn. If any remain visible the guard must report incomplete recovery. After resuming the UI, the probe requires latched Reveal, visible Resume and Quit controls, withdrawal of the original bars and a successful new takeover. When withdrawal times out after successful replay, the guard asks Windows to bring the original visible Explorer taskbars to the [front of their existing stacking group](https://devblogs.microsoft.com/oldnewthing/20051121-10/?p=33263). Each request rechecks session, handle, Explorer lifetime, taskbar role and transaction generation. The [asynchronous placement](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos) preserves size, position and activation and does not show hidden windows. The guard still reports incomplete withdrawal. After guard exit the runner allows up to two seconds for all original taskbars to appear above the suspended host's visible windows in the actual window stack. The taskbar visibility timing excludes this separate stacking check.

The third stall stops only the verified guard child immediately after pausing the UI. The surviving host's exit callback must restore the original taskbars, retire the journal, bring the originals above the paused desktop and return the monitor work area to its baseline before the probe resumes the thread. The callback checks the active guard identity and retired journal before placement. It removes reservations outside the handshake lock. If Explorer blocks that call, Resume cannot reuse the strips until the callback finishes. [Guard exit tests](../tests/VeyloraRx.Recovery.Tests/GuardExitTests.cs) hold the removal open, check that Resume fails promptly and then verify a new takeover after cleanup.

If the lease is still current and the original host identity matches, the guard also requests [appbar removal](https://learn.microsoft.com/en-us/windows/win32/shell/abm-remove) for nonactivating Static strips owned by that primary window, including hidden strips. The guard uses a background thread only on this timeout path. It waits up to two seconds because Explorer can broadcast placement changes to other appbars. This happens after taskbar restoration, outside the journal lock. The resumed desktop still releases its own reservations normally.

The runner captures [monitor work areas](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-monitorinfo) before launch. Each stall must start with a changed work area. Before releasing the UI thread, the runner checks that every original display has its original work rectangle, with unchanged identity, bounds and DPI. It checks again after Reveal and exercises a fresh reservation on the next Resume. This does not establish physical multi-monitor behavior or guarantee that a frozen window disappears.

## Adjusted appbar reservations

When another toolbar occupies part of an edge, Explorer can grant a shorter or displaced rectangle. VeyloraRx sizes the header controls to that rectangle and keeps the themed dock within it as running tasks change. Changes to dock capacity also update the window picker’s overflow count. Nested position notifications cannot apply stale geometry. A reservation released during negotiation cannot move its window afterward.

A grant must fit the selected display and provide at least the requested thickness. If a later negotiation fails validation or Windows rejects positioning, VeyloraRx releases its reservations and reveals Windows controls. Choose **Resume** to retry after the layout settles. An unexpected exception during negotiation also triggers Reveal before the native callback requests shutdown.

The private desktop tests use a simulated screen to the left of the primary, a 64-pixel edge displacement and widths of 200 and 960 pixels. They inspect window bounds and picker captions across the Windows, Mac and Plasma families. Tests also cover a collapsed rectangle, an off-screen rectangle, a native failure, unexpected shutdown and successful retry. All 22 layout tests passed in Release and as a published Windows x64 Native AOT executable. Physical monitor seams, mixed DPI and live Explorer arbitration still need hardware qualification.

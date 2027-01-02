# Testing a Windows x64 preview

Use a disposable Windows 11 x64 VM with a checkpoint, an independent console and a standard test account. Keep the host desktop out of the test. Start with Explorer running, a visible taskbar and no existing VeyloraRx instance. Leave Windows protection enabled.

## Check the build

1. Choose a successful **Windows verification** run for a proposed merge you have reviewed and trust. Record the run URL and checked-out commit. Under **Artifacts**, download `VeyloraRx-win-x64.zip` within seven days.
2. In Command Prompt, run `certutil -hashfile VeyloraRx-win-x64.zip SHA256`. Compare the digest with the packager's SHA-256 line in the verification step. Stop on a mismatch or a security warning. This checks transfer integrity. The preview is unsigned.
3. Extract to a fresh local folder. Open Command Prompt there. For the clean-machine check, use an image without a separately installed .NET SDK or modern .NET runtime. Record the Windows build and any launch errors.

## First session

1. Run `VeyloraRx.exe --safe`. Always supply this flag on first launch. A normal launch requests taskbar takeover.
2. Run `VeyloraRxCtl.exe status --json`. Confirm the mode is `alongside` and that Start, the desktop and the taskbar still work.
3. Try `VeyloraRxCtl.exe search calculator` and dismiss the launcher. Run `VeyloraRxCtl.exe files window`, open a second window with Ctrl+N and browse a synthetic test folder. Check that changes to test files appear in both windows.
4. Run `VeyloraRxCtl.exe quit`. Confirm the session closes and Explorer remains responsive. Record any delay, unexpected desktop change or missing control.

## Recovery

If a command times out, check the state before repeating it. If the shell becomes unresponsive, press Ctrl+Shift+Esc and use **Run new task** in Task Manager. Enter the full quoted path to `VeyloraRx.exe` followed by ` --restore`. If Explorer is absent, use **Run new task** to start `%WINDIR%\explorer.exe`. Check that Start and the taskbar respond. If Windows stops responding, use the external console to revert the VM checkpoint.

Keep forced crashes, takeover and guard termination in the separate [recovery qualification procedure](Recovery-qualification.md). Report the step, build, elapsed time, observed result and whether recovery worked. Remove personal paths and file names from any report.

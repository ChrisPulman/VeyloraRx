# Settings saves and startup repair

VeyloraRx stores editable preferences in `settings.json`. If another VeyloraRx process is saving, the current save fails immediately. Retry after the other writer finishes. If the file has changed, reload the newer preferences or explicitly choose to overwrite them. Both operations use the same validation rules.

The empty `settings.json.lock` file can remain beside the preferences. Windows releases the exclusive handle when the writer exits, including after an interruption. Its presence alone never blocks another save. A partial temporary file is ignored at startup.

## What survives a failure

- Ordinary replacement preserves the previous revision in `settings.json.bak`.
- When startup cannot read the primary, VeyloraRx uses the validated backup or defaults and disables takeover. Explicit repair preserves the backup and retains the displaced primary as `settings.json.replaced.<unique ID>`.
- The UTF-8 output must fit the same 1 MiB limit enforced at startup. An oversized save leaves the previous preferences and backup untouched.

Each cooperating writer holds the exclusive handle through staging, a durable flush, the final revision check and atomic publication. Explicit overwrite skips the revision comparison but still requires the handle. Independent editors can change the file between the final check and replacement. The local tests do not establish behavior across separate sign-ins, redirected profiles or network filesystems.

## Verification

The nine settings TUnit tests passed in Release and again as a published win-x64 Native AOT executable. Mtpunittestmcp recorded 258 of 258 lines and 221 of 221 branches for VeyloraRx.Settings in the Release run.

Three runs of the [Native AOT process probe](../tools/ProbeSettings.cs) passed on local Windows storage. A child held the writer handle and flushed an incomplete staging file, then exited without unwinding its handles. The parent rejected the busy save and successfully saved after exit. A second child published first and the stale parent refused to overwrite it. A final synchronized race produced exactly one successful writer and a byte-identical backup of the prior revision.

```cmd
dotnet publish tools\ProbeSettings.cs -c Release -r win-x64 -o artifacts\settings-writers
artifacts\settings-writers\ProbeSettings.exe
```

The probe prints the location of its retained synthetic preferences. It does not open the user's settings.

# Settings saves and startup repair

VeyloraRx stores editable preferences in `settings.json`. If another VeyloraRx process is saving, the current save fails immediately. Retry after the other writer finishes. If the file has changed, reload the newer preferences or explicitly choose to overwrite them. Both operations use the same validation rules.

The empty `settings.json.lock` file can remain beside the preferences. Windows releases the exclusive handle when the writer exits, including after an interruption. Its presence alone never blocks another save. A partial temporary file is ignored at startup.

## What survives a failure

- Ordinary replacement preserves the previous revision in `settings.json.bak`.
- When startup cannot read the primary, VeyloraRx uses the validated backup or defaults and disables takeover. Explicit repair preserves the backup and retains the displaced primary as `settings.json.replaced.<unique ID>`.
- The UTF-8 output must fit the same 1 MiB limit enforced at startup. An oversized save leaves the previous preferences and backup untouched.

Each cooperating writer holds the exclusive handle through staging, a durable flush, the final revision check and atomic publication. Explicit overwrite skips the revision comparison but still requires the handle. Independent editors can change the file between the final check and replacement. The local tests do not establish behavior across separate sign-ins, redirected profiles or network filesystems.

## Repeated preferences

Repeating the current settings keeps the previous recovery point intact. VeyloraRx checks all validated fields, including the order and spelling of pinned identities. It acquires the writer handle and checks the primary file against the exact bytes it loaded, in blocks of up to 4 KiB. A matching revision needs no serialization, staging, flush or replacement. This also preserves the formatting of a hand-edited file. A competing writer can still block a repeated save, and an external change still requires conflict resolution.

The first save creates the primary even when it contains only defaults. Explicit overwrite still publishes the requested revision so that startup repair can replace a damaged primary.

The table shows three local win-x64 Native AOT runs per build. Each used a new synthetic settings directory, one warm-up save and 100 timed identical saves after the writer race. Allocations cover the calling thread. The probe checked the backup against the bytes saved before warm-up.

| Settings store | Time for 100 saves (ms) | Median (ms) | Managed bytes per save | Prior backup intact |
| --- | --- | ---: | ---: | ---: |
| Before, `e4dccd4` | 245.33, 256.92, 260.03 | 256.92 | 2,808 | 0 of 3 |
| With repeat detection | 9.54, 8.86, 8.43 | 8.86 | 672 | 3 of 3 |

These measurements cover local preference storage only. Shell redraw, CLI round trips and redirected profiles require separate measurements.

## Verification

The 12 settings TUnit tests passed in Release and again as a published win-x64 Native AOT executable. Mtpunittestmcp recorded 284 of 284 lines and 231 of 231 branches for VeyloraRx.Settings in the Release run.

Three runs of the [Native AOT process probe](../tools/ProbeSettings.cs) passed on local Windows storage. A child held the writer handle and flushed an incomplete staging file, then exited without unwinding its handles. The parent rejected the busy save and successfully saved after exit. A second child published first and the stale parent refused to overwrite it. A final synchronized race produced exactly one successful writer and a byte-identical backup of the prior revision.

```cmd
dotnet publish tools\ProbeSettings.cs -c Release -r win-x64 -o artifacts\settings-writers
artifacts\settings-writers\ProbeSettings.exe
```

The probe prints the location of its retained synthetic preferences. It does not open the user's settings.

# Clipboard privacy

History is off by default. When enabled, VeyloraRx keeps up to 50 text entries in memory, including pins. If every entry is pinned, new captures are refused. Clearing history drops retained references. It cannot erase every copy of an immutable string or revoke search results a caller already holds.

## Capture rules

1. Session monitoring must be registered and Windows must report an active, unlocked session. Any session change shuts the gate and clears all entries, including pins. Only a confirmed unlock can reopen it. A newer event invalidates an outstanding unlock check.
2. The shell records the [Windows clipboard sequence number](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getclipboardsequencenumber) on a successful write. Monitoring skips a matching sequence or an unavailable sequence. This check does not affect explicit reads.
3. Check [producer formats](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats) before requesting Unicode content and again before copying text into managed memory. Reject file selections, `ExcludeClipboardContentFromMonitorProcessing` and `Clipboard Viewer Ignore`. If `CanIncludeInClipboardHistory` is present, require an accessible four-byte value of one. Reject registration failures.
4. A clear, a session transition or a newer capture invalidates an outstanding read. This also applies when the session locks and unlocks before the original reader returns.

## Future features

These proposals are disabled. Each requires its own consent and tests before release.

| Feature | Proposed behavior | Release checks |
| --- | --- | --- |
| Images | Require a separate image opt-in. Apply the text privacy policy first. Validate dimensions, stride and total decoded size using checked arithmetic. Decode on a bounded worker and discard stale results. | Truncated input, oversized images, overflow, lock during decoding and cancellation under memory pressure. |
| Encrypted persistence | Require separate consent for disk storage under the user's local application data. Use user-scoped Windows data protection for content, previews and searchable metadata. Write only protected data to temporary files and backups. On protection failure keep the store closed. | Failed protection, unreadable records, interrupted replacement and a different Windows account. Other processes under the same account remain in scope for disclosure. |
| Retention | Start with 200 unpinned items, 30 days and 512 MiB total. Pins bypass age and count only. Reject new items and explain when pins exhaust the byte limit. Keep stopping capture separate from erasing stored history. | Boundary sizes, full pinned store, clock changes, interruption during pruning and explicit erase including previews and backups. |
| Safe paste | Require an explicit paste action. Remember the intended foreground window and its process lifetime. Check focus, identity and session again immediately before delivery. Offer Copy if any check fails. Never repeat a timed-out paste. | Window reuse, focus change, elevated targets, lock between selection and delivery, unavailable identity and clipboard contention. |

## Verification

All 57 clipboard tests passed in Release and again as a win-x64 Native AOT executable. Mtpunittestmcp reported 293 of 293 lines and 186 of 186 branches in VeyloraRx.Clipboard. The tests used synthetic text, owned native buffers and simulated session callbacks. They did not inspect or replace the user's clipboard.

After warm-up, 1,024 iterations of duplicate rejection, missing pin and remove requests and empty searches allocated zero managed bytes on the test thread. The reader returned a cached string. This measurement excludes native clipboard retrieval and allocation of new text.

Real session transitions and slow or delayed rendering by third-party software still require isolated Windows testing. A synchronous native read can delay the message thread until the producer responds.

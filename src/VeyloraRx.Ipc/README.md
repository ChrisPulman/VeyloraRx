# Local shell transport

Host `new IpcServer(handler).RunAsync(shutdownToken)` on a worker. The handler has type `Func<IpcRequest, CancellationToken, ValueTask<IpcResponse>>`; marshal state reads and mutations to the UI lane, validate command-specific arguments and revisions, and return a safe textual result. Supported response statuses are `ok`, `handed_off`, `pending`, and `error`. Do not include notification bodies, clipboard content, passwords, or private feed addresses in results or errors. The transport never executes commands itself.

`IpcClient.SendAsync(request, cancellationToken)` performs one exchange and never retries. Protocol version is 1. The endpoint combines the current user SID, token authentication identifier and Windows session ID. Explicit pipe ACLs allow the current user and deny network principals. The client also requires a current-user server and queries the connected server's Windows session before writing any request bytes. An unavailable or different server session fails closed with `UnauthorizedAccessException`. The server checks the client session. These checks establish local user and session boundaries; they do not authenticate a particular executable running as that user. First-instance protection rejects a duplicate host. No elevation or broker is involved.

Frames use a four-byte little-endian length and explicit AOT-safe UTF-8 JSON, limited to 64 KiB. Unknown and duplicate object members are rejected. Eight client lanes and eight outstanding callbacks are allowed, with a five-second deadline per exchange. Handlers must honor cancellation and must not begin a delayed mutation after cancellation; a timeout cannot retract an action already handed off. Even an uncooperative handler retains its callback slot until completion, preventing unbounded callback accumulation. Unexpected handler failures stop the remaining lanes and propagate to the host promptly.

The client help and parser share an ordered catalogue. Both endpoints validate the topic before dispatch. The desktop uses the parsed topic to open each panel. `performance`, `pins` and `plans` accept no arguments. They return `Performance`, `Pins` and `Plans` respectively. `dock` remains an alias for `pins`. With no arguments, `timer`, `todo` and `event` also open Plans.

Text commands and discovery filters accept at most 128 arguments and 1,024 UTF-16 code units including the spaces inserted between arguments. Supplied text must contain a non-whitespace character and cannot contain NUL, CR or LF. To request an unfiltered listing, omit the filter. Preference updates accept a single value under the same text rules. The CLI returns exit code 2 and `invalid_usage` for these syntax errors before contacting the shell.

With arguments, `todo`, `event` and `timer` must create their named item type. For example, use `todo Review notes`, `event Planning tomorrow 12:00` or `timer 15 Break`. An event needs a valid date and time or an all-day date. Separate a numeric date from its title with a space. Use `event` for dated appointments and `todo` for tasks. A mismatch returns `unsupported` and leaves the plan file unchanged. The interactive Plans editor continues to infer the type from the input.

The `files` topic opens the compact launcher panel. Its only accepted argument is `window`, which creates a fresh modeless Explorer window in the running shell. All windows share one drive catalog. The command accepts no paths.

The `folder` topic accepts exactly one ID of up to 32 lowercase ASCII letters or hyphens. The host checks the [Explorer destinations](../../docs/Windows-access.md#explorer-destinations) before dispatch. Unknown IDs, paths and raw URIs cannot reach Explorer. Success returns `handed_off` and the ID. Windows owns display of the result. The `quit` and `stop` replies also use `handed_off` because shutdown follows delivery.

An invalid frame length closes only that connection. A partial frame consumes the same five-second deadline as a complete request. The server checks the Windows session of every connected client against the fixed process session. The current user and logon identifier are resolved separately when naming the endpoint.

If all eight handlers remain occupied after a timeout, the listener returns a correlated `busy` error immediately. Each slot becomes available when its handler returns.

The desktop retains at most eight commands waiting for the UI thread. A request that expires while waiting keeps its place until the UI consumes the callback and skips execution. Once execution starts, a client timeout can leave the outcome unknown. Check the resulting state before retrying. A full or stopped queue returns an error with code `busy` and the request ID. Shutdown releases queued arguments and wakes callers. For emergency recovery, `VeyloraRx.exe --restore` remains independent of this queue.

The client accepts only the four documented statuses. An `error` requires a code and message, and successful replies cannot carry error details. The CLI returns exit code 1 and `protocol_error` for malformed, mismatched or truncated replies. Check the resulting state before repeating an action.

When the serialized result exceeds 65,536 bytes, the server sends a correlated `response_too_large` error. Only that error reaches the delivery callback. If a rejected request has an overlong identifier and even its rejection exceeds the limit, the server closes the connection without reporting delivery. Other connections remain available. Both writers pass the JSON buffer directly to the framing code.

The optional delivery callback is invoked only after the response has been written and the client closes its pipe end. Extra client bytes, a timeout or a failed write do not trigger that callback. This supports orderly shutdown after replying without treating a queued write as completed delivery.

`VeyloraRxCtl help` and `version` work locally; `--json` emits one envelope. Recognized topics are forwarded to the host. Host composition supplies topic support, destructive-action confirmation, offline settings handling, launch handling, pagination and pending-operation IDs. Unsupported topics must return an explicit error. PATH and profile changes are never performed automatically.

Exit codes: 0 for `ok`, `handed_off` or `pending`; 1 for operational failure; 2 for an unknown topic. The transport exposes low-level framing to its test assembly only.

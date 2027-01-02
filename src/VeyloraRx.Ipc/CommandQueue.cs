// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Ipc;

/// <summary>Limits retained commands independently of transport timeouts.</summary>
internal sealed class CommandQueue
{
    /// <summary>Serializes admission and posting with owner shutdown.</summary>
    private readonly Lock _gate = new();

    /// <summary>Entries in the exact order their callbacks were posted.</summary>
    private readonly Queue<(IpcRequest Request, CancellationToken Token, long Generation, TaskCompletionSource<IpcResponse> Reply)> _pending = new(IpcServer.ClientLimit);

    /// <summary>Nonblocking post to the owner's inbox.</summary>
    private readonly Action<Action> _post;

    /// <summary>Command handler restricted to the owner thread.</summary>
    private readonly Func<IpcRequest, long, IpcResponse> _execute;

    /// <summary>Reused callback that captures no request data.</summary>
    private readonly Action _dispatch;

    /// <summary>Admission closes before detaching the inbox.</summary>
    private bool _stopped;

    /// <summary>Initializes a new instance of the <see cref="CommandQueue"/> class.</summary>
    /// <param name="post">Schedules a callback on the owner thread.</param>
    /// <param name="execute">Executes an accepted command on the owner thread.</param>
    internal CommandQueue(Action<Action> post, Func<IpcRequest, long, IpcResponse> execute)
    {
        _post = post;
        _execute = execute;
        _dispatch = Dispatch;
    }

    /// <summary>Reserves a slot until the owner consumes the callback, including on timeout.</summary>
    /// <param name="request">Validated command.</param>
    /// <param name="generation">Reveal generation on arrival.</param>
    /// <param name="token">Transport deadline.</param>
    /// <returns>A synchronous rejection or the pending command result.</returns>
    internal ValueTask<IpcResponse> Submit(IpcRequest request, long generation, CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return ValueTask.FromCanceled<IpcResponse>(token);
        }

        TaskCompletionSource<IpcResponse>? reply = null;
        lock (_gate)
        {
            if (!_stopped && _pending.Count < IpcServer.ClientLimit)
            {
                reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
                _pending.Enqueue((request, token, generation, reply));
                _post(_dispatch);
            }
        }

        return reply is null ? new(Reject(request)) : new(reply.Task.WaitAsync(token));
    }

    /// <summary>Releases pending request data and completes waiters before owner shutdown.</summary>
    internal void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            while (_pending.TryDequeue(out var item))
            {
                _ = item.Reply.TrySetResult(Reject(item.Request));
            }
        }
    }

    /// <summary>Reports refusal without echoing command arguments.</summary>
    /// <param name="request">Rejected request.</param>
    /// <returns>Correlated error.</returns>
    private static IpcResponse Reject(IpcRequest request) =>
        new(request.RequestId, "error", Error: new("busy", "The desktop cannot accept another command."));

    /// <summary>Consumes one entry on the owner thread, executing outside the admission lock.</summary>
    private void Dispatch()
    {
        (IpcRequest Request, CancellationToken Token, long Generation, TaskCompletionSource<IpcResponse> Reply) item;
        lock (_gate)
        {
            if (!_pending.TryDequeue(out item))
            {
                return;
            }
        }

        if (item.Token.IsCancellationRequested)
        {
            return;
        }

        IpcResponse response;
        try
        {
            response = _execute(item.Request, item.Generation);
        }
        catch (Exception exception)
        {
            response = IpcServer.HandlerFailure(item.Request, exception);
        }

        _ = item.Reply.TrySetResult(response);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace VeyloraRx.Ipc.Tests;

/// <summary>Checks the entire closed JSON schema and AOT-safe wire representation.</summary>
public sealed class JsonTests
{
    /// <summary>Read-only command topic.</summary>
    private const string StatusCommand = "status";

    /// <summary>Failure status on the wire.</summary>
    private const string ErrorStatus = "error";

    /// <summary>Argument-free commands reuse the empty array without treating absent arguments as valid.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task EmptyArgumentsReuseStorage()
    {
        var request = new IpcRequest(1, "query", StatusCommand, []);
        var parsed = IpcJson.ParseRequest(IpcJson.SerializeRequest(request));
        await Assert.That(ReferenceEquals(parsed!.Arguments, Array.Empty<string>())).IsTrue();
        var missing = IpcJson.ParseRequest(IpcJson.SerializeRequest(request with { Arguments = null! }));
        await Assert.That(missing!.Arguments).IsNull();
    }

    /// <summary>Checks the exact wire limit and that impossible replies need no JSON buffer.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ReplyFrame_RejectsImpossibleResultsBeforeAllocating()
    {
        var limit = IpcProtocol.MaximumFrameLength;
        var empty = new IpcResponse("bound", "ok", Result: string.Empty);
        var capacity = limit - IpcJson.SerializeResponse(empty).Length;
        var exact = empty with { Result = new('a', capacity) };
        var bytes = IpcJson.EncodeReplyFrame(exact);
        await Assert.That(bytes.Length).IsEqualTo(limit);
        await Assert.That(IpcJson.ParseResponse(bytes)).IsEqualTo(exact);
        await Assert.That(IpcJson.EncodeReplyFrame(empty with { Result = new('a', capacity + 1) }).IsEmpty).IsTrue();

        var huge = empty with { Result = new('a', limit) };
        var before = GC.GetAllocatedBytesForCurrentThread();
        var rejected = IpcJson.EncodeReplyFrame(huge);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(rejected.IsEmpty).IsTrue();
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Retains all request and reply fields including Unicode and revisions.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RoundTripsEveryField()
    {
        const long Revision = long.MaxValue;
        const string Identifier = "identifier";
        var request = new IpcRequest(1, Identifier, "search", ["日本語", "quoted\"", null!], Revision);
        var parsed = IpcJson.ParseRequest(IpcJson.SerializeRequest(request));
        await Assert.That(parsed!.RequestId).IsEqualTo(request.RequestId);
        await Assert.That(parsed.Command).IsEqualTo(request.Command);
        await Assert.That(parsed.Version).IsEqualTo(request.Version);
        await Assert.That(parsed.ExpectedRevision).IsEqualTo(Revision);
        await Assert.That(parsed.Arguments.AsSpan().SequenceEqual(request.Arguments)).IsTrue();
        var response = new IpcResponse(Identifier, ErrorStatus, Revision, "safe display", new("stable", "safe explanation"));
        var reply = IpcClient.ValidateResponse(IpcJson.ParseResponse(IpcJson.SerializeResponse(response)), Identifier);
        await Assert.That(reply).IsEqualTo(response);
        await Assert.That(IpcProtocol.FormatResponse(response)).Contains("safe explanation");
    }

    /// <summary>Checks that replacing a failed request and reply leaves no stale wire fields.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ReplacesFailureWithFreshExchange()
    {
        var prior = new IpcRequest(0, "old", "search", ["previous"], 1);
        var request = prior with { Version = 1, RequestId = "new", Command = StatusCommand, Arguments = [], ExpectedRevision = null };
        var sent = IpcJson.ParseRequest(IpcJson.SerializeRequest(request))!;
        await Assert.That(sent.Version).IsEqualTo(1);
        await Assert.That(sent.Command).IsEqualTo(StatusCommand);
        await Assert.That(sent.Arguments.Length).IsEqualTo(0);
        await Assert.That(sent.ExpectedRevision).IsNull();
        var failure = new IpcResponse(prior.RequestId, ErrorStatus, 1, "old", new("failed", "Failure"));
        var success = failure with { RequestId = sent.RequestId, Status = "ok", Revision = 0, Result = "ready", Error = null };
        var received = IpcClient.ValidateResponse(IpcJson.ParseResponse(IpcJson.SerializeResponse(success)), request.RequestId);
        await Assert.That(received).IsEqualTo(new("new", "ok", Result: "ready"));
        await Assert.That(failure.Error!.Message).IsEqualTo("Failure");
    }

    /// <summary>Rejects ambiguous status or error fields after correlation.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsInvalidResponses()
    {
        const string Id = "reply";
        var error = new IpcError("failed", "Invalid argument");
        IpcResponse[] invalid =
        [
            new(Id, null!),
            new(Id, "unknown"),
            new(Id, "ok", Error: error),
            new(Id, ErrorStatus),
            new(Id, ErrorStatus, Error: error with { Code = " " }),
            new(Id, ErrorStatus, Error: error with { Message = null! }),
        ];
        foreach (var response in invalid)
        {
            var bytes = IpcJson.SerializeResponse(response);
            await Assert.That(() => IpcClient.ValidateResponse(IpcJson.ParseResponse(bytes), Id)).Throws<InvalidDataException>();
        }

        foreach (var status in new[] { "ok", "pending", "handed_off" })
        {
            var response = new IpcResponse(Id, status);
            await Assert.That(IpcClient.ValidateResponse(IpcJson.ParseResponse(IpcJson.SerializeResponse(response)), Id)).IsEqualTo(response);
        }
    }

    /// <summary>Applies defaults for absent and explicitly nullable fields.</summary>
    /// <param name="json">The input object.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("{}")]
    [Arguments("{\"arguments\":null,\"expectedRevision\":null,\"version\":null}")]
    public async Task ReadsRequestDefaults(string json)
    {
        var request = IpcJson.ParseRequest(Encoding.UTF8.GetBytes(json));
        await Assert.That(request!.Version).IsEqualTo(0);
        await Assert.That(request.Arguments).IsNull();
        await Assert.That(request.ExpectedRevision).IsNull();
        await Assert.That(request.RequestId).IsNull();
        await Assert.That(request.Command).IsNull();
    }

    /// <summary>Reads nullable response fields and optional error objects.</summary>
    /// <param name="json">The response object.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("{}")]
    [Arguments("{\"error\":null,\"result\":null,\"revision\":null}")]
    [Arguments("{\"error\":{}}")]
    public async Task ReadsResponseDefaults(string json)
    {
        var response = IpcJson.ParseResponse(Encoding.UTF8.GetBytes(json));
        await Assert.That(response!.RequestId).IsNull();
        await Assert.That(response.Status).IsNull();
        await Assert.That(response.Result).IsNull();
        await Assert.That(response.Revision).IsEqualTo(0);
    }

    /// <summary>Preserves top-level null semantics and rejects absent replies.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task HandlesNullEnvelopes()
    {
        var bytes = "null"u8.ToArray();
        await Assert.That(IpcJson.ParseRequest(bytes)).IsNull();
        await Assert.That(IpcJson.ParseResponse(bytes)).IsNull();
        await Assert.That(() => IpcClient.ValidateResponse(IpcJson.ParseResponse(bytes), "id")).Throws<InvalidDataException>();
        await Assert.That(static () => new IpcServer(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Retains correlation but never materializes an excessive argument list.</summary>
    /// <returns>Envelope assertions at both sides of the protocol limit.</returns>
    [Test]
    public async Task ArgumentLimitBeforeDecoding()
    {
        const string Identifier = "boundary";
        var maximum = new string[CommandTopics.MaximumArguments];
        Array.Fill(maximum, "x");
        var request = new IpcRequest(1, Identifier, "keys", maximum);
        var accepted = IpcJson.ParseRequest(IpcJson.SerializeRequest(request));
        await Assert.That(accepted!.Arguments.Length).IsEqualTo(CommandTopics.MaximumArguments);
        var rejected = IpcJson.ParseRequest(IpcJson.SerializeRequest(request with { Arguments = [.. maximum, "excess"] }));
        await Assert.That(rejected!.RequestId).IsEqualTo(Identifier);
        await Assert.That(rejected.Arguments).IsNull();
    }

    /// <summary>Rejects malformed, ambiguous and incorrectly typed envelopes.</summary>
    /// <param name="json">The invalid JSON.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("{")]
    [Arguments("[]")]
    [Arguments("true")]
    [Arguments("{\"unknown\":0}")]
    [Arguments("{\"requestId\":\"a\",\"requestId\":\"b\"}")]
    [Arguments("{\"requestId\":\"a\",\"request\\u0049d\":\"b\"}")]
    [Arguments("{\"requestId\":7}")]
    public async Task RejectsInvalidCommonFields(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await Assert.That(() => IpcJson.ParseRequest(bytes)).Throws<JsonException>();
        await Assert.That(() => IpcJson.ParseResponse(bytes)).Throws<JsonException>();
    }

    /// <summary>Rejects request type mismatches and numeric overflow.</summary>
    /// <param name="json">The invalid request.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("{\"arguments\":7}")]
    [Arguments("{\"arguments\":[7]}")]
    [Arguments("{\"version\":2147483648}")]
    [Arguments("{\"version\":9223372036854775808}")]
    [Arguments("{\"version\":\"1\"}")]
    [Arguments("{\"expectedRevision\":1.5}")]
    public async Task RejectsInvalidRequests(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await Assert.That(() => IpcJson.ParseRequest(bytes)).Throws<JsonException>();
    }

    /// <summary>Rejects response and error type mismatches.</summary>
    /// <param name="json">The invalid reply.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("{\"error\":1}")]
    [Arguments("{\"error\":{\"extra\":0}}")]
    [Arguments("{\"error\":{\"code\":\"a\",\"code\":\"b\"}}")]
    [Arguments("{\"revision\":9223372036854775808}")]
    public async Task RejectsInvalidReplies(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await Assert.That(() => IpcJson.ParseResponse(bytes)).Throws<JsonException>();
    }
}

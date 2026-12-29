using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using WinLock.Application.Ports;
using WinLock.Application.Protocol;
using WinLock.Domain;
using WinLock.TestSupport;

namespace WinLock.Application.Tests.Fakes;

/// <summary>Phone at the other end of an in-memory link. It holds the keys of the test vectors.</summary>
[SuppressMessage("Design", "CA1001", Justification = "The PC closes its side; the tests check it.")]
internal sealed class FakePhone
{
    /// <summary>Real time after which a test is considered stuck.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly Pipe _toPc = new();
    private readonly Pipe _toPhone = new();
    private readonly LinkStream _pcSide;
    private JsonNode? _hello;

    /// <param name="ignoresCancellation">The PC's stream then only stops when it is closed.</param>
    public FakePhone(bool ignoresCancellation = false) => _pcSide = new LinkStream(this, ignoresCancellation);

    public BluetoothAddress Address { get; init; } = TestVectors.Address;

    /// <summary>What the transport gives to the PC.</summary>
    public PhoneLink PcSide => new(_pcSide, Address);

    public bool IsClosedByPc => _pcSide.IsClosed;

    /// <summary>When true, what the PC sends is never taken.</summary>
    public bool IsStuck { get; set; }

    public byte[] Nonce => Convert.FromBase64String((string)_hello!["nonce"]!);

    public async Task<JsonNode> ReceiveHelloAsync()
    {
        _hello = await ReceiveAsync();
        AssertType(_hello, "hello");
        return _hello!;
    }

    /// <summary>Returns the <c>reason</c>, after checking that <c>ok</c> agrees with it.</summary>
    public async Task<string> ReceiveReasonAsync()
    {
        var result = await ReceiveAsync();
        AssertType(result, "result");
        var reason = (string)result!["reason"]!;
        Xunit.Assert.Equal(reason == "none", (bool)result["ok"]!);
        return reason;
    }

    /// <summary>Next message, or null if the PC closed the connection.</summary>
    public async Task<JsonNode?> ReceiveAsync()
    {
        using var stop = new CancellationTokenSource(Patience);
        var frame = await MessageFraming.ReadAsync(_toPhone.Reader.AsStream(leaveOpen: true), stop.Token);
        return frame.Status == FrameStatus.Complete ? JsonNode.Parse(frame.Body.Span) : null;
    }

    public Task SendUnlockAsync() => SendAsync(UnlockRequest());

    public Task SendLockAsync() => SendAsync(LockRequest(TestVectors.LockKeyId, TestVectors.LockPrivateKey));

    public Task SendPairAsync(string phoneName = "Téléphone") =>
        SendAsync(PairRequest(TestVectors.PublicKey, TestVectors.LockPublicKey, TestVectors.PrivateKey, phoneName));

    public object PairRequest(byte[] publicKey, byte[] lockPublicKey, byte[] privateKey, string phoneName = "Téléphone") => new
    {
        type = "pair",
        publicKey,
        lockPublicKey,
        phoneName,
        signature = Sign(
            privateKey,
            SignedPayload.ForPairing(lockPublicKey, TestVectors.PcId, new Nonce(Nonce, TimeProvider.System))),
    };

    public object UnlockRequest() => UnlockRequest(TestVectors.KeyId, TestVectors.PrivateKey);

    public object UnlockRequest(byte[] keyId, byte[] privateKey) => new
    {
        type = "unlock",
        keyId,
        signature = Sign(
            privateKey, SignedPayload.ForUnlock(TestVectors.PcId, new Nonce(Nonce, TimeProvider.System))),
    };

    public object LockRequest(byte[] keyId, byte[] privateKey) => new
    {
        type = "lock",
        keyId,
        signature = Sign(
            privateKey, SignedPayload.ForLock(TestVectors.PcId, new Nonce(Nonce, TimeProvider.System))),
    };

    public async Task SendAsync(object message)
    {
        using var frame = new MemoryStream();
        await MessageFraming.WriteAsync(frame, JsonSerializer.SerializeToUtf8Bytes(message), CancellationToken.None);
        await SendBytesAsync(frame.ToArray());
    }

    public async Task SendBytesAsync(byte[] bytes) => await _toPc.Writer.WriteAsync(bytes);

    /// <summary>Everything already sent can still be read by the PC.</summary>
    public void Leave()
    {
        _toPhone.Reader.Complete();
        _toPc.Writer.Complete();
    }

    /// <summary>Stops sending, but still listens.</summary>
    public void StopSending() => _toPc.Writer.Complete();

    private static void AssertType(JsonNode? message, string type) =>
        Xunit.Assert.Equal(type, (string?)message?["type"]);

    private static byte[] Sign(byte[] privateKey, byte[] payload)
    {
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(privateKey, out _);
        return key.SignData(payload, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }

    private sealed class LinkStream(FakePhone phone, bool ignoresCancellation) : Stream
    {
        private readonly Stream _input = phone._toPc.Reader.AsStream();
        private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsClosed => _closed.Task.IsCompleted;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = _input.ReadAsync(buffer, ignoresCancellation ? CancellationToken.None : cancellationToken).AsTask();
            await Task.WhenAny(read, _closed.Task);
            return IsClosed ? throw new IOException("closed") : await read;
        }

        public override async ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (phone.IsStuck)
            {
                await (ignoresCancellation ? _closed.Task : _closed.Task.WaitAsync(cancellationToken));
                throw new IOException("closed");
            }

            var result = await phone._toPhone.Writer.WriteAsync(buffer, CancellationToken.None);
            if (result.IsCompleted)
            {
                throw new IOException("the phone left");
            }
        }

        public override void Flush() => throw new NotSupportedException();

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (_closed.TrySetResult())
            {
                phone._toPhone.Writer.Complete();
            }

            base.Dispose(disposing);
        }
    }
}

using System.Text;
using System.Text.Json.Nodes;
using WinLock.Application.Protocol;
using WinLock.Domain;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Application.Tests.Protocol;

public class MessageCodecTests
{
    [Fact]
    public async Task UnlockVectorIsDecoded()
    {
        var message = Assert.IsType<UnlockMessage>(await DecodeFrame("unlock"));

        Assert.Equal(TestVectors.KeyId, message.KeyId);
        Assert.Equal(TestVectors.UnlockSignature, message.Signature);
    }

    [Fact]
    public async Task LockVectorIsDecoded()
    {
        var message = Assert.IsType<LockMessage>(await DecodeFrame("lock"));

        Assert.Equal(TestVectors.LockKeyId, message.KeyId);
        Assert.Equal(TestVectors.LockSignature, message.Signature);
    }

    [Fact]
    public async Task PairVectorIsDecoded()
    {
        var message = Assert.IsType<PairMessage>(await DecodeFrame("pair"));

        Assert.Equal(TestVectors.PublicKey, message.PublicKey);
        Assert.Equal(TestVectors.LockPublicKey, message.LockPublicKey);
        Assert.Equal(TestVectors.PhoneName, message.PhoneName);
        Assert.Equal(TestVectors.PairSignature, message.Signature);
    }

    [Fact]
    public async Task HelloIsEncodedAsInTheVector()
    {
        var nonce = new Nonce(TestVectors.NonceBytes, new FakeTimeProvider());
        var pcName = (string)TestVectors.Message("hello")["pcName"]!;

        await AssertFrame("hello", HelloMessage.Create(TestVectors.PcId, pcName, PcLockState.Locked, nonce));
    }

    [Theory]
    [InlineData("resultAccepted", ResultReason.None)]
    [InlineData("resultRefused", ResultReason.InvalidSignature)]
    public async Task ResultIsEncodedAsInTheVector(string vector, ResultReason reason) =>
        await AssertFrame(vector, new ResultMessage(reason));

    [Theory]
    [InlineData(PcLockState.Unlocked, "unlocked")]
    [InlineData(PcLockState.Locked, "locked")]
    [InlineData(PcLockState.WindowsLocked, "windowsLocked")]
    public void StateNamesMatchTheSpec(PcLockState state, string expected)
    {
        var json = MessageCodec.Encode(new HelloMessage(1, [], "PC", state, []));

        Assert.Equal(expected, (string)JsonNode.Parse(json)!["state"]!);
    }

    [Theory]
    [InlineData(ResultReason.None, "none")]
    [InlineData(ResultReason.MalformedMessage, "malformedMessage")]
    [InlineData(ResultReason.NonceExpired, "nonceExpired")]
    [InlineData(ResultReason.NonceUsed, "nonceUsed")]
    [InlineData(ResultReason.TooManyFailures, "tooManyFailures")]
    [InlineData(ResultReason.NotPaired, "notPaired")]
    [InlineData(ResultReason.UnknownKey, "unknownKey")]
    [InlineData(ResultReason.InvalidSignature, "invalidSignature")]
    [InlineData(ResultReason.NotLocked, "notLocked")]
    [InlineData(ResultReason.PairingClosed, "pairingClosed")]
    [InlineData(ResultReason.PairingRejected, "pairingRejected")]
    [InlineData(ResultReason.InternalError, "internalError")]
    public void ReasonNamesMatchTheSpecAndOnlyNoneIsOk(ResultReason reason, string expected)
    {
        var json = JsonNode.Parse(MessageCodec.Encode(new ResultMessage(reason)))!;

        Assert.Equal(expected, (string)json["reason"]!);
        Assert.Equal(reason == ResultReason.None, (bool)json["ok"]!);
        Assert.NotEqual(ResultReason.None, default);
    }

    [Fact]
    public void FieldOrderAndUnknownFieldsDoNotMatter()
    {
        const string Json = """ { "signature": "AQI=", "extra": [1], "keyId": "Aw==", "type": "unlock" } """;

        Assert.True(MessageCodec.TryDecode(Encoding.UTF8.GetBytes(Json), out var message));
        var unlock = Assert.IsType<UnlockMessage>(message);
        Assert.Equal([1, 2], unlock.Signature);
        Assert.Equal([3], unlock.KeyId);
    }

    [Fact]
    public void EscapedBase64IsAccepted()
    {
        // Android's org.json writes "/" as "\/".
        var json = Encoding.UTF8.GetString(TestVectors.Frame("unlock").AsSpan(4));
        var escaped = json.Replace("/", "\\/", StringComparison.Ordinal).Replace("+", "\\u002B", StringComparison.Ordinal);
        Assert.Contains("\\/", escaped, StringComparison.Ordinal);
        Assert.Contains("\\u002B", escaped, StringComparison.Ordinal);

        Assert.True(MessageCodec.TryDecode(Encoding.UTF8.GetBytes(escaped), out var message));
        var unlock = Assert.IsType<UnlockMessage>(message);
        Assert.Equal(TestVectors.KeyId, unlock.KeyId);
        Assert.Equal(TestVectors.UnlockSignature, unlock.Signature);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("{}")]
    [InlineData("{")]
    [InlineData("""{"type":"unlock","keyId":"AQ==","signature":"AQ=="}x""")]
    [InlineData("""{"keyId":"AQ==","signature":"AQ=="}""")]
    [InlineData("""{"type":null,"keyId":"AQ==","signature":"AQ=="}""")]
    [InlineData("""{"type":1,"keyId":"AQ==","signature":"AQ=="}""")]
    [InlineData("""{"type":"other","keyId":"AQ==","signature":"AQ=="}""")]
    [InlineData("""{"type":"Unlock","keyId":"AQ==","signature":"AQ=="}""")]
    [InlineData("""{"type":"hello","version":1,"pcId":"AQ==","pcName":"a","state":"locked","nonce":"AQ=="}""")]
    [InlineData("""{"type":"result","ok":true,"reason":"none"}""")]
    [InlineData("""{"type":"unlock"}""")]
    [InlineData("""{"type":"unlock","keyId":"AQ=="}""")]
    [InlineData("""{"type":"unlock","keyId":"AQ==","signature":null}""")]
    [InlineData("""{"type":"unlock","keyId":"AQ==","signature":1}""")]
    [InlineData("""{"type":"unlock","keyId":"AQ==","signature":[1]}""")]
    [InlineData("""{"type":"unlock","KeyId":"AQ==","signature":"AQ=="}""")]
    [InlineData("""{"type":"unlock","keyId":"AQ==","signature":"AQ"}""")]
    [InlineData("""{"type":"unlock","keyId":"AQ==","signature":"A-_="}""")]
    [InlineData("""{"type":"unlock","keyId":"AQ==","signature":"é"}""")]
    [InlineData("""{"type":"unlock","keyId":"AQ==","signature":"AQ==","signature":"AQ=="}""")]
    [InlineData("""{"type":"unlock","type":"pair","keyId":"AQ==","signature":"AQ=="}""")]
    [InlineData("""{"type":"lock","keyId":"AQ=="}""")]
    [InlineData("""{"type":"lock","keyId":"AQ==","signature":null}""")]
    [InlineData("""{"type":"pair","publicKey":"AQ==","lockPublicKey":"AQ==","signature":"AQ=="}""")]
    [InlineData("""{"type":"pair","publicKey":"AQ==","phoneName":"a","signature":"AQ=="}""")]
    [InlineData("""{"type":"pair","publicKey":"AQ==","lockPublicKey":null,"phoneName":"a","signature":"AQ=="}""")]
    [InlineData("""{"type":"pair","publicKey":"AQ==","lockPublicKey":"AQ==","phoneName":null,"signature":"AQ=="}""")]
    [InlineData("""{"type":"pair","publicKey":"AQ==","lockPublicKey":"AQ==","phoneName":"\ud800","signature":"AQ=="}""")]
    public void MalformedMessageIsRefused(string json)
    {
        Assert.False(MessageCodec.TryDecode(Encoding.UTF8.GetBytes(json), out var message));
        Assert.Null(message);
    }

    [Fact]
    public void InvalidUtf8IsRefused()
    {
        byte[] json = [.. """{"type":"pair","publicKey":"AQ==","lockPublicKey":"AQ==","signature":"AQ==","phoneName":"""u8, 0x22, 0xC3, 0x28, 0x22, 0x7D];

        Assert.False(MessageCodec.TryDecode(json, out _));
    }

    [Fact]
    public void DeeplyNestedJsonIsRefused()
    {
        var json = $$"""{"type":"unlock","keyId":"AQ==","signature":"AQ==","x":{{new string('[', 2000)}}{{new string(']', 2000)}}}""";

        Assert.False(MessageCodec.TryDecode(Encoding.UTF8.GetBytes(json), out _));
    }

    [Theory]
    [InlineData("unlock")]
    [InlineData("lock")]
    [InlineData("pair")]
    public void DamagedMessageNeverThrows(string vector)
    {
        var original = TestVectors.Frame(vector)[4..];
        var random = new Random(12345);

        for (var length = 0; length < original.Length; length++)
        {
            Assert.False(MessageCodec.TryDecode(original.AsSpan(0, length), out _));
        }

        for (var i = 0; i < 20_000; i++)
        {
            var damaged = original.ToArray();
            for (var change = random.Next(1, 4); change > 0; change--)
            {
                damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
            }

            // May succeed when only a value changed: what matters is that nothing is thrown.
            Assert.Equal(MessageCodec.TryDecode(damaged, out var message), message is not null);
        }
    }

    private static async Task<PhoneMessage> DecodeFrame(string vector)
    {
        using var stream = new MemoryStream(TestVectors.Frame(vector));
        var frame = await MessageFraming.ReadAsync(stream, TestContext.Current.CancellationToken);
        Assert.Equal(FrameStatus.Complete, frame.Status);
        Assert.Equal(stream.Length, stream.Position);
        Assert.True(MessageCodec.TryDecode(frame.Body.Span, out var message));
        return message;
    }

    private static async Task AssertFrame(string vector, PcMessage message)
    {
        using var stream = new MemoryStream();
        await MessageFraming.WriteAsync(stream, MessageCodec.Encode(message), TestContext.Current.CancellationToken);
        Assert.Equal(TestVectors.Frame(vector), stream.ToArray());
    }
}

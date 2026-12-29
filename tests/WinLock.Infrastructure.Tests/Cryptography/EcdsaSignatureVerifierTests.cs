using System.Security.Cryptography;
using WinLock.Infrastructure.Cryptography;
using WinLock.TestSupport;
using Xunit;

namespace WinLock.Infrastructure.Tests.Cryptography;

public class EcdsaSignatureVerifierTests
{
    private readonly EcdsaSignatureVerifier _verifier = new();

    [Fact]
    public void VectorSignaturesAreValid()
    {
        Assert.True(_verifier.Verify(TestVectors.PublicKey, TestVectors.UnlockPayload, TestVectors.UnlockSignature));
        Assert.True(_verifier.Verify(TestVectors.PublicKey, TestVectors.PairPayload, TestVectors.PairSignature));
        Assert.True(_verifier.Verify(TestVectors.LockPublicKey, TestVectors.LockPayload, TestVectors.LockSignature));
        Assert.False(_verifier.Verify(TestVectors.PublicKey, TestVectors.LockPayload, TestVectors.LockSignature));
    }

    [Fact]
    public void OnlyWhatCouldVerifyIsUsable()
    {
        Assert.True(_verifier.IsUsable(TestVectors.PublicKey));
        Assert.True(_verifier.IsUsable(TestVectors.LockPublicKey));
        Assert.False(_verifier.IsUsable([]));
        Assert.False(_verifier.IsUsable(TestVectors.PublicKey.AsSpan(1)));
        Assert.False(_verifier.IsUsable([.. TestVectors.PublicKey, 0]));
        Assert.False(_verifier.IsUsable([.. TestVectors.PublicKey.AsSpan(0, 90), 0]));
    }

    [Fact]
    public void VectorPrivateKeyMatchesThePublicKey()
    {
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(TestVectors.PrivateKey, out _);

        Assert.Equal(TestVectors.PublicKey, key.ExportSubjectPublicKeyInfo());
        Assert.True(_verifier.Verify(TestVectors.PublicKey, TestVectors.UnlockPayload, Sign(key)));
    }

    [Fact]
    public void SignatureOfOnePurposeIsInvalidForTheOther()
    {
        Assert.False(_verifier.Verify(TestVectors.PublicKey, TestVectors.UnlockPayload, TestVectors.PairSignature));
        Assert.False(_verifier.Verify(TestVectors.PublicKey, TestVectors.PairPayload, TestVectors.UnlockSignature));
    }

    [Fact]
    public void AnyPayloadChangeInvalidatesTheSignature()
    {
        for (var i = 0; i < TestVectors.UnlockPayload.Length; i++)
        {
            var payload = TestVectors.UnlockPayload;
            payload[i] ^= 1;
            Assert.False(_verifier.Verify(TestVectors.PublicKey, payload, TestVectors.UnlockSignature));
        }
    }

    [Fact]
    public void SignatureOfAnotherKeyIsInvalid()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        Assert.False(_verifier.Verify(TestVectors.PublicKey, TestVectors.UnlockPayload, Sign(other)));
        Assert.True(_verifier.Verify(other.ExportSubjectPublicKeyInfo(), TestVectors.UnlockPayload, Sign(other)));
    }

    [Theory]
    [InlineData("nistP384")]
    [InlineData("secP256k1")]
    [InlineData("brainpoolP256r1")]
    public void OtherCurvesAreRefusedEvenWithAValidSignature(string curve)
    {
        using var key = ECDsa.Create(ECCurve.CreateFromFriendlyName(curve));

        Assert.False(_verifier.Verify(key.ExportSubjectPublicKeyInfo(), TestVectors.UnlockPayload, Sign(key)));
    }

    [Fact]
    public void ExplicitCurveParametersAreRefused()
    {
        using var named = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var key = ECDsa.Create(named.ExportExplicitParameters(includePrivateParameters: true));
        var spki = key.ExportSubjectPublicKeyInfo();

        Assert.NotEqual(91, spki.Length);
        Assert.False(_verifier.Verify(spki, TestVectors.UnlockPayload, Sign(key)));
    }

    [Fact]
    public void MalformedKeyIsRefused()
    {
        var key = TestVectors.PublicKey;
        for (var length = 0; length < key.Length; length++)
        {
            AssertKeyRefused(key[..length]);
        }

        AssertKeyRefused([.. key, 0]);

        // Includes points that are not on the curve.
        for (var i = 0; i < key.Length; i++)
        {
            var damaged = key.ToArray();
            damaged[i] ^= 1;
            AssertKeyRefused(damaged);
        }

        AssertKeyRefused([.. key[..27], .. new byte[64]]);
        AssertKeyRefused([.. key[..27], .. Enumerable.Repeat((byte)0xFF, 64)]);
    }

    [Fact]
    public void MalformedSignatureIsRefused()
    {
        var signature = TestVectors.UnlockSignature;
        for (var length = 0; length < signature.Length; length++)
        {
            AssertSignatureRefused(signature[..length]);
        }

        AssertSignatureRefused([.. signature, 0]);
        AssertSignatureRefused(new byte[64]);
        AssertSignatureRefused(new byte[4000]);

        // DER of (0, 0), (1, 1), and a negative r.
        AssertSignatureRefused([0x30, 6, 2, 1, 0, 2, 1, 0]);
        AssertSignatureRefused([0x30, 6, 2, 1, 1, 2, 1, 1]);
        AssertSignatureRefused([0x30, 6, 2, 1, 0x80, 2, 1, 1]);

        for (var i = 0; i < signature.Length; i++)
        {
            for (var bit = 0; bit < 8; bit++)
            {
                var damaged = signature.ToArray();
                damaged[i] ^= (byte)(1 << bit);
                AssertSignatureRefused(damaged);
            }
        }
    }

    [Fact]
    public void RawSignatureFormatIsRefused()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var raw = key.SignData(TestVectors.UnlockPayload, HashAlgorithmName.SHA256);

        Assert.False(_verifier.Verify(key.ExportSubjectPublicKeyInfo(), TestVectors.UnlockPayload, raw));
    }

    private static byte[] Sign(ECDsa key) => key.SignData(
        TestVectors.UnlockPayload, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

    private void AssertKeyRefused(byte[] key) =>
        Assert.False(_verifier.Verify(key, TestVectors.UnlockPayload, TestVectors.UnlockSignature));

    private void AssertSignatureRefused(byte[] signature) =>
        Assert.False(_verifier.Verify(TestVectors.PublicKey, TestVectors.UnlockPayload, signature));
}

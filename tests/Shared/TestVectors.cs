using System.Text.Json.Nodes;
using WinLock.Domain;

namespace WinLock.TestSupport;

/// <summary>Reads <c>docs/test-vectors.json</c>, shared with the Android app and copied beside the tests.</summary>
internal static class TestVectors
{
    private static readonly JsonNode Root =
        JsonNode.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "test-vectors.json")))!;

    public static byte[] PublicKey => Bytes("testOnlyKey", "publicKeySpki");

    public static byte[] PrivateKey => Bytes("testOnlyKey", "privateKeyPkcs8");

    public static byte[] KeyId => Bytes("testOnlyKey", "keyId");

    public static byte[] LockPublicKey => Bytes("testOnlyLockKey", "publicKeySpki");

    public static byte[] LockPrivateKey => Bytes("testOnlyLockKey", "privateKeyPkcs8");

    public static byte[] LockKeyId => Bytes("testOnlyLockKey", "keyId");

    public static byte[] PcIdBytes => Bytes("pcId");

    public static byte[] NonceBytes => Bytes("nonce");

    public static byte[] UnlockPayload => Bytes("unlock", "payload");

    public static byte[] UnlockSignature => Bytes("unlock", "signature");

    public static byte[] LockPayload => Bytes("lock", "payload");

    public static byte[] LockSignature => Bytes("lock", "signature");

    public static byte[] PairPayload => Bytes("pair", "payload");

    public static byte[] PairSignature => Bytes("pair", "signature");

    public static string PhoneName => (string)Message("pair")["phoneName"]!;

    /// <summary>Code of <see cref="NonceBytes"/>. The derivation itself is checked against <see cref="PairingCodes"/>.</summary>
    public static string PairingCode => Domain.PairingCode.Derive(
        PublicKey, LockPublicKey, PcId, new Nonce(NonceBytes, TimeProvider.System));

    public static IReadOnlyList<(byte[] Nonce, string Code)> PairingCodes =>
        [.. Root["pairingCodes"]!.AsArray().Select(item =>
            (Convert.FromBase64String((string)item!["nonce"]!), (string)item["code"]!))];

    public static PcId PcId => new(PcIdBytes);

    /// <summary>Not in the shared file: each app knows only the address of the other.</summary>
    public static BluetoothAddress Address => new(0xA1B2C3D4E5F6);

    public static PairedPhone Phone =>
        PairedPhone.TryCreate(PublicKey, PhoneName, out var phone, LockPublicKey)
            ? phone
            : throw new InvalidOperationException();

    public static JsonNode Message(string name) => Root["messages"]![name]!["json"]!;

    public static byte[] Frame(string name) => Bytes("messages", name, "frame");

    private static byte[] Bytes(params ReadOnlySpan<string> path)
    {
        var node = Root;
        foreach (var name in path)
        {
            node = node[name]!;
        }

        return Convert.FromBase64String((string)node!);
    }
}

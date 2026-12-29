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

    public static byte[] PcIdBytes => Bytes("pcId");

    public static byte[] NonceBytes => Bytes("nonce");

    public static byte[] UnlockPayload => Bytes("unlock", "payload");

    public static byte[] UnlockSignature => Bytes("unlock", "signature");

    public static byte[] PairPayload => Bytes("pair", "payload");

    public static byte[] PairSignature => Bytes("pair", "signature");

    public static string PhoneName => (string)Message("pair")["phoneName"]!;

    public static string PairingCode => PairingCodes.Single(item => item.Nonce.SequenceEqual(NonceBytes)).Code;

    public static IReadOnlyList<(byte[] Nonce, string Code)> PairingCodes =>
        [.. Root["pairingCodes"]!.AsArray().Select(item =>
            (Convert.FromBase64String((string)item!["nonce"]!), (string)item["code"]!))];

    public static PcId PcId => new(PcIdBytes);

    public static PairedPhone Phone =>
        PairedPhone.TryCreate(PublicKey, PhoneName, out var phone) ? phone : throw new InvalidOperationException();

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

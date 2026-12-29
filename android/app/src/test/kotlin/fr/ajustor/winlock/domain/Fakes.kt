package fr.ajustor.winlock.domain

import java.security.KeyFactory
import java.security.PrivateKey
import java.security.Signature
import java.security.spec.PKCS8EncodedKeySpec
import kotlin.time.Duration
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.awaitCancellation

val COMPUTER = BondedDevice("00:11:22:33:44:55", "Bureau", isComputer = true)

val PAIRED_PC = PairedPc(TestVectors.pcId, "PC-DE-TEST", COMPUTER.address, "old-key", TestVectors.keyId)

fun helloBody(state: String = "locked", pcId: String? = null, version: Int = 1): ByteArray {
    val json = MessageFraming.read(TestVectors.bytes("messages", "hello", "frame").inputStream()).decodeToString()
    return json
        .replace("\"locked\"", "\"$state\"")
        .replace("\"version\":1", "\"version\":$version")
        .replace(TestVectors.value("pcId") as String, pcId ?: TestVectors.value("pcId") as String)
        .toByteArray()
}

fun resultBody(reason: String): ByteArray =
    """{"type":"result","ok":${reason == "none"},"reason":"$reason"}""".toByteArray()

/** A PC that sends `hello`, then [answer] once the phone has sent a message. */
class FakeTransport(private val journal: MutableList<String> = mutableListOf()) : PcTransport {
    var notReady: Failure? = null
    var connectFailure: Failure? = null
    var sendFailure: Failure? = null
    var hello: ByteArray = helloBody()

    /** Null: the PC never answers. */
    var answer: (suspend () -> ByteArray)? = { resultBody("none") }
    var devices = listOf(COMPUTER)

    val sent = mutableListOf<Map<String, Any?>>()
    var openConnections = 0
    var connections = 0

    override fun checkReady() {
        notReady?.let { throw WinLockException(it) }
    }

    override suspend fun bondedDevices(): List<BondedDevice> {
        checkReady()
        return devices
    }

    override suspend fun connect(address: String): PcConnection {
        journal += "connect"
        connectFailure?.let { throw WinLockException(it) }
        connections++
        openConnections++
        return Connection()
    }

    private inner class Connection : PcConnection {
        private var closed = false

        override suspend fun receive(timeout: Duration): ByteArray =
            if (sent.isEmpty()) hello else answer?.invoke() ?: awaitCancellation()

        override suspend fun send(body: ByteArray) {
            sendFailure?.let { throw WinLockException(it) }
            journal += "send"
            sent += StrictJsonReader.read(body)
        }

        override suspend fun close() {
            if (!closed) openConnections--
            closed = true
        }
    }
}

/** Signs with the key of the vectors. */
class FakeKeys(private val journal: MutableList<String> = mutableListOf()) : SigningKeys {
    val aliases = mutableSetOf("old-key")
    val signedPayloads = mutableListOf<ByteArray>()
    var createFailure: Failure? = null
    var prepareFailure: Failure? = null
    var signFailure: Failure? = null

    override suspend fun create(): SigningKey {
        createFailure?.let { throw WinLockException(it) }
        aliases += "new-key"
        return SigningKey("new-key", TestVectors.publicKey)
    }

    override suspend fun prepare(alias: String): Signature {
        prepareFailure?.let { throw WinLockException(it) }
        check(alias in aliases)
        return Signature.getInstance("SHA256withECDSA").apply { initSign(privateKey()) }
    }

    override suspend fun sign(authorized: Signature, payload: ByteArray): ByteArray {
        signFailure?.let { throw WinLockException(it) }
        journal += "sign"
        signedPayloads += payload
        authorized.update(payload)
        return authorized.sign()
    }

    override suspend fun deleteAllExcept(alias: String?) {
        aliases.retainAll { it == alias }
    }

    private fun privateKey(): PrivateKey =
        KeyFactory.getInstance("EC").generatePrivate(PKCS8EncodedKeySpec(TestVectors.privateKeyPkcs8))
}

class FakeFingerprint(private val journal: MutableList<String> = mutableListOf()) : FingerprintPrompt {
    var failure: Failure? = null

    /** When set, the prompt stays open until it completes. */
    var gate: CompletableDeferred<Unit>? = null
    var prompts = 0

    override suspend fun authorize(signature: Signature, purpose: FingerprintPurpose) {
        prompts++
        journal += "fingerprint $purpose"
        gate?.await()
        failure?.let { throw WinLockException(it) }
    }
}

class FakeStore(var paired: PairedPc? = PAIRED_PC) : PairedPcStore {
    var failure: Failure? = null

    override fun load(): PairedPc? = paired

    override suspend fun save(pc: PairedPc) {
        failure?.let { throw WinLockException(it) }
        paired = pc
    }
}

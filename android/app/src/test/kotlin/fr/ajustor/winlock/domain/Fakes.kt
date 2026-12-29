package fr.ajustor.winlock.domain

import java.security.KeyFactory
import java.security.PrivateKey
import java.security.Signature
import java.security.spec.PKCS8EncodedKeySpec
import kotlin.time.Duration
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.awaitCancellation

val COMPUTER = BondedDevice("00:11:22:33:44:55", "Bureau", isComputer = true)

val PAIRED_PC = PairedPc(
    pcId = TestVectors.pcId,
    name = "PC-DE-TEST",
    address = COMPUTER.address,
    keyAlias = "old-key",
    keyId = TestVectors.keyId,
    lockKey = LockKey("old-lock-key", TestVectors.lockKeyId),
)

/** As stored by the versions that could not lock. */
val PAIRED_PC_V1 = PAIRED_PC.copy(lockKey = null)

/** What a new pairing with the vectors must store. */
val NEW_PC = PAIRED_PC.copy(keyAlias = "new-key", lockKey = LockKey("new-lock-key", TestVectors.lockKeyId))

fun helloBody(state: String = "locked", pcId: String? = null, version: Int = PROTOCOL_VERSION): ByteArray {
    val json = MessageFraming.read(TestVectors.bytes("messages", "hello", "frame").inputStream()).decodeToString()
    return json
        .replace("\"locked\"", "\"$state\"")
        .replace("\"version\":2", "\"version\":$version")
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
    val timeouts = mutableListOf<Duration>()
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

        override suspend fun receive(timeout: Duration): ByteArray {
            timeouts += timeout
            return if (sent.isEmpty()) hello else answer?.invoke() ?: awaitCancellation()
        }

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

/** Signs with the keys of the vectors. */
class FakeKeys(private val journal: MutableList<String> = mutableListOf()) : SigningKeys {
    val aliases = mutableSetOf("old-key", "old-lock-key")
    val preparedAliases = mutableListOf<String>()
    val signedPayloads = mutableListOf<ByteArray>()
    var createFailure: Failure? = null
    var createLockFailure: Failure? = null
    var prepareFailure: Failure? = null
    var signFailure: Failure? = null

    override suspend fun create(purpose: KeyPurpose): SigningKey {
        val (failure, key) = when (purpose) {
            KeyPurpose.UNLOCK -> createFailure to SigningKey("new-key", TestVectors.publicKey)
            KeyPurpose.LOCK -> createLockFailure to SigningKey("new-lock-key", TestVectors.lockPublicKey)
        }
        failure?.let { throw WinLockException(it) }
        aliases += key.alias
        return key
    }

    override suspend fun prepare(alias: String): Signature {
        prepareFailure?.let { throw WinLockException(it) }
        check(alias in aliases)
        preparedAliases += alias
        val pkcs8 = if ("lock" in alias) TestVectors.lockPrivateKeyPkcs8 else TestVectors.privateKeyPkcs8
        return Signature.getInstance("SHA256withECDSA").apply { initSign(privateKey(pkcs8)) }
    }

    override suspend fun sign(authorized: Signature, payload: ByteArray): ByteArray {
        signFailure?.let { throw WinLockException(it) }
        journal += "sign"
        signedPayloads += payload
        authorized.update(payload)
        return authorized.sign()
    }

    override suspend fun deleteAllExcept(aliases: Set<String>) {
        this.aliases.retainAll(aliases)
    }

    private fun privateKey(pkcs8: ByteArray): PrivateKey =
        KeyFactory.getInstance("EC").generatePrivate(PKCS8EncodedKeySpec(pkcs8))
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

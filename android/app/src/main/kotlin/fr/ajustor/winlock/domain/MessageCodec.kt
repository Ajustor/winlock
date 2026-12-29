package fr.ajustor.winlock.domain

import java.util.Base64

/** JSON body of a frame. */
object MessageCodec {
    fun encode(message: PhoneMessage): ByteArray = when (message) {
        is UnlockMessage -> writeJson(
            "type" to "unlock",
            "keyId" to message.keyId.toBase64(),
            "signature" to message.signature.toBase64(),
        )

        is LockMessage -> writeJson(
            "type" to "lock",
            "keyId" to message.keyId.toBase64(),
            "signature" to message.signature.toBase64(),
        )

        is PairMessage -> writeJson(
            "type" to "pair",
            "publicKey" to message.publicKey.spki.toBase64(),
            "lockPublicKey" to message.lockPublicKey.spki.toBase64(),
            "phoneName" to message.phoneName,
            "signature" to message.signature.toBase64(),
        )
    }

    /**
     * @throws WinLockException [Failure.UNREADABLE_ANSWER] for anything that is not a complete message a
     * PC may send, [Failure.UNSUPPORTED_VERSION] for a `hello` of another version.
     */
    fun decode(body: ByteArray): PcMessage = try {
        val fields = StrictJsonReader.read(body)
        when (fields.string("type")) {
            "hello" -> decodeHello(fields)
            "result" -> decodeResult(fields)
            else -> throw JsonFormatException("unexpected type")
        }
    } catch (exception: JsonFormatException) {
        throw WinLockException(Failure.UNREADABLE_ANSWER, exception)
    }

    private fun decodeHello(fields: Map<String, Any?>): HelloMessage {
        val version = (fields["version"] as? JsonNumber)?.text?.toIntOrNull() ?: throw JsonFormatException("version")
        // First: the other fields of another version may have changed.
        if (version != PROTOCOL_VERSION) throw WinLockException(Failure.UNSUPPORTED_VERSION)
        return HelloMessage(
            pcId = PcId(fields.bytes("pcId", PcId.SIZE)),
            pcName = fields.string("pcName"),
            state = when (fields.string("state")) {
                "unlocked" -> PcState.UNLOCKED
                "locked" -> PcState.LOCKED
                "windowsLocked" -> PcState.WINDOWS_LOCKED
                else -> throw JsonFormatException("state")
            },
            nonce = Nonce(fields.bytes("nonce", Nonce.SIZE)),
        )
    }

    private fun decodeResult(fields: Map<String, Any?>): ResultMessage {
        val ok = fields["ok"] as? Boolean ?: throw JsonFormatException("ok")
        val reason = fields.string("reason")
        if (ok != (reason == "none")) throw JsonFormatException("ok contradicts reason")
        return if (ok) ResultMessage.Accepted else ResultMessage.Refused(refusal(reason))
    }

    private fun refusal(reason: String): Failure = when (reason) {
        "malformedMessage" -> Failure.REFUSED_MALFORMED_MESSAGE
        "nonceExpired", "nonceUsed" -> Failure.REFUSED_NONCE
        "tooManyFailures" -> Failure.REFUSED_TOO_MANY_FAILURES
        "notPaired" -> Failure.REFUSED_NOT_PAIRED
        "unknownKey" -> Failure.REFUSED_UNKNOWN_KEY
        "invalidSignature" -> Failure.REFUSED_INVALID_SIGNATURE
        "notLocked" -> Failure.REFUSED_NOT_LOCKED
        "pairingClosed" -> Failure.REFUSED_PAIRING_CLOSED
        "pairingRejected" -> Failure.REFUSED_PAIRING_REJECTED
        "internalError" -> Failure.REFUSED_INTERNAL_ERROR
        else -> Failure.REFUSED_OTHER
    }

    private fun Map<String, Any?>.string(name: String): String =
        this[name] as? String ?: throw JsonFormatException(name)

    private fun Map<String, Any?>.bytes(name: String, size: Int): Bytes {
        val text = string(name)
        val decoded = try {
            Base64.getDecoder().decode(text)
        } catch (_: IllegalArgumentException) {
            throw JsonFormatException(name)
        }
        // The decoder tolerates missing padding; the protocol does not.
        if (decoded.size != size || Base64.getEncoder().encodeToString(decoded) != text) throw JsonFormatException(name)
        return Bytes.of(decoded)
    }

    private fun Bytes.toBase64(): String = Base64.getEncoder().encodeToString(toByteArray())
}

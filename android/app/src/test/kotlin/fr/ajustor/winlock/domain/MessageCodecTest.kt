package fr.ajustor.winlock.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

class MessageCodecTest {
    private val hello = HelloMessage(TestVectors.pcId, "PC-DE-TEST", PcState.LOCKED, TestVectors.nonce)

    @Test
    fun `decodes the messages of the PC`() {
        assertEquals(hello, MessageCodec.decode(vectorBody("hello")))
        assertEquals(ResultMessage.Accepted, MessageCodec.decode(vectorBody("resultAccepted")))
        assertEquals(
            ResultMessage.Refused(Failure.REFUSED_INVALID_SIGNATURE),
            MessageCodec.decode(vectorBody("resultRefused")),
        )
    }

    @Test
    fun `decodes base64 escaped the way the PC does it`() {
        val body = vectorBody("hello").decodeToString()
        val escaped = body.replace("+", "\\u002B")
        assertTrue(escaped != body)
        assertEquals(hello, decode(escaped))
    }

    @Test
    fun `encodes the messages of the phone`() {
        val unlock = UnlockMessage(TestVectors.keyId, Bytes.of(TestVectors.bytes("unlock", "signature")))
        val lock = LockMessage(TestVectors.lockKeyId, Bytes.of(TestVectors.bytes("lock", "signature")))
        val pair = PairMessage(
            publicKey = TestVectors.publicKey,
            lockPublicKey = TestVectors.lockPublicKey,
            phoneName = TestVectors.value("messages", "pair", "json", "phoneName") as String,
            signature = Bytes.of(TestVectors.bytes("pair", "signature")),
        )

        assertEquals(TestVectors.value("messages", "unlock", "json"), StrictJsonReader.read(MessageCodec.encode(unlock)))
        assertEquals(TestVectors.value("messages", "lock", "json"), StrictJsonReader.read(MessageCodec.encode(lock)))
        assertEquals(TestVectors.value("messages", "pair", "json"), StrictJsonReader.read(MessageCodec.encode(pair)))
    }

    @Test
    fun `escapes the phone name`() {
        val name = "Le \"tél\" \\ d’Ana \uD83D\uDE00\u0001"
        val body = MessageCodec.encode(PairMessage(TestVectors.publicKey, TestVectors.lockPublicKey, name, Bytes.of(byteArrayOf(1))))
        assertEquals(name, StrictJsonReader.read(body)["phoneName"])
    }

    @Test
    fun `every state is decoded`() {
        val states = mapOf(
            "unlocked" to PcState.UNLOCKED,
            "locked" to PcState.LOCKED,
            "windowsLocked" to PcState.WINDOWS_LOCKED,
        )
        for ((text, state) in states) {
            assertEquals(hello.copy(state = state), decodeHello("\"locked\"" to "\"$text\""))
        }
    }

    @Test
    fun `every reason is decoded, unknown ones as a generic refusal`() {
        val reasons = mapOf(
            "malformedMessage" to Failure.REFUSED_MALFORMED_MESSAGE,
            "nonceExpired" to Failure.REFUSED_NONCE,
            "nonceUsed" to Failure.REFUSED_NONCE,
            "tooManyFailures" to Failure.REFUSED_TOO_MANY_FAILURES,
            "notPaired" to Failure.REFUSED_NOT_PAIRED,
            "unknownKey" to Failure.REFUSED_UNKNOWN_KEY,
            "invalidSignature" to Failure.REFUSED_INVALID_SIGNATURE,
            "notLocked" to Failure.REFUSED_NOT_LOCKED,
            "pairingClosed" to Failure.REFUSED_PAIRING_CLOSED,
            "pairingRejected" to Failure.REFUSED_PAIRING_REJECTED,
            "internalError" to Failure.REFUSED_INTERNAL_ERROR,
            "somethingNew" to Failure.REFUSED_OTHER,
            "NotPaired" to Failure.REFUSED_OTHER,
        )
        for ((reason, failure) in reasons) {
            val decoded = decode("""{"type":"result","ok":false,"reason":"$reason"}""")
            assertEquals(reason, ResultMessage.Refused(failure), decoded)
        }
    }

    @Test
    fun `unknown fields are ignored whatever they contain`() {
        assertEquals(hello, decodeHello("\"version\":2" to "\"x\":{\"a\":[1.5e3,null,true,\"\\u00e9\"]},\"version\":2"))
    }

    @Test
    fun `another version is told apart from garbage`() {
        assertFailure(Failure.UNSUPPORTED_VERSION) { decodeHello("\"version\":2" to "\"version\":1") }
        assertFailure(Failure.UNSUPPORTED_VERSION) { decode("""{"type":"hello","version":3}""") }
    }

    @Test
    fun `refuses malformed hello`() {
        val replacements = listOf(
            "\"version\":2" to "\"version\":\"1\"",
            "\"version\":2" to "\"version\":2.0",
            "\"version\":2" to "\"version\":null",
            "\"version\":2," to "",
            "\"version\":2" to "\"version\":2,\"version\":2",
            "\"PC-DE-TEST\"" to "null",
            "\"PC-DE-TEST\"" to "3",
            "\"locked\"" to "\"Locked\"",
            "\"type\"" to "\"Type\"",
            "\"hello\"" to "\"unlock\"",
            // 15 bytes, missing padding, line break, URL alphabet, stray bits.
            "AmmtDXGh9SzLwHyvsmwsCQ==" to "AmmtDXGh9SzLwHyvsmws",
            "AmmtDXGh9SzLwHyvsmwsCQ==" to "AmmtDXGh9SzLwHyvsmwsCQ",
            "AmmtDXGh9SzLwHyvsmwsCQ==" to "AmmtDXGh9SzL\\nwHyvsmwsCQ==",
            "ixpGOPh64dwVcNjFnmxLd9UM8RAT/8" to "ixpGOPh64dwVcNjFnmxLd9UM8RAT_8",
            "AmmtDXGh9SzLwHyvsmwsCQ==" to "AmmtDXGh9SzLwHyvsmwsCR==",
        )
        for (replacement in replacements) {
            assertFailure(Failure.UNREADABLE_ANSWER, replacement.toString()) { decodeHello(replacement) }
        }
    }

    @Test
    fun `refuses contradictory results`() {
        for (body in listOf(
            """{"type":"result","ok":true,"reason":"invalidSignature"}""",
            """{"type":"result","ok":false,"reason":"none"}""",
            """{"type":"result","ok":true}""",
            """{"type":"result","ok":"true","reason":"none"}""",
        )) {
            assertFailure(Failure.UNREADABLE_ANSWER, body) { decode(body) }
        }
    }

    @Test
    fun `refuses what is not one JSON object`() {
        for (body in listOf(
            "", " ", "null", "[]", "\"hello\"", "{", "{}", "{}{}", "{'type':'result'}", "{\"a\":1,}", "{\"a\":01}",
            "{\"a\":\"\\x\"}", "{\"a\":\"\\u12\"}", "{\"a\":\"\n\"}", "{\"a\":tru}", "{\"a\" 1}", "{a:1}",
            "{\"a\":" + "[".repeat(4000),
        )) {
            assertFailure(Failure.UNREADABLE_ANSWER, body) { decode(body) }
        }
        assertFailure(Failure.UNREADABLE_ANSWER) { MessageCodec.decode(byteArrayOf(0x7B, 0xFF.toByte(), 0x7D)) }
    }

    private fun decode(json: String) = MessageCodec.decode(json.toByteArray())

    private fun decodeHello(replacement: Pair<String, String>): PcMessage {
        val json = vectorBody("hello").decodeToString()
        require(replacement.first in json)
        return decode(json.replaceFirst(replacement.first, replacement.second))
    }

    private fun vectorBody(name: String) = MessageFraming.read(TestVectors.bytes("messages", name, "frame").inputStream())
}

fun assertFailure(expected: Failure, message: String = "", block: () -> Unit) {
    val exception = assertThrows(message, WinLockException::class.java) { block() }
    assertEquals(message, expected, exception.failure)
}

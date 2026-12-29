package fr.ajustor.winlock.domain

import java.security.KeyFactory
import java.security.Signature
import java.security.spec.X509EncodedKeySpec
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class SignedPayloadTest {
    @Test
    fun `payloads are byte exact`() {
        assertArrayEquals(TestVectors.bytes("unlock", "payload"), unlockPayload(TestVectors.pcId, TestVectors.nonce))
        assertArrayEquals(TestVectors.bytes("lock", "payload"), lockPayload(TestVectors.pcId, TestVectors.nonce))
        assertArrayEquals(
            TestVectors.bytes("pair", "payload"),
            pairPayload(TestVectors.lockPublicKey, TestVectors.pcId, TestVectors.nonce),
        )
    }

    @Test
    fun `vector signatures cover our payloads and nothing else`() {
        val unlock = unlockPayload(TestVectors.pcId, TestVectors.nonce)
        val lock = lockPayload(TestVectors.pcId, TestVectors.nonce)
        val pair = pairPayload(TestVectors.lockPublicKey, TestVectors.pcId, TestVectors.nonce)

        assertTrue(verify(unlock, TestVectors.bytes("unlock", "signature")))
        assertTrue(verify(pair, TestVectors.bytes("pair", "signature")))
        assertTrue(verify(lock, TestVectors.bytes("lock", "signature"), TestVectors.lockPublicKey))
        assertFalse("the lock key cannot unlock", verify(unlock, TestVectors.bytes("lock", "signature"), TestVectors.lockPublicKey))
        assertFalse(verify(lock, TestVectors.bytes("lock", "signature"), TestVectors.publicKey))
        assertFalse(verify(pair, TestVectors.bytes("unlock", "signature")))
        assertFalse(verify(unlock, TestVectors.bytes("pair", "signature")))
    }

    @Test
    fun `key ids`() {
        assertEquals(TestVectors.lockKeyId, keyIdOf(TestVectors.lockPublicKey))
        assertEquals(TestVectors.keyId, keyIdOf(TestVectors.publicKey))
    }

    @Test
    fun `pairing codes`() {
        assertEquals(2, TestVectors.pairingCodes.size)
        for (case in TestVectors.pairingCodes) {
            val code = pairingCode(TestVectors.publicKey, TestVectors.lockPublicKey, TestVectors.pcId, case.nonce)
            assertEquals(case.name, case.code, code)
        }
    }

    private fun verify(
        payload: ByteArray,
        signature: ByteArray,
        publicKey: PhonePublicKey = TestVectors.publicKey,
    ): Boolean {
        val key = KeyFactory.getInstance("EC").generatePublic(X509EncodedKeySpec(publicKey.spki.toByteArray()))
        return Signature.getInstance("SHA256withECDSA").run {
            initVerify(key)
            update(payload)
            verify(signature)
        }
    }
}

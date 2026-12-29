package fr.ajustor.winlock.domain

import java.io.File
import java.util.Base64

/** `docs/test-vectors.json`, shared with the .NET tests. Gradle passes its path. */
object TestVectors {
    private val root = StrictJsonReader.read(File(System.getProperty("winlock.testVectors")!!).readBytes())

    val privateKeyPkcs8 = bytes("testOnlyKey", "privateKeyPkcs8")
    val publicKey = PhonePublicKey(Bytes.of(bytes("testOnlyKey", "publicKeySpki")))
    val keyId = Bytes.of(bytes("testOnlyKey", "keyId"))
    val lockPrivateKeyPkcs8 = bytes("testOnlyLockKey", "privateKeyPkcs8")
    val lockPublicKey = PhonePublicKey(Bytes.of(bytes("testOnlyLockKey", "publicKeySpki")))
    val lockKeyId = Bytes.of(bytes("testOnlyLockKey", "keyId"))
    val pcId = PcId(Bytes.of(bytes("pcId")))
    val nonce = Nonce(Bytes.of(bytes("nonce")))

    class PairingCodeCase(val name: String, val nonce: Nonce, val code: String)

    val pairingCodes: List<PairingCodeCase> = (root["pairingCodes"] as List<*>).map { item ->
        val case = item as Map<*, *>
        PairingCodeCase(
            name = case["case"] as String,
            nonce = Nonce(Bytes.of(Base64.getDecoder().decode(case["nonce"] as String))),
            code = case["code"] as String,
        )
    }

    fun bytes(vararg path: String): ByteArray = Base64.getDecoder().decode(value(*path) as String)

    fun value(vararg path: String): Any? = path.fold(root as Any?) { node, name -> checkNotNull((node as Map<*, *>)[name]) { name } }
}

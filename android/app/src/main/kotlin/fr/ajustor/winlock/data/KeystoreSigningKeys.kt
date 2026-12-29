package fr.ajustor.winlock.data

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyPermanentlyInvalidatedException
import android.security.keystore.KeyProperties
import androidx.biometric.BiometricManager
import androidx.biometric.BiometricManager.Authenticators.BIOMETRIC_STRONG
import fr.ajustor.winlock.domain.Bytes
import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.KeyPurpose
import fr.ajustor.winlock.domain.PhonePublicKey
import fr.ajustor.winlock.domain.SigningKey
import fr.ajustor.winlock.domain.SigningKeys
import fr.ajustor.winlock.domain.WinLockException
import java.io.IOException
import java.security.GeneralSecurityException
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.PrivateKey
import java.security.ProviderException
import java.security.PublicKey
import java.security.Signature
import java.security.UnrecoverableKeyException
import java.security.spec.ECGenParameterSpec
import java.util.UUID
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

private const val PROVIDER = "AndroidKeyStore"
private const val ALIAS_PREFIX = "winlock-"

/** ECDSA P-256 keys that never leave the phone. */
class KeystoreSigningKeys(private val context: Context) : SigningKeys {
    override suspend fun create(purpose: KeyPurpose): SigningKey = guarded {
        val alias = ALIAS_PREFIX + UUID.randomUUID()
        val publicKey = when (purpose) {
            KeyPurpose.UNLOCK -> {
                checkFingerprintEnrolled()
                try {
                    generateUnlockKey(alias, strongBox = true)
                } catch (_: ProviderException) {
                    // StrongBoxUnavailableException, or a vendor error of the secure element.
                    generateUnlockKey(alias, strongBox = false)
                }
            }

            KeyPurpose.LOCK -> generateLockKey(alias)
        }
        val spki = Bytes.of(publicKey.encoded)
        if (spki.size != PhonePublicKey.SIZE) throw WinLockException(Failure.KEY_UNAVAILABLE)
        SigningKey(alias, PhonePublicKey(spki))
    }

    override suspend fun prepare(alias: String): Signature = guarded {
        val key = try {
            keyStore().getKey(alias, null) as? PrivateKey
        } catch (exception: UnrecoverableKeyException) {
            throw WinLockException(Failure.KEY_INVALIDATED, exception)
        } ?: throw WinLockException(Failure.KEY_INVALIDATED)
        Signature.getInstance("SHA256withECDSA").apply { initSign(key) }
    }

    override suspend fun sign(authorized: Signature, payload: ByteArray): ByteArray = guarded {
        authorized.update(payload)
        authorized.sign()
    }

    override suspend fun deleteAllExcept(aliases: Set<String>) = withContext(Dispatchers.IO) {
        try {
            val keyStore = keyStore()
            keyStore.aliases().toList()
                .filter { it.startsWith(ALIAS_PREFIX) && it !in aliases }
                .forEach(keyStore::deleteEntry)
        } catch (_: GeneralSecurityException) {
            // Best effort, see the port.
        } catch (_: IOException) {
            // Same.
        } catch (_: ProviderException) {
            // Same.
        }
    }

    /** Needs a strong biometric for each signature. */
    private fun generateUnlockKey(alias: String, strongBox: Boolean): PublicKey = generate(alias) {
        setUserAuthenticationRequired(true)
        // 0: one biometric authentication per signature.
        setUserAuthenticationParameters(0, KeyProperties.AUTH_BIOMETRIC_STRONG)
        setInvalidatedByBiometricEnrollment(true)
        setIsStrongBoxBacked(strongBox)
    }

    /**
     * Can only lock the PC, so it works without the user. Not limited to an unlocked phone either: someone
     * who locks the PC then turns the screen off at once would leave the PC open, because the signature
     * comes seconds after the tap. The flag is also unreliable from Android 12 to 14, see
     * `setUnlockedDeviceRequired`.
     */
    private fun generateLockKey(alias: String): PublicKey = generate(alias) {
        setUserAuthenticationRequired(false)
        setUnlockedDeviceRequired(false)
    }

    private fun generate(alias: String, configure: KeyGenParameterSpec.Builder.() -> Unit): PublicKey {
        val spec = KeyGenParameterSpec.Builder(alias, KeyProperties.PURPOSE_SIGN)
            .setAlgorithmParameterSpec(ECGenParameterSpec("secp256r1"))
            .setDigests(KeyProperties.DIGEST_SHA256)
            .apply(configure)
            .build()
        return KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, PROVIDER)
            .apply { initialize(spec) }
            .generateKeyPair()
            .public
    }

    private fun checkFingerprintEnrolled() {
        when (BiometricManager.from(context).canAuthenticate(BIOMETRIC_STRONG)) {
            BiometricManager.BIOMETRIC_SUCCESS -> Unit
            BiometricManager.BIOMETRIC_ERROR_NONE_ENROLLED -> throw WinLockException(Failure.FINGERPRINT_NOT_ENROLLED)
            else -> throw WinLockException(Failure.FINGERPRINT_UNAVAILABLE)
        }
    }

    private fun keyStore(): KeyStore = KeyStore.getInstance(PROVIDER).apply { load(null) }

    private suspend fun <T> guarded(block: () -> T): T = withContext(Dispatchers.IO) {
        try {
            block()
        } catch (exception: KeyPermanentlyInvalidatedException) {
            throw WinLockException(Failure.KEY_INVALIDATED, exception)
        } catch (exception: GeneralSecurityException) {
            throw WinLockException(Failure.KEY_UNAVAILABLE, exception)
        } catch (exception: ProviderException) {
            throw WinLockException(Failure.KEY_UNAVAILABLE, exception)
        } catch (exception: IOException) {
            throw WinLockException(Failure.KEY_UNAVAILABLE, exception)
        }
    }
}

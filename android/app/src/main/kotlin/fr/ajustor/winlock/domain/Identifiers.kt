package fr.ajustor.winlock.domain

/** Immutable bytes compared by content. */
class Bytes private constructor(private val content: ByteArray) {
    val size: Int get() = content.size

    fun toByteArray(): ByteArray = content.copyOf()

    override fun equals(other: Any?): Boolean = other is Bytes && content.contentEquals(other.content)

    override fun hashCode(): Int = content.contentHashCode()

    override fun toString(): String = "Bytes(size=$size)"

    companion object {
        fun of(content: ByteArray): Bytes = Bytes(content.copyOf())
    }
}

/** Identity of a PC. */
@JvmInline
value class PcId(val bytes: Bytes) {
    init {
        require(bytes.size == SIZE)
    }

    companion object {
        const val SIZE = 16
    }
}

/** Challenge of one connection. */
@JvmInline
value class Nonce(val bytes: Bytes) {
    init {
        require(bytes.size == SIZE)
    }

    companion object {
        const val SIZE = 32
    }
}

/** X.509 SubjectPublicKeyInfo of a P-256 key with an uncompressed point. */
@JvmInline
value class PhonePublicKey(val spki: Bytes) {
    init {
        require(spki.size == SIZE)
    }

    companion object {
        const val SIZE = 91
    }
}

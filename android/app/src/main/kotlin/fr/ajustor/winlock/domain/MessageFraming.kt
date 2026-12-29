package fr.ajustor.winlock.domain

import java.io.EOFException
import java.io.InputStream
import java.io.OutputStream
import java.nio.ByteBuffer

/** Frames: 4-byte big-endian unsigned length, then that many bytes. */
object MessageFraming {
    const val MAX_BODY_LENGTH = 4096

    private const val HEADER_LENGTH = 4

    /**
     * Blocks until a whole frame is there.
     *
     * @throws EOFException the stream ended before the end of the frame.
     * @throws WinLockException the length is zero or too large: the stream cannot be read any further.
     */
    fun read(input: InputStream): ByteArray {
        // Checked before allocating: the length comes from the other side.
        val length = ByteBuffer.wrap(readFully(input, HEADER_LENGTH)).int.toUInt()
        if (length == 0u || length > MAX_BODY_LENGTH.toUInt()) throw WinLockException(Failure.UNREADABLE_ANSWER)
        return readFully(input, length.toInt())
    }

    fun write(output: OutputStream, body: ByteArray) {
        require(body.size in 1..MAX_BODY_LENGTH)
        output.write(ByteBuffer.allocate(HEADER_LENGTH + body.size).putInt(body.size).put(body).array())
        output.flush()
    }

    private fun readFully(input: InputStream, length: Int): ByteArray {
        val buffer = ByteArray(length)
        var filled = 0
        while (filled < length) {
            val read = input.read(buffer, filled, length - filled)
            if (read < 0) throw EOFException()
            filled += read
        }
        return buffer
    }
}

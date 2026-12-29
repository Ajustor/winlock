package fr.ajustor.winlock.domain

import java.io.ByteArrayOutputStream
import java.io.EOFException
import java.io.InputStream
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test

class MessageFramingTest {
    @Test
    fun `reads and rewrites the frames of the vectors`() {
        for (name in listOf("hello", "unlock", "pair", "resultAccepted", "resultRefused")) {
            val frame = TestVectors.bytes("messages", name, "frame")
            val body = MessageFraming.read(frame.inputStream())

            assertEquals(TestVectors.value("messages", name, "json"), StrictJsonReader.read(body))
            assertArrayEquals(frame, write(body))
        }
    }

    @Test
    fun `reads a frame that arrives byte by byte and leaves the rest`() {
        val stream = OneByteStream(write(byteArrayOf(1, 2, 3)) + write(byteArrayOf(4)))

        assertArrayEquals(byteArrayOf(1, 2, 3), MessageFraming.read(stream))
        assertArrayEquals(byteArrayOf(4), MessageFraming.read(stream))
    }

    @Test
    fun `a frame cut anywhere is an end of stream`() {
        val frame = write(byteArrayOf(1, 2, 3))
        for (length in 0 until frame.size) {
            assertThrows("$length", EOFException::class.java) {
                MessageFraming.read(frame.copyOf(length).inputStream())
            }
        }
    }

    @Test
    fun `length limits`() {
        val largest = ByteArray(4096) { it.toByte() }
        assertArrayEquals(largest, MessageFraming.read(write(largest).inputStream()))

        // 0, 4097, and values that are negative as signed integers.
        for (header in listOf(listOf(0, 0, 0, 0), listOf(0, 0, 0x10, 1), listOf(0x80, 0, 0, 1), listOf(255, 255, 255, 255))) {
            val stream = (header.map(Int::toByte).toByteArray() + ByteArray(8)).inputStream()
            assertFailure(Failure.UNREADABLE_ANSWER, header.toString()) { MessageFraming.read(stream) }
            assertEquals("nothing is read after a bad length", 8, stream.available())
        }
    }

    @Test
    fun `never writes an invalid frame`() {
        assertThrows(IllegalArgumentException::class.java) { write(ByteArray(0)) }
        assertThrows(IllegalArgumentException::class.java) { write(ByteArray(4097)) }
    }

    private fun write(body: ByteArray): ByteArray =
        ByteArrayOutputStream().also { MessageFraming.write(it, body) }.toByteArray()

    private class OneByteStream(content: ByteArray) : InputStream() {
        private val source = content.inputStream()

        override fun read(): Int = source.read()

        override fun read(buffer: ByteArray, offset: Int, length: Int): Int = source.read(buffer, offset, minOf(length, 1))
    }
}

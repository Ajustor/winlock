package fr.ajustor.winlock.domain

import java.nio.ByteBuffer
import java.nio.charset.CharacterCodingException

internal class JsonFormatException(message: String) : Exception(message)

/** Kept as text: the protocol only has small integers. */
internal data class JsonNumber(val text: String)

/**
 * Reads one JSON object: strings, [JsonNumber], booleans, null, lists and maps.
 *
 * Written here because the `org.json` of Android is lenient (duplicates, missing quotes) and differs
 * from the one available to JVM tests, while the protocol refuses such input.
 */
internal class StrictJsonReader private constructor(private val text: String) {
    private var position = 0

    private fun readDocument(): Map<String, Any?> {
        skipWhitespace()
        if (peek() != '{') fail("object expected")
        val document = readObject(depth = 1)
        skipWhitespace()
        if (position != text.length) fail("trailing content")
        return document
    }

    private fun readValue(depth: Int): Any? {
        if (depth > MAX_DEPTH) fail("too deep")
        return when (peek()) {
            '{' -> readObject(depth)
            '[' -> readArray(depth)
            '"' -> readString()
            't' -> readLiteral("true", true)
            'f' -> readLiteral("false", false)
            'n' -> readLiteral("null", null)
            else -> readNumber()
        }
    }

    private fun readObject(depth: Int): Map<String, Any?> {
        val members = mutableMapOf<String, Any?>()
        readSequence('{', '}') {
            if (peek() != '"') fail("name expected")
            val name = readString()
            skipWhitespace()
            expect(':')
            skipWhitespace()
            if (name in members) fail("duplicate name")
            members[name] = readValue(depth + 1)
        }
        return members
    }

    private fun readArray(depth: Int): List<Any?> {
        val items = mutableListOf<Any?>()
        readSequence('[', ']') { items += readValue(depth + 1) }
        return items
    }

    private inline fun readSequence(open: Char, close: Char, readItem: () -> Unit) {
        expect(open)
        skipWhitespace()
        if (peek() == close) {
            position++
            return
        }
        while (true) {
            skipWhitespace()
            readItem()
            skipWhitespace()
            if (peek() == close) {
                position++
                return
            }
            expect(',')
        }
    }

    private fun readString(): String = buildString {
        expect('"')
        while (true) {
            val char = next()
            when {
                char == '"' -> return@buildString
                char == '\\' -> append(readEscape())
                char < ' ' -> fail("control character")
                else -> append(char)
            }
        }
    }

    private fun readEscape(): Char = when (val char = next()) {
        '"', '\\', '/' -> char
        'b' -> '\b'
        'f' -> '\u000C'
        'n' -> '\n'
        'r' -> '\r'
        't' -> '\t'
        'u' -> readHexadecimal()
        else -> fail("unknown escape")
    }

    private fun readHexadecimal(): Char {
        var code = 0
        repeat(4) {
            val char = next()
            // Character.digit alone would accept digits of other scripts.
            val digit = if (char.code < 128) Character.digit(char, 16) else -1
            if (digit < 0) fail("bad escape")
            code = code * 16 + digit
        }
        return code.toChar()
    }

    private fun readNumber(): JsonNumber {
        val match = NUMBER.matchAt(text, position) ?: fail("value expected")
        position = match.range.last + 1
        return JsonNumber(match.value)
    }

    private fun <T> readLiteral(literal: String, value: T): T {
        if (!text.startsWith(literal, position)) fail("value expected")
        position += literal.length
        return value
    }

    private fun skipWhitespace() {
        while (position < text.length && text[position] in WHITESPACE) position++
    }

    private fun peek(): Char = text.getOrNull(position) ?: fail("unexpected end")

    private fun next(): Char = peek().also { position++ }

    private fun expect(expected: Char) {
        if (next() != expected) fail("$expected expected")
    }

    private fun fail(reason: String): Nothing = throw JsonFormatException(reason)

    companion object {
        /** The body comes from the other side: a deep nesting must not exhaust the stack. */
        private const val MAX_DEPTH = 16
        private const val WHITESPACE = " \t\r\n"
        private val NUMBER = Regex("-?(0|[1-9][0-9]*)(\\.[0-9]+)?([eE][+-]?[0-9]+)?")

        fun read(utf8: ByteArray): Map<String, Any?> {
            val text = try {
                Charsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(utf8)).toString()
            } catch (_: CharacterCodingException) {
                throw JsonFormatException("not UTF-8")
            }
            return StrictJsonReader(text).readDocument()
        }
    }
}

/** Writes a flat object of strings, which is all the phone ever sends. */
internal fun writeJson(vararg members: Pair<String, String>): ByteArray =
    members.joinToString(",", "{", "}") { (name, value) -> "${quote(name)}:${quote(value)}" }.toByteArray()

private fun quote(value: String): String = buildString {
    append('"')
    for (char in value) {
        when {
            char == '"' || char == '\\' -> append('\\').append(char)
            char < ' ' -> append("\\u").append(char.code.toString(16).padStart(4, '0'))
            else -> append(char)
        }
    }
    append('"')
}
